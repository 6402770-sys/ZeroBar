using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Volumen del dispositivo de salida predeterminado: nivel 0-100, silenciado y nombre. <see cref="NoDevice"/> si no hay ninguno.</summary>
public sealed record VolumeSnapshot(bool HasDevice, int Level, bool Muted, string? DeviceName)
{
    public static readonly VolumeSnapshot NoDevice = new(false, 0, false, null);

    /// <summary>Nivel de un escalar 0.0-1.0 de Core Audio: ×100 y redondeado, acotado a 0-100.</summary>
    public static int LevelFromScalar(float scalar) => float.IsNaN(scalar) ? 0 : Math.Clamp((int)Math.Round(scalar * 100.0, MidpointRounding.AwayFromZero), 0, 100);
}

/// <summary>Una salida de audio activa (altavoz, auriculares, HDMI...): id de Core Audio, nombre amigable y si es la predeterminada.</summary>
public sealed record AudioOutput(string Id, string Name, bool IsDefault);

/// <summary>Orden de la lista de salidas del panel de volumen (puro).</summary>
public static class AudioOutputList
{
    /// <summary>Por nombre sin distinguir mayúsculas (cultura invariante, para que no dependa del equipo); el id desempata.</summary>
    public static IReadOnlyList<AudioOutput> Sort(IEnumerable<AudioOutput> outputs) =>
        outputs.OrderBy(o => o.Name, StringComparer.InvariantCultureIgnoreCase).ThenBy(o => o.Id, StringComparer.Ordinal).ToList();
}

/// <summary>Glifo, tooltip y paso de la rueda del widget de volumen (puros; el idioma se pasa explícito para poder probarlos).</summary>
public static class VolumeText
{
    /// <summary>Lo que baja o sube cada muesca de la rueda (el paso de Windows 11).</summary>
    public const int WheelStep = 2;

    /// <summary>Segoe Fluent Icons: E74F silencio, E992 sin volumen, E993/E994/E995 por tercios.</summary>
    public static string Glyph(VolumeSnapshot snapshot)
    {
        if (!snapshot.HasDevice || snapshot.Muted) return "";
        return snapshot.Level switch
        {
            <= 0 => "",
            <= 33 => "",
            <= 66 => "",
            _ => "",
        };
    }

    public static string Tooltip(VolumeSnapshot snapshot, Lang lang)
    {
        if (!snapshot.HasDevice) return Pick(lang, "Sin dispositivo de audio", "No audio device");
        string name = string.IsNullOrWhiteSpace(snapshot.DeviceName) ? Pick(lang, "Volumen", "Volume") : snapshot.DeviceName;
        string text = $"{name}: {snapshot.Level} %";
        return snapshot.Muted ? text + Pick(lang, " (silenciado)", " (muted)") : text;
    }

    /// <summary>Nivel tras <paramref name="notches"/> muescas de la rueda (positivo sube), acotado a 0-100.</summary>
    public static int AfterWheel(int level, int notches) => Math.Clamp(level + notches * WheelStep, 0, 100);

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
