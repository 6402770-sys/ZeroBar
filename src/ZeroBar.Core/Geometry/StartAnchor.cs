using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Geometry;

/// <summary>Punto de anclaje del Inicio (SPEC §Pipes, <c>toggle-at</c>): centro del botón Zero y borde de la barra hacia el centro de la pantalla.</summary>
public static class StartAnchor
{
    /// <param name="button">Rect del botón en píxeles físicos de pantalla.</param>
    /// <param name="edge">Borde de la pantalla donde está la barra.</param>
    /// <param name="barHeight">Alto lógico de la superficie (<c>Appearance.Height</c>).</param>
    /// <param name="scale">Escala de DPI de la barra.</param>
    /// <returns>(X, Y) en píxeles físicos: X = centro horizontal del botón; Y = borde interno de la superficie (el de arriba si la barra está abajo, el de abajo si está arriba).</returns>
    public static (int X, int Y) Compute(PixelRect button, BarEdge edge, int barHeight, double scale)
    {
        double centerX = button.X + button.Width / 2.0;
        double centerY = button.Y + button.Height / 2.0;
        double half = barHeight * scale / 2.0;
        double y = edge == BarEdge.Top ? centerY + half : centerY - half;
        return ((int)Math.Round(centerX, MidpointRounding.AwayFromZero), (int)Math.Round(y, MidpointRounding.AwayFromZero));
    }
}
