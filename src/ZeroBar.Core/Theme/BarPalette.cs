using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Theme;

/// <summary>
/// Colores de la barra ya resueltos (SPEC §Diseño). <see cref="Background"/> y <see cref="Outline"/> llevan en el alfa la opacidad
/// de los ajustes; <see cref="Text"/> es el color del texto; <see cref="Hover"/> (8 %), <see cref="Separator"/> (12 %) y
/// <see cref="Gray"/> (40 %, para los íconos de relleno) son el color de texto con ese alfa.
/// </summary>
public sealed record BarPalette(
    bool IsDark, Argb Background, Argb Text, Argb Accent, Argb Outline, Argb Hover, Argb Separator, Argb Gray);

/// <summary>Resolución pura de la paleta: modo claro/oscuro, acento y colores derivados de los ajustes de apariencia.</summary>
public static class BarPaletteResolver
{
    public static readonly Argb DarkBackground = Argb.Opaque(0x1C, 0x1E, 0x24);
    public static readonly Argb LightBackground = Argb.Opaque(0xF3, 0xF3, 0xF3);
    public static readonly Argb DarkText = Argb.Opaque(0xFF, 0xFF, 0xFF).WithPercent(90);
    public static readonly Argb LightText = Argb.Opaque(0x1A, 0x1A, 0x1A);

    /// <summary>Acento de último recurso (el azul de Windows) si no se puede leer el del sistema.</summary>
    public static readonly Argb FallbackAccent = Argb.Opaque(0x00, 0x78, 0xD4);

    public const int HoverPercent = 8, SeparatorPercent = 12, GrayPercent = 40;

    /// <summary>true = oscuro. <see cref="ThemeMode.System"/> sigue a <c>AppsUseLightTheme</c>.</summary>
    public static bool ResolveDark(ThemeMode mode, bool systemAppsUseLightTheme) => mode switch
    {
        ThemeMode.Dark => true,
        ThemeMode.Light => false,
        _ => !systemAppsUseLightTheme,
    };

    /// <summary>El acento del tema ("#RRGGBB") o, si es <see cref="ZeroTheme.SystemAccent"/> (o inválido), el de Windows.</summary>
    public static Argb ResolveAccent(string? themeAccent, Argb systemAccent) =>
        Argb.TryParseHex(themeAccent, out Argb c) ? c : systemAccent;

    public static BarPalette Resolve(bool dark, Argb accent, AppearanceSettings appearance)
    {
        var a = (appearance ?? new AppearanceSettings()).Normalized();
        Argb text = dark ? DarkText : LightText;
        Argb outline = a.OutlineColor == AppearanceSettings.AccentColor || !Argb.TryParseHex(a.OutlineColor, out Argb own) ? accent : own;
        Argb textRgb = text.WithAlpha(255);
        return new BarPalette(
            dark,
            Background: (dark ? DarkBackground : LightBackground).WithPercent(a.BackgroundOpacity),
            Text: text,
            Accent: accent,
            Outline: outline.WithPercent(a.OutlineOpacity),
            Hover: textRgb.WithPercent(HoverPercent),
            Separator: textRgb.WithPercent(SeparatorPercent),
            Gray: textRgb.WithPercent(GrayPercent));
    }
}
