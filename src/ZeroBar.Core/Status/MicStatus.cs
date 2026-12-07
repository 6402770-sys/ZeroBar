using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// Glifo, tooltip, paso de la rueda y medidor de nivel del widget de micrófono (puros; el idioma se pasa explícito para poder probarlos).
/// El estado es el mismo <see cref="VolumeSnapshot"/> que el del volumen, leído del dispositivo de captura predeterminado.
/// </summary>
public static class MicText
{
    /// <summary>Segoe Fluent Icons: E720 Microphone.</summary>
    public const string GlyphOn = "";

    /// <summary>Segoe Fluent Icons: EC54 MicOff.</summary>
    public const string GlyphOff = "";

    /// <summary>Lo que baja o sube cada muesca de la rueda (el mismo paso que el volumen).</summary>
    public const int WheelStep = VolumeText.WheelStep;

    /// <summary>Piso del medidor en dB: por debajo es silencio.</summary>
    public const double MeterFloorDb = -60;

    /// <summary>Cuánto cae el medidor por tick (50 ms) cuando el pico baja: caída lenta, ataque inmediato.</summary>
    public const double MeterFall = 0.08;

    public static string Glyph(VolumeSnapshot snapshot) => snapshot.HasDevice && snapshot.Muted ? GlyphOff : GlyphOn;

    /// <summary>Sin micrófono la celda va atenuada.</summary>
    public static bool IsDimmed(VolumeSnapshot snapshot) => !snapshot.HasDevice;

    public static string Tooltip(VolumeSnapshot snapshot, Lang lang)
    {
        if (!snapshot.HasDevice) return Pick(lang, "Sin micrófono", "No microphone");
        if (snapshot.Muted) return Pick(lang, "Micrófono silenciado", "Microphone muted");
        return $"{Pick(lang, "Micrófono", "Microphone")}: {snapshot.Level} %";
    }

    /// <summary>Nivel tras <paramref name="notches"/> muescas de la rueda (positivo sube), acotado a 0-100.</summary>
    public static int AfterWheel(int level, int notches) => VolumeText.AfterWheel(level, notches);

    /// <summary>Pico lineal 0-1 de Core Audio a fracción 0-1 del medidor, en dB (-60 dB = 0, 0 dB = 1): la voz normal sale visible.</summary>
    public static double MeterFraction(float peak)
    {
        if (float.IsNaN(peak) || peak <= 0f) return 0;
        double db = 20 * Math.Log10(Math.Min(peak, 1f));
        return Math.Clamp((db - MeterFloorDb) / -MeterFloorDb, 0, 1);
    }

    /// <summary>Valor mostrado tras un tick: sube de golpe a <paramref name="target"/>, baja de a <see cref="MeterFall"/>.</summary>
    public static double MeterNext(double shown, double target) => target >= shown ? target : Math.Max(target, shown - MeterFall);

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
