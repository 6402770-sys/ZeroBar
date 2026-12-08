using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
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

    /// <summary>Fondo opaco y borde de los flyouts propios (desborde de tareas): el color de la barra sin transparencia.</summary>
    public const string Flyout = "ZeroBar.FlyoutBrush", FlyoutBorder = "ZeroBar.FlyoutBorderBrush";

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
        resources[Flyout] = ToBrush(palette.Background.WithAlpha(255));
        resources[FlyoutBorder] = ToBrush(palette.Text.WithPercent(12));
    }
}
