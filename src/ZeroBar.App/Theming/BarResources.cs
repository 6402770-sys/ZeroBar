using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;

namespace ZeroBar.App.Theming;

/// <summary>
/// Pinceles de la paleta como recursos de la aplicación: los widgets los enlazan con <c>SetResourceReference</c> y cambian solos
/// cuando cambia el tema, sin recrear nada. Se escriben una vez por cambio de paleta.
/// </summary>
public static class BarResources
{
    public const string Text = "ZeroBar.TextBrush";
    public const string Accent = "ZeroBar.AccentBrush";
    public const string Hover = "ZeroBar.HoverBrush";
    /// <summary>Fondo de lo clicable mientras se aprieta (color de texto al 5 %, más suave que el hover).</summary>
    public const string Pressed = "ZeroBar.PressedBrush";

    public const string Separator ="ZeroBar.SeparatorBrush";
    public const string Gray = "ZeroBar.GrayBrush";

    /// <summary>
    /// Fondo y borde de los paneles y popups propios: el fondo es <see cref="BarPalette.FlyoutBackground"/> (opaco, salvo con el fondo
    /// Transparente). Para lo que debe tapar lo de atrás siempre, usar <see cref="FlyoutOpaque"/>.
    /// </summary>
    public const string Flyout = "ZeroBar.FlyoutBrush", FlyoutBorder = "ZeroBar.FlyoutBorderBrush";

    /// <summary>El color de fondo del tema, siempre opaco: piezas que tapan (disco del slider, fondo de los botones de una nota) y la vista previa de ventanas (miniaturas DWM).</summary>
    public const string FlyoutOpaque = "ZeroBar.FlyoutOpaqueBrush";

    private static Argb _flyoutApplied;

    /// <summary>
    /// Sombra de legibilidad que llevan los paneles de los widgets al abrirse: la de <see cref="LegibilityShadowFor"/> con el fondo
    /// efectivo Transparente, null con cualquier otro. La fija <see cref="ApplyFlyout"/>. Hilo de UI.
    /// </summary>
    public static Effect? FlyoutShadow { get; private set; }

    /// <summary>
    /// El fondo de los paneles y su sombra dependen del fondo efectivo y de la opacidad de los ajustes, que <see cref="Apply"/> no ve:
    /// la barra lo llama en cada dibujo. Solo escribe el recurso si el color cambió.
    /// </summary>
    public static void ApplyFlyout(BarPalette palette, Backdrop effective, AppearanceSettings appearance)
    {
        if (palette.FlyoutBackground != _flyoutApplied)
        {
            _flyoutApplied = palette.FlyoutBackground;
            Application.Current.Resources[Flyout] = ToBrush(palette.FlyoutBackground);
        }
        FlyoutShadow = effective == Backdrop.Transparent ? LegibilityShadowFor(palette.IsDark) : null;
        _flyoutAppearance = appearance.Normalized();
        _flyoutDark = palette.IsDark;
        _flyoutEffective = effective;
    }

    private static AppearanceSettings _flyoutAppearance = new();
    private static bool _flyoutDark = true;
    private static Backdrop _flyoutEffective = Backdrop.Solid;
    private static readonly Dictionary<Argb, SolidColorBrush> FlyoutBrushes = [];

    /// <summary>
    /// Pincel congelado del fondo del panel de un widget (<paramref name="widgetType"/>) si tiene opacidad propia efectiva (fondo
    /// Transparente, "igual en todos" apagado y valor propio); null si no: el panel sigue entonces el recurso general
    /// <see cref="Flyout"/>. Un pincel por color. Hilo de UI.
    /// </summary>
    public static Brush? FlyoutBrushFor(string? widgetType)
    {
        if (widgetType is null || _flyoutEffective != Backdrop.Transparent) return null;
        AppearanceSettings a = _flyoutAppearance;
        if (a.FlyoutOpacitySame || !a.FlyoutOpacityByWidget.ContainsKey(widgetType)) return null;
        Argb color = BarPaletteResolver.FlyoutBackgroundFor(_flyoutDark, a, _flyoutEffective, widgetType);
        if (!FlyoutBrushes.TryGetValue(color, out SolidColorBrush? brush)) FlyoutBrushes[color] = brush = ToBrush(color);
        return brush;
    }

    /// <summary>Pone el fondo de un marco de panel: el pincel propio del widget (<see cref="FlyoutBrushFor"/>) o, si no tiene, el recurso general (que sigue vivo).</summary>
    public static void ApplyFlyoutBackground(Border frame, string? widgetType)
    {
        if (FlyoutBrushFor(widgetType) is { } own) frame.Background = own;
        else frame.SetResourceReference(Border.BackgroundProperty, Flyout);
    }

    public static Color ToColor(Argb c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    public static SolidColorBrush ToBrush(Argb c)
    {
        var brush = new SolidColorBrush(ToColor(c));
        brush.Freeze();
        return brush;
    }

    private static readonly DropShadowEffect?[] Shadows = new DropShadowEffect?[2];

    /// <summary>
    /// Sombra de legibilidad del fondo Transparente (<see cref="LegibilityShadow"/>), congelada y única por tema (oscuro/claro): se reusa
    /// la misma instancia en todas las zonas. Hilo de UI.
    /// </summary>
    public static DropShadowEffect LegibilityShadowFor(bool dark)
    {
        ref DropShadowEffect? slot = ref Shadows[dark ? 1 : 0];
        if (slot is not null) return slot;
        LegibilityShadow s = LegibilityShadow.For(dark);
        var effect = new DropShadowEffect
        {
            Color = ToColor(s.Color),
            Opacity = s.Opacity,
            BlurRadius = s.BlurRadius,
            ShadowDepth = s.ShadowDepth,
            Direction = s.Direction,
        };
        effect.Freeze();
        return slot = effect;
    }

    public static void Apply(BarPalette palette)
    {
        ResourceDictionary resources = Application.Current.Resources;
        resources[Text] = ToBrush(palette.Text);
        resources[Accent] = ToBrush(palette.Accent);
        resources[Hover] = ToBrush(palette.Hover);
        resources[Pressed] = ToBrush(palette.Pressed);
        resources[Separator] =ToBrush(palette.Separator);
        resources[Gray] = ToBrush(palette.Gray);
        _flyoutApplied = palette.FlyoutBackground;
        resources[Flyout] = ToBrush(palette.FlyoutBackground);
        resources[FlyoutOpaque] = ToBrush(palette.Background.WithAlpha(255));
        resources[FlyoutBorder] = ToBrush(palette.Text.WithPercent(12));
    }
}
