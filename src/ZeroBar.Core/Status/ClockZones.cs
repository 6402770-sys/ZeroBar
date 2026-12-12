using System.Globalization;
using System.Text;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Un reloj extra del panel del reloj: zona horaria (<see cref="TimeZoneInfo.Id"/>) y la etiqueta que se muestra.</summary>
public readonly record struct ClockZone(string Id, string Label);

/// <summary>
/// Otros relojes del panel del reloj (ajuste <c>zones</c> de cada reloj), parte pura. Formato guardado: una entrada por línea
/// (<c>\n</c>), cada una <c>IdDeZona|etiqueta</c>; el id no lleva <c>|</c> ni saltos de línea, así que se corta en el primer <c>|</c> y la
/// etiqueta puede llevar cualquier carácter salvo saltos de línea (al guardar se vuelven espacios). Máximo <see cref="Max"/>; las
/// entradas con una zona que este Windows no conoce se descartan.
/// </summary>
public static class ClockZones
{
    public const string Key = "zones";
    public const int Max = 3, MaxLabel = 24;

    private const char Separator = '|';

    /// <summary>Lee el ajuste: entradas válidas (zona conocida), con la etiqueta por defecto si falta, hasta <see cref="Max"/>.</summary>
    public static IReadOnlyList<ClockZone> Parse(string? value)
    {
        var zones = new List<ClockZone>();
        if (string.IsNullOrWhiteSpace(value)) return zones;
        foreach (string line in value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            int cut = line.IndexOf(Separator);
            string id = (cut < 0 ? line : line[..cut]).Trim();
            string label = Clean(cut < 0 ? "" : line[(cut + 1)..]);
            if (id.Length == 0 || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? zone)) continue;
            if (label.Length == 0) label = DefaultLabel(zone.DisplayName);
            zones.Add(new ClockZone(zone.Id, label));
            if (zones.Count == Max) break;
        }
        return zones;
    }

    /// <summary>El valor a guardar (vacío = ninguno; el que llama lo traduce a "quitar el ajuste"). Mismo recorte que <see cref="Parse"/> sin validar la zona.</summary>
    public static string Serialize(IEnumerable<ClockZone> zones)
    {
        var lines = new List<string>();
        foreach (ClockZone z in zones)
        {
            string id = Clean(z.Id).Replace(Separator.ToString(), "");
            if (id.Length == 0) continue;
            lines.Add(id + Separator + Clean(z.Label));
            if (lines.Count == Max) break;
        }
        return string.Join('\n', lines);
    }

    /// <summary>
    /// Etiqueta por defecto de una zona a partir de su nombre largo ("(UTC+01:00) Brussels, Copenhagen, Madrid, Paris"): lo que sigue
    /// a ") " hasta la primera coma ("Brussels"). Sin paréntesis, el nombre hasta la primera coma.
    /// </summary>
    public static string DefaultLabel(string displayName)
    {
        string text = displayName ?? "";
        int close = text.IndexOf(") ", StringComparison.Ordinal);
        if (text.StartsWith('(') && close >= 0) text = text[(close + 2)..];
        int comma = text.IndexOf(',');
        if (comma >= 0) text = text[..comma];
        return Clean(text);
    }

    // Una línea, sin espacios en los bordes y de a lo sumo MaxLabel caracteres.
    private static string Clean(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text) sb.Append(c is '\r' or '\n' ? ' ' : c);
        string clean = sb.ToString().Trim();
        return clean.Length > MaxLabel ? clean[..MaxLabel].TrimEnd() : clean;
    }

    // ---- Textos de cada fila ----

    /// <summary>"misma hora" / "+4 h" / "+5 h 30 min" / "−3 h 30 min" (signo menos U+2212): la diferencia de la zona respecto de la local.</summary>
    public static string OffsetText(TimeSpan difference, Lang lang)
    {
        int minutes = (int)Math.Round(difference.TotalMinutes);
        if (minutes == 0) return lang == Lang.Es ? "misma hora" : "same time";
        string sign = minutes > 0 ? "+" : "−";
        int abs = Math.Abs(minutes), h = abs / 60, m = abs % 60;
        if (h == 0) return $"{sign}{m} min";
        return m == 0 ? $"{sign}{h} h" : $"{sign}{h} h {m} min";
    }

    /// <summary>"mañana" / "ayer" (o sus pares en inglés) si la fecha de la zona difiere de la local en un día; vacío si es la misma (o la diferencia es mayor).</summary>
    public static string DayHint(DateOnly zoneDate, DateOnly localDate, Lang lang) => (zoneDate.DayNumber - localDate.DayNumber) switch
    {
        1 => lang == Lang.Es ? "mañana" : "tomorrow",
        -1 => lang == Lang.Es ? "ayer" : "yesterday",
        _ => "",
    };

    /// <summary>La fila de una zona en <paramref name="utcNow"/>: la hora corta de la zona y la nota "+4 h · mañana".</summary>
    public static (string Time, string Note) Describe(DateTime utcNow, TimeZoneInfo zone, TimeZoneInfo local, CultureInfo culture, Lang lang)
    {
        DateTime zoneNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, zone);
        DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, local);
        string hint = DayHint(DateOnly.FromDateTime(zoneNow), DateOnly.FromDateTime(localNow), lang);
        string offset = OffsetText(zone.GetUtcOffset(utcNow) - local.GetUtcOffset(utcNow), lang);
        return (ClockText.Time(zoneNow, culture), hint.Length == 0 ? offset : offset + " · " + hint);
    }
}
