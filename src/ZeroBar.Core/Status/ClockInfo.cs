using System.Globalization;
using System.Text;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>La hora del panel del reloj partida en el cuerpo grande ("21:36") y la cola chica (":42" y, en 12 h, " p. m.").</summary>
public readonly record struct ClockTimeParts(string Main, string Tail);

/// <summary>Textos puros del panel del reloj: hora con segundos, semana ISO, día seleccionado y su distancia a hoy.</summary>
public static class ClockInfo
{
    /// <summary>
    /// Hora corta regional sin segundos más los segundos aparte. En formatos de 12 h el designador (a. m./p. m.) va al final de la cola
    /// (":42 p. m."), también si la cultura lo escribe antes.
    /// </summary>
    public static ClockTimeParts TimeParts(DateTime now, CultureInfo culture)
    {
        DateTimeFormatInfo f = culture.DateTimeFormat;
        string pattern = f.ShortTimePattern;
        bool hasDesignator = false;
        var main = new StringBuilder();
        bool quoted = false;
        foreach (char c in pattern)
        {
            if (c == '\'') quoted = !quoted;
            if (!quoted && c == 't') hasDesignator = true;
            else main.Append(c);
        }
        string body = main.ToString().Trim();
        string designator = hasDesignator ? (now.Hour < 12 ? f.AMDesignator : f.PMDesignator) : "";
        string tail = f.TimeSeparator + now.Second.ToString("00", CultureInfo.InvariantCulture) + (designator.Length > 0 ? " " + designator : "");
        return new ClockTimeParts(now.ToString(body, culture), tail);
    }

    /// <summary>Semana ISO 8601 de la fecha (1 a 53).</summary>
    public static int IsoWeek(DateOnly date) => ISOWeek.GetWeekOfYear(date.ToDateTime(TimeOnly.MinValue));

    /// <summary>" · Semana 50" / " · Week 50".</summary>
    public static string WeekSuffix(DateOnly date, Lang lang) => (lang == Lang.Es ? " · Semana " : " · Week ") + IsoWeek(date).ToString(CultureInfo.InvariantCulture);

    /// <summary>"hoy", "mañana", "ayer", "en 14 días", "hace 3 días" (o sus pares en inglés) para <paramref name="date"/> respecto de <paramref name="today"/>.</summary>
    public static string RelativeDay(DateOnly date, DateOnly today, Lang lang)
    {
        int days = date.DayNumber - today.DayNumber;
        bool es = lang == Lang.Es;
        return days switch
        {
            0 => es ? "hoy" : "today",
            1 => es ? "mañana" : "tomorrow",
            -1 => es ? "ayer" : "yesterday",
            > 1 => es ? $"en {days} días" : $"in {days} days",
            _ => es ? $"hace {-days} días" : $"{-days} days ago",
        };
    }

    /// <summary>
    /// Línea del día elegido: "Viernes 25 de diciembre · en 14 días". El año se agrega ("de 2027" / ", 2027") solo si no es el de
    /// <paramref name="today"/>.
    /// </summary>
    public static string SelectedLine(DateOnly date, DateOnly today, CultureInfo culture, Lang lang)
    {
        DateTime d = date.ToDateTime(TimeOnly.MinValue);
        string weekday = Capitalize(d.ToString("dddd", culture), culture);
        string monthDay = d.ToString(culture.DateTimeFormat.MonthDayPattern, culture);
        string year = date.Year == today.Year ? "" : (lang == Lang.Es ? " de " : ", ") + date.Year.ToString(CultureInfo.InvariantCulture);
        return $"{weekday} {monthDay}{year} · {RelativeDay(date, today, lang)}";
    }

    public static string Capitalize(string s, CultureInfo culture) => s.Length == 0 ? s : char.ToUpper(s[0], culture) + s[1..];
}
