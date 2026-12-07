using System.Text.RegularExpressions;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Una instancia de "GPU Engine\Utilization Percentage": adaptador (<c>luid_0x…_0x…</c>), tipo de motor ("3D", "Copy"…) y valor.</summary>
public readonly record struct GpuEngineSample(string Adapter, string EngineType, double Value);

/// <summary>Una instancia de "GPU Adapter Memory\Dedicated Usage" en bytes.</summary>
public readonly record struct GpuMemorySample(string Adapter, double Bytes);

/// <summary>
/// Una lectura de la GPU. <paramref name="Percent"/> es null hasta tener dos muestras (el contador es una tasa). La memoria total y el nombre
/// vienen de DXGI; <paramref name="TemperatureC"/> solo si el controlador la da.
/// </summary>
public sealed record GpuSnapshot(string? Name, int? Percent, ulong VramUsedBytes, ulong VramTotalBytes, int? TemperatureC)
{
    public static readonly GpuSnapshot Empty = new(null, null, 0, 0, null);
}

/// <summary>Agregación de contadores de GPU (pura): el número principal es el del Administrador de tareas.</summary>
public static partial class GpuUsage
{
    [GeneratedRegex(@"luid_(0x[0-9a-fA-F]+)_(0x[0-9a-fA-F]+)", RegexOptions.CultureInvariant)]
    private static partial Regex LuidPattern();

    /// <summary>"pid_1234_luid_0x00000000_0x0000D2B5_phys_0_eng_3_engtype_3D" o "luid_…_phys_0" → "luid_0x00000000_0x0000d2b5" (null si no hay LUID).</summary>
    public static string? AdapterKey(string instance)
    {
        Match m = LuidPattern().Match(instance);
        return m.Success ? $"luid_{m.Groups[1].Value}_{m.Groups[2].Value}".ToLowerInvariant() : null;
    }

    /// <summary>El tipo de motor de una instancia de motor ("…_engtype_3D" → "3D"), o null.</summary>
    public static string? EngineType(string instance)
    {
        const string marker = "engtype_";
        int at = instance.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        return at < 0 || at + marker.Length >= instance.Length ? null : instance[(at + marker.Length)..];
    }

    /// <summary>
    /// Uso por adaptador: por cada tipo de motor se suman las instancias (una por proceso y motor) y se toma el máximo entre tipos; 0-100 entero.
    /// </summary>
    public static IReadOnlyDictionary<string, int> PerAdapter(IEnumerable<GpuEngineSample> samples)
    {
        var sums = new Dictionary<(string Adapter, string Type), double>();
        foreach (GpuEngineSample s in samples)
        {
            if (double.IsNaN(s.Value) || s.Value < 0) continue;
            var key = (s.Adapter, s.EngineType.ToLowerInvariant());
            sums[key] = sums.GetValueOrDefault(key) + s.Value;
        }
        var result = new Dictionary<string, int>();
        foreach (((string adapter, _), double sum) in sums)
        {
            int percent = Math.Clamp((int)Math.Round(sum, MidpointRounding.AwayFromZero), 0, 100);
            if (!result.TryGetValue(adapter, out int best) || percent > best) result[adapter] = percent;
        }
        return result;
    }

    /// <summary>El adaptador más cargado (empate: el de menor clave) o null si no hay muestras.</summary>
    public static (string Adapter, int Percent)? Busiest(IEnumerable<GpuEngineSample> samples)
    {
        (string Adapter, int Percent)? best = null;
        foreach (var (adapter, percent) in PerAdapter(samples).OrderBy(p => p.Key, StringComparer.Ordinal))
            if (best is null || percent > best.Value.Percent) best = (adapter, percent);
        return best;
    }

    /// <summary>Memoria dedicada usada de un adaptador: suma de sus instancias.</summary>
    public static ulong DedicatedUsed(IEnumerable<GpuMemorySample> samples, string adapter)
    {
        double sum = 0;
        foreach (GpuMemorySample s in samples)
            if (s.Adapter == adapter && !double.IsNaN(s.Bytes) && s.Bytes > 0) sum += s.Bytes;
        return (ulong)sum;
    }
}

/// <summary>Textos del widget de GPU (puros).</summary>
public static class GpuText
{
    public const string Missing = "—";

    /// <summary>"45 %" o "—" si aún no hay dato.</summary>
    public static string Value(int? percent) => percent is { } p ? StatsText.Percent(p) : Missing;

    /// <summary>Temperatura en décimas de °C del controlador → °C entero; 0 o fuera de 1-150 °C es "no la da" (null).</summary>
    public static int? Temperature(uint deciCelsius)
    {
        int c = (int)Math.Round(deciCelsius / 10.0, MidpointRounding.AwayFromZero);
        return c is >= 1 and <= 150 ? c : null;
    }

    /// <summary>Fracción 0-1 de memoria usada (0 sin total).</summary>
    public static double VramFraction(GpuSnapshot s) =>
        s.VramTotalBytes == 0 ? 0 : Math.Clamp((double)s.VramUsedBytes / s.VramTotalBytes, 0, 1);

    /// <summary>"3,1 / 8,0 GB" o vacío si no se conoce el total.</summary>
    public static string Vram(GpuSnapshot s, Lang lang) =>
        s.VramTotalBytes == 0 ? "" : ByteFormat.GbPair(s.VramUsedBytes, s.VramTotalBytes, lang);

    /// <summary>Tooltip de varias líneas: nombre, uso, memoria dedicada y (si hay) temperatura.</summary>
    public static string Tooltip(GpuSnapshot s, Lang lang)
    {
        bool en = lang == Lang.En;
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(s.Name)) lines.Add(s.Name);
        lines.Add($"GPU: {Value(s.Percent)}");
        string vram = Vram(s, lang);
        if (vram.Length > 0) lines.Add((en ? "Dedicated memory: " : "Memoria dedicada: ") + vram);
        if (s.TemperatureC is { } t) lines.Add((en ? "Temperature: " : "Temperatura: ") + $"{t} °C");
        return string.Join("\n", lines);
    }
}
