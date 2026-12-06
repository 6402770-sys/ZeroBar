using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// Batería. <paramref name="Plugged"/> = hay fuente de alimentación (adecuada o no); <paramref name="Charging"/> = la batería está cargando.
/// <paramref name="RemainingMinutes"/> es la autonomía estimada (null si Windows no la sabe o está enchufado), redondeada al minuto para
/// que sus fluctuaciones no cuenten como cambio.
/// </summary>
public sealed record PowerSnapshot(bool Present, int Percent, bool Plugged, bool Charging, bool EnergySaver, int? RemainingMinutes)
{
    public static readonly PowerSnapshot NoBattery = new(false, 0, false, false, false, null);

    /// <summary>Minutos de <c>RemainingDischargeTime</c>; null si es cero, negativo o "infinito" (Windows no sabe) o ya pasó un día.</summary>
    public static int? MinutesFrom(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero || remaining >= TimeSpan.FromDays(1)) return null;
        return (int)Math.Round(remaining.TotalMinutes, MidpointRounding.AwayFromZero);
    }
}

/// <summary>Glifo y tooltip del widget de batería.</summary>
public static class PowerText
{
    /// <summary>
    /// Segoe Fluent Icons: ahorro de energía E863 + décima (0-9); enchufado ≥ 95 % E83E, si no E85A + décima (0-8); con batería ≥ 95 % E83F,
    /// si no E850 + décima (0-9).
    /// </summary>
    public static string Glyph(PowerSnapshot snapshot)
    {
        int pct = Math.Clamp(snapshot.Percent, 0, 100);
        int code;
        if (snapshot.EnergySaver) code = 0xE863 + Math.Min(9, pct / 10);
        else if (snapshot.Plugged) code = pct >= 95 ? 0xE83E : 0xE85A + Math.Min(8, pct / 10);
        else code = pct >= 95 ? 0xE83F : 0xE850 + Math.Min(9, pct / 10);
        return ((char)code).ToString();
    }

    public static string Tooltip(PowerSnapshot snapshot, Lang lang)
    {
        int pct = Math.Clamp(snapshot.Percent, 0, 100);
        string text = $"{pct} % " + Pick(lang, "disponible", "available");
        if (snapshot.Plugged) text += Pick(lang, " (enchufado)", " (plugged in)");
        if (snapshot.Charging) return text + "\n" + Pick(lang, "Cargando", "Charging");
        if (!snapshot.Plugged && snapshot.RemainingMinutes is { } minutes and > 0)
            text += "\n" + "≈ " + Duration(minutes) + Pick(lang, " restantes", " remaining");
        return text;
    }

    /// <summary>"3 h 20 min", "3 h" o "45 min".</summary>
    public static string Duration(int minutes)
    {
        int h = minutes / 60, m = minutes % 60;
        if (h == 0) return $"{m} min";
        return m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
