using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Theme;

/// <summary>
/// Colores de la barra ya resueltos (SPEC §Diseño). <see cref="Background"/> y <see cref="Outline"/> llevan en el alfa la opacidad
/// de los ajustes; <see cref="Text"/> es el color del texto; <see cref="Hover"/> (8 %), <see cref="Pressed"/> (5 %: en Windows 11 el
/// fondo apretado es más suave que el hover), <see cref="Separator"/> (12 %) y
/// <see cref="Gray"/> (40 %, para los íconos de relleno) son el color de texto con ese alfa. <see cref="Tint"/> es el tinte que va
/// sobre el backdrop de Acrílico/Mica: color de fondo del tema con la opacidad de los ajustes × <see cref="BarPaletteResolver.TintFactor"/>.
/// </summary>
public sealed record BarPalette(
    bool IsDark, Argb Background, Argb Text, Argb Accent, Argb Outline, Argb Hover, Argb Pressed, Argb Separator, Argb Gray, Argb Tint);

/// <summary>Resolución pura de la paleta: modo claro/oscuro, acento y colores derivados de los ajustes de apariencia.</summary>
public static class BarPaletteResolver
{
    public static readonly Argb DarkBackground = Argb.Opaque(0x1C, 0x1E, 0x24);
    public static readonly Argb LightBackground = Argb.Opaque(0xF3, 0xF3, 0xF3);
    public static readonly Argb DarkText = Argb.Opaque(0xFF, 0xFF, 0xFF).WithPercent(90);
    public static readonly Argb LightText = Argb.Opaque(0x1A, 0x1A, 0x1A);

    /// <summary>Acento de último recurso (el azul de Windows) si no se puede leer el del sistema.</summary>
    public static readonly Argb FallbackAccent = Argb.Opaque(0x00, 0x78, 0xD4);

    public const int HoverPercent = 8, PressedPercent = 5, SeparatorPercent = 12, GrayPercent = 40;

    /// <summary>
    /// Qué parte de la opacidad de los ajustes va en el tinte de Acrílico/Mica: el backdrop ya aporta su propio cuerpo, así que con
    /// la misma opacidad que en Sólido el fondo quedaría casi opaco (docs/SPIKE-render.md; 92 → 70, 40 → 30, 100 → 76).
    /// </summary>
    public const double TintFactor = 0.76;

    /// <summary>Porcentaje de opacidad del tinte de Acrílico/Mica para una opacidad de fondo (0–100) de los ajustes.</summary>
    public static int TintPercent(int backgroundOpacity) =>
        (int)Math.Round(Math.Clamp(backgroundOpacity, 0, 100) * TintFactor, MidpointRounding.AwayFromZero);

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

    /// <summary>
    /// <paramref name="effective"/> es el fondo que se dibuja de verdad (<see cref="BackdropResolver"/>): con
    /// <see cref="Backdrop.Transparent"/> el relleno lleva <see cref="AppearanceSettings.TransparentOpacity"/> (puede ser alfa 0: el color
    /// sigue ahí, así la superficie recibe clics); con los demás, <see cref="AppearanceSettings.BackgroundOpacity"/>.
    /// </summary>
    public static BarPalette Resolve(bool dark, Argb accent, AppearanceSettings appearance, Backdrop effective = Backdrop.Solid)
    {
        var a = (appearance ?? new AppearanceSettings()).Normalized();
        Argb text = dark ? DarkText : LightText;
        Argb outline = a.OutlineColor == AppearanceSettings.AccentColor || !Argb.TryParseHex(a.OutlineColor, out Argb own) ? accent : own;
        Argb textRgb = text.WithAlpha(255);
        int fillPercent = effective == Backdrop.Transparent ? a.TransparentOpacity : a.BackgroundOpacity;
        return new BarPalette(
            dark,
            Background: (dark ? DarkBackground : LightBackground).WithPercent(fillPercent),
            Text: text,
            Accent: accent,
            Outline: outline.WithPercent(a.OutlineOpacity),
            Hover: textRgb.WithPercent(HoverPercent),
            Pressed: textRgb.WithPercent(PressedPercent),
            Separator: textRgb.WithPercent(SeparatorPercent),
            Gray: textRgb.WithPercent(GrayPercent),
            Tint: (dark ? DarkBackground : LightBackground).WithPercent(TintPercent(a.BackgroundOpacity)));
    }
}
