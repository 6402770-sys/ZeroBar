using System.Windows;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Settings;

/// <summary>
/// Vista previa de la barra sobre el escritorio (página Apariencia). Dibuja con <see cref="DrawingContext"/> (sin elementos hijos ni
/// timers): el escritorio, las superficies que da <see cref="BarPreviewLayout"/> (o sea <see cref="BarGeometry"/>) con el color y la opacidad de
/// la paleta, el contorno y los marcadores de los widgets. El monitor virtual ocupa todo el ancho de la vista; si es más alto que
/// <see cref="CardHeight"/> se recorta mostrando el borde donde está la barra. Se redibuja solo cuando <see cref="Show"/> o el tamaño cambian.
/// </summary>
public sealed class BarPreviewView : FrameworkElement
{
    public const double CardHeight = 220, CornerRadius = 7, FallbackWidth = 640;

    private Brush _desktop = Brushes.Transparent;
    private AppearanceSettings _appearance = new();
    private ZoneSettings _zones = new();
    private MonitorInfo _monitor = new(new PixelRect(0, 0, 1920, 1080), 1.0);
    private Brush _fill = Brushes.Transparent, _outline = Brushes.Transparent, _marker = Brushes.Transparent;

    private BarPreview? _preview;
    private double _previewWidth = -1;

    public BarPreviewView()
    {
        SnapsToDevicePixels = false;
        ClipToBounds = true;
    }

    /// <summary>El fondo del escritorio (fondo de pantalla o gradiente); se cambia pocas veces.</summary>
    public void SetDesktop(Brush desktop)
    {
        _desktop = desktop;
        InvalidateVisual();
    }

    /// <summary>
    /// Ajustes y colores nuevos. <paramref name="effective"/> es el fondo que la barra dibuja de verdad (con la transparencia del sistema
    /// ya considerada): Sólido y Transparente = relleno de la paleta (que ya viene resuelta para ese fondo, así que Transparente lleva su
    /// opacidad baja y deja ver el escritorio); Acrílico y Mica = su tinte.
    /// </summary>
    public void Show(AppearanceSettings appearance, ZoneSettings zones, MonitorInfo monitor, BarPalette palette, Backdrop effective)
    {
        _appearance = appearance.Normalized();
        _zones = zones;
        _monitor = monitor;
        _fill = BarResources.ToBrush(effective is Backdrop.Solid or Backdrop.Transparent ? palette.Background : palette.Tint);
        _outline = BarResources.ToBrush(palette.Outline);
        _marker = BarResources.ToBrush(palette.Text.WithPercent(30));
        _preview = null; // se recalcula con el ancho de la próxima medición
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : FallbackWidth;
        return new Size(width, Math.Min(CardHeight, Preview(width).Monitor.Height));
    }

    protected override void OnRender(DrawingContext dc)
    {
        Size size = RenderSize;
        if (size.Width <= 0 || size.Height <= 0) return;
        BarPreview p = Preview(size.Width);

        dc.PushClip(new RectangleGeometry(new Rect(size), CornerRadius, CornerRadius));
        // El monitor virtual se alinea al borde donde está la barra: abajo muestra la parte de abajo, arriba la de arriba.
        double dy = _appearance.Position == BarEdge.Top ? 0 : size.Height - p.Monitor.Height;
        dc.PushTransform(new TranslateTransform(0, dy));

        dc.DrawRectangle(_desktop, null, new Rect(0, 0, p.Monitor.Width, p.Monitor.Height));
        foreach (PreviewSurface s in p.Surfaces) DrawSurface(dc, s, p.OutlineThickness);
        foreach (PreviewMarker m in p.Markers) DrawMarker(dc, m);

        dc.Pop();
        dc.Pop();
    }

    private void DrawSurface(DrawingContext dc, PreviewSurface s, double outline)
    {
        PreviewRect r = s.Rect;
        dc.DrawRoundedRectangle(_fill, null, ToRect(r), s.Radius, s.Radius);
        if (outline <= 0) return;
        // El contorno va por dentro de la superficie (como el borde de un Border de WPF): el trazo se centra media línea hacia adentro.
        double half = outline / 2;
        if (r.Width <= outline || r.Height <= outline) return;
        var pen = new Pen(_outline, outline);
        pen.Freeze();
        double radius = Math.Max(0, s.Radius - half);
        dc.DrawRoundedRectangle(null, pen, new Rect(r.X + half, r.Y + half, r.Width - outline, r.Height - outline), radius, radius);
    }

    private void DrawMarker(DrawingContext dc, PreviewMarker m) =>
        dc.DrawRoundedRectangle(_marker, null, ToRect(m.Rect), m.Radius, m.Radius);

    private BarPreview Preview(double width)
    {
        if (_preview is null || _previewWidth != width)
        {
            double scale = BarPreviewLayout.ScaleFor(_monitor.Rect.Width, width);
            _preview = BarPreviewLayout.Compute(_monitor.Rect, _monitor.Scale, _appearance, _zones, scale);
            _previewWidth = width;
        }
        return _preview;
    }

    private static Rect ToRect(PreviewRect r) => new(r.X, r.Y, r.Width, r.Height);
}
