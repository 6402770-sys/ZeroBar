using System.Globalization;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// Tamaños y velocidades legibles para los widgets de Disco, GPU y Tráfico (puros; el idioma se pasa explícito). Misma convención que
/// <see cref="StatsText"/>: el separador decimal es el de la cultura del idioma (es-ES coma, en-US punto), sin separador de miles.
/// </summary>
public static class ByteFormat
{
    private static readonly string[] SizeUnits = ["B", "KB", "MB", "GB", "TB", "PB"];
    private static readonly string[] RateUnits = ["B/s", "KB/s", "MB/s", "GB/s", "TB/s"];

    public static CultureInfo Culture(Lang lang) => CultureInfo.GetCultureInfo(lang == Lang.En ? "en-US" : "es-ES");

    /// <summary>
    /// Tamaño en unidades binarias (1024) como el Explorador: "120 GB", "7,5 GB", "512 MB". Hasta 99,9 un decimal (sin ",0"), desde 100 entero;
    /// se trunca (no se redondea) para no mostrar más de lo que hay. Pasa a la unidad siguiente al llegar a 1000.
    /// </summary>
    public static string Size(ulong bytes, Lang lang)
    {
        double value = bytes;
        int unit = 0;
        while (value >= 1000 && unit < SizeUnits.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        if (unit == 0) return $"{(int)value} B";
        return Truncated(value, Culture(lang)) + " " + SizeUnits[unit];
    }

    /// <summary>Gigabytes (1024³) con un decimal fijo y redondeo: "3,1" (para pares como "3,1 / 8,0 GB").</summary>
    public static string Gb1(ulong bytes, Lang lang) =>
        (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", Culture(lang));

    /// <summary>"3,1 / 8,0 GB".</summary>
    public static string GbPair(ulong used, ulong total, Lang lang) => $"{Gb1(used, lang)} / {Gb1(total, lang)} GB";

    /// <summary>
    /// Velocidad en unidades de 1000 con a lo sumo cuatro caracteres significativos más la unidad: "512 B/s", "12,3 KB/s", "123 KB/s", "1,2 MB/s".
    /// Un decimal por debajo de 100; cambia de unidad al llegar a 1000 (también si el redondeo lo alcanza: 999,96 KB/s es "1,0 MB/s").
    /// Negativos y no numéricos son 0.
    /// </summary>
    public static string Rate(double bytesPerSecond, Lang lang)
    {
        double value = double.IsNaN(bytesPerSecond) || bytesPerSecond < 0 ? 0 : bytesPerSecond;
        int unit = 0;
        while (unit < RateUnits.Length - 1 && Math.Round(value, value < 100 ? 1 : 0, MidpointRounding.AwayFromZero) >= 1000)
        {
            value /= 1000;
            unit++;
        }
        CultureInfo culture = Culture(lang);
        string text;
        if (unit == 0)
        {
            text = Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", culture);
        }
        else
        {
            double tenth = Math.Round(value, 1, MidpointRounding.AwayFromZero);
            text = tenth < 100 ? tenth.ToString("0.0", culture) : Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", culture);
        }
        return text + " " + RateUnits[unit];
    }

    /// <summary>Velocidad de enlace en bits por segundo: "1 Gbps", "866,7 Mbps", "100 Mbps". Vacío si no se sabe (0 o el máximo del sistema).</summary>
    public static string LinkSpeed(ulong bitsPerSecond, Lang lang)
    {
        if (bitsPerSecond == 0 || bitsPerSecond == ulong.MaxValue) return "";
        CultureInfo culture = Culture(lang);
        return bitsPerSecond switch
        {
            >= 1_000_000_000 => (bitsPerSecond / 1e9).ToString("0.#", culture) + " Gbps",
            >= 1_000_000 => (bitsPerSecond / 1e6).ToString("0.#", culture) + " Mbps",
            >= 1_000 => (bitsPerSecond / 1e3).ToString("0.#", culture) + " Kbps",
            _ => bitsPerSecond.ToString(culture) + " bps",
        };
    }

    private static string Truncated(double value, CultureInfo culture) =>
        value >= 100
            ? Math.Floor(value).ToString("0", culture)
            : (Math.Floor(value * 10) / 10).ToString("0.#", culture);
}
