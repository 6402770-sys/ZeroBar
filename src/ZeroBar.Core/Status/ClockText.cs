using System.Globalization;

namespace ZeroBar.Core.Status;

/// <summary>
/// Reloj (T9), parte pura: cuánto falta para el próximo minuto y los textos con el formato regional del usuario. El tick del
/// widget es un solo disparo hasta el próximo cambio de minuto (SPEC §Presupuesto: nada de timers periódicos).
/// </summary>
public static class ClockText
{
    /// <summary>Se espera un poco pasado el cambio de minuto para que el reloj ya marque el minuto nuevo al dispararse.</summary>
    public static readonly TimeSpan TickMargin = TimeSpan.FromMilliseconds(20);

    /// <summary>Tiempo hasta el próximo minuto exacto de <paramref name="now"/> más <see cref="TickMargin"/>; justo en un minuto exacto, el minuto entero.</summary>
    public static TimeSpan DelayToNextMinute(DateTime now)
    {
        long intoMinute = now.Ticks % TimeSpan.TicksPerMinute;
        return TimeSpan.FromTicks(TimeSpan.TicksPerMinute - intoMinute) + TickMargin;
    }

    /// <summary>Tiempo hasta el próximo segundo exacto de <paramref name="now"/> más <see cref="TickMargin"/>. Solo para el panel abierto.</summary>
    public static TimeSpan DelayToNextSecond(DateTime now) =>
        TimeSpan.FromTicks(TimeSpan.TicksPerSecond - now.Ticks % TimeSpan.TicksPerSecond) + TickMargin;

    /// <summary>Hora corta del formato regional (<c>ShortTimePattern</c>: "23:31" o "11:31 p. m.").</summary>
    public static string Time(DateTime now, CultureInfo culture) => now.ToString("t", culture);

    /// <summary>Fecha corta del formato regional ("5/12/2026").</summary>
    public static string ShortDate(DateTime now, CultureInfo culture) => now.ToString("d", culture);

    /// <summary>Fecha larga para el tooltip ("viernes, 5 de diciembre de 2026").</summary>
    public static string LongDate(DateTime now, CultureInfo culture) => now.ToString("D", culture);

    /// <summary>
    /// Horas de muestra para medir el ancho del reloj: una por hora del día (con minutos de dígitos anchos), así se cubren las horas de
    /// uno y dos dígitos y los sufijos a. m./p. m. de cualquier formato. El ancho que se reserva es el mayor de todas.
    /// </summary>
    public static IReadOnlyList<string> TimeSamples(CultureInfo culture)
    {
        var samples = new List<string>(24);
        for (int hour = 0; hour < 24; hour++) samples.Add(Time(new DateTime(2000, 1, 1, hour, 48, 8), culture));
        return samples;
    }

    /// <summary>Fechas de muestra: el día 28 de cada mes (nombres de mes largos o cortos en formatos personalizados).</summary>
    public static IReadOnlyList<string> DateSamples(CultureInfo culture)
    {
        var samples = new List<string>(12);
        for (int month = 1; month <= 12; month++) samples.Add(ShortDate(new DateTime(2088, month, 28), culture));
        return samples;
    }
}
