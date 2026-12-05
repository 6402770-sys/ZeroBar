using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.Core.Geometry;

namespace ZeroBar.App.Bar;

/// <summary>
/// Una superficie de la barra (la barra entera o una isla): un <see cref="Border"/> con el radio, el contorno y el relleno de la
/// paleta. No tiene contenido: las zonas van en otra capa y no se animan (docs/SPIKE-render.md §Animación).
/// </summary>
public sealed class SurfaceView : Border
{
    public SurfaceView(int key)
    {
        Key = key;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
    }

    /// <summary>Clave de <see cref="SurfaceKeys"/>.</summary>
    public int Key { get; }

    /// <summary>Hacia dónde va (o está) la superficie; null mientras se desvanece para quitarla.</summary>
    public BarSurface? Target { get; set; }

    /// <summary>Contorno y relleno. <paramref name="outlineWidth"/> en píxeles lógicos (= DIPs); 0 = sin contorno.</summary>
    public void Paint(Brush background, Brush outline, double outlineWidth)
    {
        Background = background;
        BorderBrush = outline;
        BorderThickness = new Thickness(outlineWidth);
    }
}

/// <summary>Clave de superficie por zona (null = barra entera) sin usar null como clave de diccionario.</summary>
public static class SurfaceKeys
{
    public static int Of(ZeroBar.Core.Settings.BarZone? zone) => zone is { } z ? (int)z : -1;
}
