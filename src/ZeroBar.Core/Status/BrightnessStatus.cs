using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Una pantalla con brillo ajustable: id estable de la fuente, nombre crudo (puede faltar), brillo 0-100 y si es el panel interno (WMI) o un monitor externo (DDC/CI).</summary>
public sealed record BrightnessMonitor(string Id, string? Name, int Percent, bool IsInternal);

/// <summary>
/// Las pantallas ajustables en este momento. <see cref="Scanned"/> false = todavía no se leyó nada (no es "no disponible"). Igualdad por
/// valor (la lista se compara elemento a elemento) para que el vigilante solo avise cuando cambió de verdad.
/// </summary>
public sealed class BrightnessSnapshot : IEquatable<BrightnessSnapshot>
{
    public static readonly BrightnessSnapshot Unknown = new(false, []);

    public static readonly BrightnessSnapshot None = new(true, []);

    public BrightnessSnapshot(bool scanned, IReadOnlyList<BrightnessMonitor> monitors)
    {
        Scanned = scanned;
        Monitors = monitors;
    }

    public bool Scanned { get; }

    public IReadOnlyList<BrightnessMonitor> Monitors { get; }

    /// <summary>Ya se leyó y no hay ninguna pantalla ajustable.</summary>
    public bool IsUnavailable => Scanned && Monitors.Count == 0;

    /// <summary>La que manda en la celda (tooltip): la primera de la lista (el panel interno va primero).</summary>
    public BrightnessMonitor? Primary => Monitors.Count > 0 ? Monitors[0] : null;

    public BrightnessSnapshot WithPercent(string id, int percent) =>
        new(Scanned, [.. Monitors.Select(m => m.Id == id ? m with { Percent = Math.Clamp(percent, 0, 100) } : m)]);

    public bool Equals(BrightnessSnapshot? other) =>
        other is not null && Scanned == other.Scanned && Monitors.SequenceEqual(other.Monitors);

    public override bool Equals(object? obj) => obj is BrightnessSnapshot other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Scanned);
        foreach (BrightnessMonitor monitor in Monitors) hash.Add(monitor);
        return hash.ToHashCode();
    }
}

/// <summary>Cuentas de brillo (puras): paso de la rueda y conversión entre el rango del monitor (DDC/CI) y el porcentaje.</summary>
public static class BrightnessMath
{
    /// <summary>Lo que sube o baja cada muesca de la rueda.</summary>
    public const int WheelStep = 5;

    /// <summary>Porcentaje tras <paramref name="notches"/> muescas (positivo sube), acotado a 0-100.</summary>
    public static int AfterWheel(int percent, int notches) => Math.Clamp(percent + notches * WheelStep, 0, 100);

    /// <summary>Valor crudo del monitor (rango <paramref name="min"/>-<paramref name="max"/>) a porcentaje 0-100. Rango vacío o invertido da 0.</summary>
    public static int ToPercent(uint current, uint min, uint max)
    {
        if (max <= min) return 0;
        double fraction = (Math.Clamp(current, min, max) - (double)min) / (max - min);
        return Math.Clamp((int)Math.Round(fraction * 100, MidpointRounding.AwayFromZero), 0, 100);
    }

    /// <summary>Porcentaje 0-100 a valor crudo del monitor dentro de <paramref name="min"/>-<paramref name="max"/>.</summary>
    public static uint FromPercent(int percent, uint min, uint max)
    {
        if (max <= min) return min;
        double value = min + Math.Clamp(percent, 0, 100) / 100.0 * (max - min);
        return (uint)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), min, max);
    }
}

/// <summary>
/// Decide cuándo escribir el brillo de UNA pantalla: como mucho una escritura en vuelo (DDC/CI tarda decenas de ms) y, si mientras tanto
/// llegaron valores nuevos, al terminar se escribe solo el último (los intermedios se descartan). Sin hilos propios: el que lo usa
/// ejecuta lo que devuelven <see cref="Submit"/> y <see cref="Complete"/>. Seguro entre hilos.
/// </summary>
public sealed class BrightnessWriteGate
{
    private readonly object _lock = new();
    private int? _pending;
    private int? _inFlight;

    /// <summary>Hay una escritura en vuelo o un valor esperando.</summary>
    public bool IsBusy
    {
        get { lock (_lock) return _inFlight is not null || _pending is not null; }
    }

    /// <summary>Llega un valor nuevo. Devuelve el valor a escribir YA (no había nada en vuelo) o null (queda como pendiente, pisando al anterior).</summary>
    public int? Submit(int value)
    {
        lock (_lock)
        {
            if (_inFlight is null)
            {
                _inFlight = value;
                return value;
            }
            _pending = value;
            return null;
        }
    }

    /// <summary>Terminó la escritura en vuelo. Devuelve el último pendiente a escribir ahora (si es distinto de lo recién escrito) o null: libre.</summary>
    public int? Complete()
    {
        lock (_lock)
        {
            int? written = _inFlight;
            _inFlight = null;
            int? next = _pending;
            _pending = null;
            if (next is null || next == written) return null;
            _inFlight = next;
            return next;
        }
    }
}

/// <summary>Glifo, tooltip y nombres del widget de brillo (puros; el idioma se pasa explícito).</summary>
public static class BrightnessText
{
    /// <summary>Segoe Fluent Icons: E706 Brightness.</summary>
    public const string Glyph = "";

    private static readonly string[] GenericNames =
    [
        "generic pnp monitor", "monitor pnp genérico", "monitor pnp generico", "generic monitor", "default monitor",
        "monitor predeterminado", "monitor genérico", "monitor generico", "generic non-pnp monitor",
    ];

    /// <summary>Sin pantallas ajustables la celda va atenuada (solo después de haber leído).</summary>
    public static bool IsDimmed(BrightnessSnapshot snapshot) => snapshot.IsUnavailable;

    public static string Tooltip(BrightnessSnapshot snapshot, Lang lang)
    {
        if (snapshot.IsUnavailable) return Pick(lang, "Brillo no disponible", "Brightness unavailable");
        string title = Pick(lang, "Brillo", "Brightness");
        return snapshot.Primary is { } primary ? $"{title}: {primary.Percent} %" : title;
    }

    /// <summary>Texto gris del panel cuando no hay ninguna pantalla ajustable.</summary>
    public static string UnavailableMessage(Lang lang) =>
        Pick(lang, "Ninguna pantalla permite ajustar el brillo.", "No display supports brightness control.");

    /// <summary>
    /// Nombre de cada pantalla del panel, en el orden de la lista: "Pantalla integrada" para el panel interno, el nombre del monitor, o
    /// "Monitor n" (n entre los externos) si el nombre falta o es el genérico de Windows. Dos con el mismo nombre se distinguen con " (n)".
    /// </summary>
    public static IReadOnlyList<string> MonitorNames(IReadOnlyList<BrightnessMonitor> monitors, Lang lang)
    {
        var names = new string[monitors.Count];
        int external = 0;
        for (int i = 0; i < monitors.Count; i++)
        {
            BrightnessMonitor m = monitors[i];
            if (m.IsInternal)
            {
                names[i] = Pick(lang, "Pantalla integrada", "Built-in display");
                continue;
            }
            external++;
            names[i] = IsGeneric(m.Name) ? $"{Pick(lang, "Monitor", "Monitor")} {external}" : m.Name!.Trim();
        }
        foreach (var group in names.Select((name, index) => (name, index)).GroupBy(x => x.name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            int n = 0;
            foreach (var item in group) names[item.index] = $"{item.name} ({++n})";
        }
        return names;
    }

    /// <summary>Internas primero; después por nombre (sin distinguir mayúsculas, cultura invariante) y por id.</summary>
    public static IReadOnlyList<BrightnessMonitor> Sort(IEnumerable<BrightnessMonitor> monitors) =>
        monitors.OrderBy(m => m.IsInternal ? 0 : 1)
            .ThenBy(m => m.Name ?? "", StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(m => m.Id, StringComparer.Ordinal).ToList();

    public static bool IsGeneric(string? name) =>
        string.IsNullOrWhiteSpace(name) || GenericNames.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
