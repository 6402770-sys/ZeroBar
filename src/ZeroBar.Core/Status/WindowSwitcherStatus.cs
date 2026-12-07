using System.Globalization;
using System.Text;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Core.Status;

/// <summary>Una fila del selector de ventanas (T17a): la ventana, el nombre de su app (vacío si no se sabe) y el botón de tareas al que pertenece (para su ícono).</summary>
public sealed record SwitcherEntry(TaskWindow Window, string AppName, TaskButton Button)
{
    /// <summary>El título que se muestra: el de la ventana; si no tiene, el nombre de la app; si tampoco, un guion.</summary>
    public string DisplayTitle => Window.Title.Length > 0 ? Window.Title : AppName.Length > 0 ? AppName : "—";

    /// <summary>La fila lleva el nombre de la app debajo: solo si existe y no repite el título.</summary>
    public bool ShowsAppName => AppName.Length > 0 && !string.Equals(AppName, DisplayTitle, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>Lista, orden y filtro del selector de ventanas (puros).</summary>
public static class WindowSwitcherText
{
    /// <summary>Segoe Fluent Icons: E737 (ventana). E7C4 TaskView ya es el de Tareas.</summary>
    public const string Glyph = "";

    /// <summary>Glifo del botón de cerrar de cada fila (E711 Cancel).</summary>
    public const string CloseGlyph = "";

    public static string Title(Lang lang) => lang == Lang.En ? "Window switcher" : "Selector de ventanas";

    public static string SearchHint(Lang lang) => lang == Lang.En ? "Search windows…" : "Buscar ventana…";

    public static string CloseTip(Lang lang) => lang == Lang.En ? "Close" : "Cerrar";

    /// <summary>Texto gris cuando no hay filas: sin ventanas, o ninguna coincide con la búsqueda.</summary>
    public static string EmptyText(bool filtering, Lang lang) => (filtering, lang) switch
    {
        (false, Lang.En) => "No open windows",
        (false, _) => "No hay ventanas abiertas",
        (true, Lang.En) => "No results",
        _ => "Sin resultados",
    };

    /// <summary>
    /// Las ventanas de los botones de tareas como filas: la activada hace menos tiempo primero (<see cref="TaskWindow.LastActivated"/>);
    /// las que nunca se vieron activas (0) y los empates quedan en el orden de la barra (botones y, dentro de cada uno, ventanas).
    /// </summary>
    public static IReadOnlyList<SwitcherEntry> Build(IEnumerable<TaskButton> buttons)
    {
        var entries = new List<SwitcherEntry>();
        foreach (TaskButton button in buttons)
            foreach (TaskWindow window in button.Windows)
                entries.Add(new SwitcherEntry(window, button.Pin is { App.Name.Length: > 0 } pin ? pin.App.Name : window.AppName, button));
        return [.. entries.Select((e, i) => (e, i)).OrderByDescending(p => p.e.Window.LastActivated).ThenBy(p => p.i).Select(p => p.e)];
    }

    /// <summary>
    /// Filtra por subcadena en el título o el nombre de la app, sin distinguir mayúsculas ni tildes; los espacios de los bordes de la búsqueda
    /// no cuentan. Búsqueda vacía = todas. Conserva el orden.
    /// </summary>
    public static IReadOnlyList<SwitcherEntry> Filter(IReadOnlyList<SwitcherEntry> entries, string? query)
    {
        string q = Normalize(query ?? "").Trim();
        if (q.Length == 0) return entries;
        return [.. entries.Where(e => Normalize(e.Window.Title).Contains(q, StringComparison.Ordinal) || Normalize(e.AppName).Contains(q, StringComparison.Ordinal))];
    }

    /// <summary>Minúsculas sin marcas diacríticas ("Música" → "musica").</summary>
    public static string Normalize(string text)
    {
        string decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Mueve la fila resaltada: Arriba/Abajo con vuelta al otro extremo; -1 si no hay filas. Un índice fuera de rango parte del borde.</summary>
    public static int MoveHighlight(int current, int delta, int count)
    {
        if (count <= 0) return -1;
        if (current < 0 || current >= count) return delta >= 0 ? 0 : count - 1;
        return ((current + delta) % count + count) % count;
    }
}
