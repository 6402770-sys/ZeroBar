using System.Globalization;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Tiempos acumulados del sistema (GetSystemTimes) en ticks de 100 ns. En Windows <see cref="Kernel"/> incluye a <see cref="Idle"/>.</summary>
public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User);

/// <summary>Uso de CPU entre dos lecturas de <see cref="CpuTimes"/> (puro).</summary>
public static class CpuUsage
{
    /// <summary>Uso 0-100 entero: 1 - Δidle / (Δkernel + Δuser). Sin tiempo transcurrido (o contadores que retroceden) da 0.</summary>
    public static int FromTimes(CpuTimes prev, CpuTimes now)
    {
        if (now.Kernel < prev.Kernel || now.User < prev.User || now.Idle < prev.Idle) return 0;
        double total = (double)(now.Kernel - prev.Kernel) + (now.User - prev.User);
        if (total <= 0) return 0;
        double idle = now.Idle - prev.Idle;
        double usage = (1.0 - idle / total) * 100.0;
        return Math.Clamp((int)Math.Round(usage, MidpointRounding.AwayFromZero), 0, 100);
    }
}

/// <summary>Una lectura de CPU y memoria. Los porcentajes son enteros 0-100.</summary>
public sealed record StatsSnapshot(int CpuPercent, int RamPercent, ulong RamUsedBytes, ulong RamTotalBytes);

/// <summary>Textos del widget de CPU/RAM (puros; el idioma se pasa explícito para poder probarlos).</summary>
public static class StatsText
{
    /// <summary>El valor más ancho posible: se mide con la fuente real para reservar el ancho de cada columna.</summary>
    public const string WorstCase = "100 %";

    public static string Percent(int value) => $"{Math.Clamp(value, 0, 100)} %";

    /// <summary>"CPU: 12 %" / "Memoria: 7,8 de 16 GB (48 %)" (en: "Memory: 7.8 of 16 GB (48%)"). GB = 1024³, un decimal, formato de la cultura del idioma.</summary>
    public static string Tooltip(StatsSnapshot s, Lang lang)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(lang == Lang.En ? "en-US" : "es-ES");
        string used = Gb(s.RamUsedBytes, culture), total = Gb(s.RamTotalBytes, culture);
        return lang == Lang.En
            ? $"CPU: {s.CpuPercent}%\nMemory: {used} of {total} GB ({s.RamPercent}%)"
            : $"CPU: {s.CpuPercent} %\nMemoria: {used} de {total} GB ({s.RamPercent} %)";
    }

    private static string Gb(ulong bytes, CultureInfo culture)
    {
        double gb = bytes / (1024.0 * 1024 * 1024);
        string text = gb.ToString("0.#", culture);
        return text;
    }
}
