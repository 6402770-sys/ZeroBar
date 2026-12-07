using System.Text.Json;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Qué clase de destino es un botón del widget "Aplicaciones" (T17b).</summary>
public enum LauncherKind
{
    /// <summary>Una dirección con esquema (<c>https://…</c>, <c>mailto:</c>, <c>ms-settings:</c>): la abre el shell.</summary>
    Url,

    /// <summary>Un archivo: ejecutable, acceso directo, script o cualquier archivo existente.</summary>
    Program,

    /// <summary>Cualquier otra cosa (<c>notepad</c>, <c>calc.exe</c>, <c>wt -d .</c>): se la pasa al shell tal cual.</summary>
    Command,
}

/// <summary>Un botón del widget "Aplicaciones": nombre (tooltip), destino y argumentos.</summary>
public sealed record LauncherItem(string Name, string Target, string Arguments)
{
    /// <summary>La clase de destino; <paramref name="fileExists"/> decide si un archivo con otra extensión cuenta como programa.</summary>
    public LauncherKind Kind(Func<string, bool>? fileExists = null) => AppLauncherText.KindOf(Target, fileExists);
}

/// <summary>Lectura, escritura y edición de la lista del widget "Aplicaciones" (T17b), más sus textos y glifos. Todo puro.</summary>
public static class AppLauncherText
{
    /// <summary>Segoe Fluent Icons: E71D AllApps (catálogo y celda vacía).</summary>
    public const string CatalogGlyph = "\uE71D";

    /// <summary>E774 Globe: ícono de una dirección.</summary>
    public const string UrlGlyph = "\uE774";

    /// <summary>E756 CommandPrompt: ícono de un comando.</summary>
    public const string CommandGlyph = "\uE756";

    /// <summary>E7C3 Page: ícono de un programa cuyo archivo no existe (se pinta atenuado).</summary>
    public const string MissingGlyph = "\uE7C3";

    /// <summary>Clave del ajuste del widget con la lista en JSON.</summary>
    public const string ItemsKey = "items";

    public const int MaxItems = 12, MaxName = 60, MaxTarget = 1024, MaxArguments = 1024;

    private static readonly string[] ProgramExtensions = [".exe", ".lnk", ".bat", ".cmd"];

    public static string EmptyTip(Lang lang) => lang == Lang.En ? "Add applications in Settings → Widgets" : "Agregá aplicaciones en Configuración → Widgets";

    // ---- Clase de destino ----

    /// <summary>
    /// Clasifica un destino: <see cref="LauncherKind.Url"/> si empieza con un esquema de 2 letras o más y <c>:</c> (así <c>C:\x</c> no cuenta);
    /// <see cref="LauncherKind.Program"/> si es una ruta absoluta que termina en .exe/.lnk/.bat/.cmd, o un archivo que existe; si no, <see cref="LauncherKind.Command"/>.
    /// </summary>
    public static LauncherKind KindOf(string? target, Func<string, bool>? fileExists = null)
    {
        string t = (target ?? "").Trim();
        if (t.Length == 0) return LauncherKind.Command;
        if (HasScheme(t)) return LauncherKind.Url;
        if (IsRooted(t) && (ProgramExtensions.Any(e => t.EndsWith(e, StringComparison.OrdinalIgnoreCase)) || fileExists?.Invoke(t) == true))
            return LauncherKind.Program;
        return LauncherKind.Command;
    }

    private static bool HasScheme(string t)
    {
        int colon = t.IndexOf(':');
        if (colon < 2) return false;
        if (!char.IsAsciiLetter(t[0])) return false;
        for (int i = 1; i < colon; i++)
            if (!(char.IsAsciiLetterOrDigit(t[i]) || t[i] is '+' or '-' or '.')) return false;
        return true;
    }

    private static bool IsRooted(string t) =>
        t.StartsWith(@"\\", StringComparison.Ordinal) || (t.Length >= 3 && char.IsAsciiLetter(t[0]) && t[1] == ':' && t[2] is '\\' or '/');

    // ---- Nombre por defecto ----

    /// <summary>
    /// El nombre sugerido para un destino: el archivo sin extensión; de una dirección, el host sin "www." (o el esquema si no tiene host);
    /// de un comando, su primera palabra sin extensión. Recortado a <see cref="MaxName"/>.
    /// </summary>
    public static string DefaultName(string? target)
    {
        string t = (target ?? "").Trim();
        if (t.Length == 0) return "";
        string name;
        if (KindOf(t) == LauncherKind.Url)
        {
            if (Uri.TryCreate(t, UriKind.Absolute, out Uri? uri) && uri.Host.Length > 0)
                name = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
            else
                name = t[..t.IndexOf(':')];
        }
        else if (IsRooted(t))
        {
            name = FileNameWithoutExtension(t);
        }
        else
        {
            string first = t.StartsWith('"') && t.IndexOf('"', 1) is > 1 and int close ? t[1..close] : t.Split(' ', 2)[0];
            name = FileNameWithoutExtension(first);
        }
        name = name.Trim();
        if (name.Length == 0) name = t;
        return Clamp(name, MaxName);
    }

    private static string FileNameWithoutExtension(string path)
    {
        string file = path.TrimEnd('\\', '/');
        int cut = Math.Max(file.LastIndexOf('\\'), file.LastIndexOf('/'));
        if (cut >= 0) file = file[(cut + 1)..];
        int dot = file.LastIndexOf('.');
        return dot > 0 ? file[..dot] : file;
    }

    // ---- JSON ----

    /// <summary>
    /// Lee la lista guardada. Tolerante: JSON inválido da una lista vacía; las entradas que no son objetos o sin destino se saltan; los textos
    /// se recortan (nombre 60, destino 1024); sin nombre se usa <see cref="DefaultName"/>; como mucho 12 ítems.
    /// </summary>
    public static IReadOnlyList<LauncherItem> Parse(string? json)
    {
        var items = new List<LauncherItem>();
        if (string.IsNullOrWhiteSpace(json)) return items;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return items;
            foreach (JsonElement e in doc.RootElement.EnumerateArray())
            {
                if (items.Count >= MaxItems) break;
                if (e.ValueKind != JsonValueKind.Object) continue;
                string target = Clamp(Str(e, "target").Trim(), MaxTarget);
                if (target.Length == 0) continue;
                string name = Clamp(Str(e, "name").Trim(), MaxName);
                if (name.Length == 0) name = DefaultName(target);
                items.Add(new LauncherItem(name, target, Clamp(Str(e, "args").Trim(), MaxArguments)));
            }
        }
        catch (JsonException) { return []; }
        return items;
    }

    private static string Str(JsonElement obj, string property) =>
        obj.TryGetProperty(property, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>La lista como JSON <c>[{"name":…,"target":…,"args":…}]</c>.</summary>
    public static string Serialize(IEnumerable<LauncherItem> items)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach (LauncherItem item in items.Take(MaxItems))
            {
                writer.WriteStartObject();
                writer.WriteString("name", item.Name);
                writer.WriteString("target", item.Target);
                writer.WriteString("args", item.Arguments);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    // ---- Edición ----

    /// <summary>Agrega al final. Sin destino o con la lista llena devuelve la misma lista; sin nombre usa <see cref="DefaultName"/>.</summary>
    public static IReadOnlyList<LauncherItem> Add(IReadOnlyList<LauncherItem> items, string? name, string? target, string? arguments = "")
    {
        string t = Clamp((target ?? "").Trim(), MaxTarget);
        if (t.Length == 0 || items.Count >= MaxItems) return items;
        string n = Clamp((name ?? "").Trim(), MaxName);
        if (n.Length == 0) n = DefaultName(t);
        return [.. items, new LauncherItem(n, t, Clamp((arguments ?? "").Trim(), MaxArguments))];
    }

    /// <summary>Quita el ítem en <paramref name="index"/> (índice inválido: la misma lista).</summary>
    public static IReadOnlyList<LauncherItem> Remove(IReadOnlyList<LauncherItem> items, int index) =>
        index < 0 || index >= items.Count ? items : [.. items.Where((_, i) => i != index)];

    /// <summary>Mueve el ítem <paramref name="delta"/> lugares (negativo = antes), acotado a los extremos. Sin cambio: la misma lista.</summary>
    public static IReadOnlyList<LauncherItem> Move(IReadOnlyList<LauncherItem> items, int index, int delta)
    {
        if (index < 0 || index >= items.Count) return items;
        int to = Math.Clamp(index + delta, 0, items.Count - 1);
        if (to == index) return items;
        var list = items.ToList();
        LauncherItem item = list[index];
        list.RemoveAt(index);
        list.Insert(to, item);
        return list;
    }

    public static bool IsFull(IReadOnlyList<LauncherItem> items) => items.Count >= MaxItems;

    /// <summary>
    /// Separa un comando en programa y argumentos para lanzarlo: con argumentos explícitos, o si el destino es una sola palabra o un texto entre
    /// comillas completo, queda tal cual; si no, la primera palabra (o lo citado al principio) es el programa y el resto los argumentos.
    /// </summary>
    public static (string File, string Arguments) SplitCommand(string target, string arguments)
    {
        string t = (target ?? "").Trim();
        if (arguments.Length > 0 || t.Length == 0) return (t, arguments);
        if (t[0] == '"')
        {
            int close = t.IndexOf('"', 1);
            return close > 1 ? (t[1..close], t[(close + 1)..].Trim()) : (t.Trim('"'), "");
        }
        int space = t.IndexOf(' ');
        return space < 0 ? (t, "") : (t[..space], t[(space + 1)..].Trim());
    }

    private static string Clamp(string text, int max) => text.Length <= max ? text : text[..max];
}
