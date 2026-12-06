using ZeroBar.Core.Theme;

namespace ZeroBar.Core.Settings;

/// <summary>Colores de contorno que ofrece la Configuración; <see cref="Custom"/> es cualquier otro "#RRGGBB" escrito a mano en settings.json.</summary>
public enum OutlineChoice { White, Black, Accent, Custom }

/// <summary>
/// Reglas puras de la página Apariencia: qué ajustes aplican en cada modo (<see cref="Geometry.BarGeometry"/> ignora radio y márgenes en
/// <see cref="BarMode.Docked"/> y solo separa islas en Islas y Dinámica), mapeo de los colores de contorno y colores de acento ofrecidos.
/// </summary>
public static class AppearanceChoices
{
    public const string WhiteHex = "#FFFFFF", BlackHex = "#000000";

    /// <summary>Acentos que ofrece la Configuración además de "Sistema" (azul, violeta, magenta, rojo, naranja, amarillo, verde, turquesa); el mismo orden que <c>AccentNames</c> de la página.</summary>
    public static IReadOnlyList<string> AccentPresets { get; } =
        ["#0078D4", "#744DA9", "#B146C2", "#E81123", "#FF8C00", "#FFB900", "#10893E", "#00B7C3"];

    /// <summary>Radio de esquinas, margen lateral y margen al borde: Pegada los ignora.</summary>
    public static bool UsesCornersAndMargins(BarMode mode) => mode != BarMode.Docked;

    /// <summary>Separación entre islas: solo en Islas y Dinámica.</summary>
    public static bool UsesIslandGap(BarMode mode) => mode is BarMode.Islands or BarMode.Dynamic;

    /// <summary>Qué opción de la Configuración corresponde al valor de <see cref="AppearanceSettings.OutlineColor"/>.</summary>
    public static OutlineChoice OutlineOf(string? value)
    {
        if (string.Equals(value, AppearanceSettings.AccentColor, StringComparison.OrdinalIgnoreCase)) return OutlineChoice.Accent;
        if (!ZeroTheme.TryNormalizeHexColor(value, out string hex)) return OutlineChoice.White;
        return hex == WhiteHex ? OutlineChoice.White : hex == BlackHex ? OutlineChoice.Black : OutlineChoice.Custom;
    }

    /// <summary>Valor de <see cref="AppearanceSettings.OutlineColor"/> de una opción (<see cref="OutlineChoice.Custom"/> no tiene: da blanco).</summary>
    public static string OutlineValue(OutlineChoice choice) => choice switch
    {
        OutlineChoice.Black => BlackHex,
        OutlineChoice.Accent => AppearanceSettings.AccentColor,
        _ => WhiteHex,
    };

    /// <summary>Índice en <see cref="AccentPresets"/> del acento del tema, o -1 si es el del sistema o un color propio.</summary>
    public static int AccentPresetIndex(string? accent)
    {
        if (!ZeroTheme.TryNormalizeHexColor(accent, out string hex)) return -1;
        for (int i = 0; i < AccentPresets.Count; i++)
            if (AccentPresets[i] == hex) return i;
        return -1;
    }
}
