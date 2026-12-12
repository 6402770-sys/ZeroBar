using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Geometry;

/// <summary>Rect en unidades de la vista previa (píxeles de pantalla × escala de la vista previa; coordenadas del monitor virtual).</summary>
public readonly record struct PreviewRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public PreviewRect Intersect(PreviewRect other)
    {
        double x0 = Math.Max(X, other.X), y0 = Math.Max(Y, other.Y);
        double x1 = Math.Min(Right, other.Right), y1 = Math.Min(Bottom, other.Bottom);
        return x1 <= x0 || y1 <= y0 ? new(x0, y0, 0, 0) : new(x0, y0, x1 - x0, y1 - y0);
    }
}

/// <summary>Cómo se dibuja el marcador de un widget en la vista previa.</summary>
public enum PreviewMarkerKind
{
    /// <summary>Cuadradito redondeado (ícono).</summary>
    Icon,

    /// <summary>Rectángulo bajo y angosto (texto: reloj, multimedia, CPU/RAM).</summary>
    Block,

    /// <summary>Rectángulo alto (la fila de botones de tareas).</summary>
    Tasks,

    /// <summary>Raya vertical fina.</summary>
    Separator,
}

/// <summary>Una superficie de la barra (isla o barra entera) con su radio, en unidades de la vista previa.</summary>
public sealed record PreviewSurface(PreviewRect Rect, double Radius);

/// <summary>Marcador de un widget (<paramref name="Type"/> es el de <see cref="WidgetTypes"/>), ya recortado a su zona.</summary>
public sealed record PreviewMarker(string Type, PreviewMarkerKind Kind, PreviewRect Rect, double Radius);

/// <param name="Monitor">El monitor virtual entero (origen 0,0).</param>
/// <param name="Window">La ventana de la barra dentro del monitor.</param>
/// <param name="OutlineThickness">Grosor del contorno en unidades de la vista previa (0 = sin contorno; nunca menos de 1 si hay contorno, para que se vea).</param>
public sealed record BarPreview(
    PreviewRect Monitor,
    PreviewRect Window,
    IReadOnlyList<PreviewSurface> Surfaces,
    IReadOnlyList<PreviewMarker> Markers,
    double OutlineThickness);

/// <summary>
/// Vista previa de la barra en la Configuración (SPEC §Diseño → Configuración → Apariencia). No calcula geometría propia: usa
/// <see cref="BarGeometry"/> (y <see cref="ZoneLayout.FitTasks(BarGeometryInput, BarZone, double, TasksMeasure)"/> para comprimir las tareas,
/// igual que la barra real) con anchos aproximados fijos por tipo de widget en vez de los medidos, y escala el resultado al tamaño de la tarjeta.
/// </summary>
public static class BarPreviewLayout
{
    private const double IconSize = 20, BlockHeight = 10, TasksHeight = 26;
    private const double TasksCell = 40, TasksOverflowButton = 32;
    private const int TasksSample = 5;
    private const double GroupPadding = 4;

    /// <param name="Width">Ancho en píxeles lógicos.</param>
    /// <param name="Cells">Cantidad de ícono-celdas iguales en las que se reparte el ancho (solo <see cref="PreviewMarkerKind.Icon"/>).</param>
    private readonly record struct WidgetSpec(double Width, PreviewMarkerKind? Kind, int Cells = 1);

    /// <summary>Ancho aproximado de un widget en píxeles lógicos (el reloj es más ancho con la fecha: alto de la barra ≥ 44).</summary>
    public static double ApproxWidth(string type, int barHeight) => Spec(type, barHeight).Width;

    /// <summary>Escala de píxeles de pantalla a unidades de la vista previa para que el monitor ocupe todo el ancho de la tarjeta.</summary>
    public static double ScaleFor(double monitorWidthPx, double cardWidth) =>
        monitorWidthPx > 0 && cardWidth > 0 && double.IsFinite(cardWidth) ? cardWidth / monitorWidthPx : 1;

    /// <param name="monitor">Tamaño del monitor en píxeles físicos (solo importan Width y Height).</param>
    /// <param name="monitorScale">DPI / 96 del monitor.</param>
    /// <param name="previewScale">Ver <see cref="ScaleFor"/>.</param>
    public static BarPreview Compute(
        PixelRect monitor, double monitorScale, AppearanceSettings appearance, ZoneSettings zones, double previewScale)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        ArgumentNullException.ThrowIfNull(zones);
        AppearanceSettings a = appearance.Normalized();
        double dpi = double.IsFinite(monitorScale) && monitorScale > 0 ? monitorScale : 1;
        double s = double.IsFinite(previewScale) && previewScale > 0 ? previewScale : 1;
        var mon = new PixelRect(0, 0, Math.Max(0, monitor.Width), Math.Max(0, monitor.Height));

        BarZone[] order = [BarZone.Left, BarZone.Center, BarZone.Right];
        var specs = order.ToDictionary(z => z, z => Items(zones[z], a.Height));
        var widths = new ZoneWidths(ZoneWidth(specs[BarZone.Left]), ZoneWidth(specs[BarZone.Center]), ZoneWidth(specs[BarZone.Right]));
        var input = new BarGeometryInput(mon, dpi, a, widths);

        // Las tareas son el único widget que se comprime: mismo ajuste que BarController.FitTasks.
        var tasksFitted = order.ToDictionary(z => z, _ => TasksCell * TasksSample);
        foreach (BarZone zone in order)
        {
            if (!specs[zone].Any(w => w.Type == WidgetTypes.Tasks)) continue;
            double rest = Math.Max(0, input.Content[zone] - TasksCell * TasksSample);
            var measure = new TasksMeasure(TasksSample, TasksCell * TasksSample, TasksCell, TasksOverflowButton);
            var (fit, fitted) = ZoneLayout.FitTasks(input, zone, rest, measure);
            tasksFitted[zone] = fit.Width;
            input = fitted;
        }

        BarLayout layout = BarGeometry.Compute(input);
        double winX = layout.Window.X, winY = layout.Window.Y;

        var surfaces = layout.Surfaces
            .Select(sf => new PreviewSurface(Scale(sf.Rect, winX, winY, s), sf.Radius * s))
            .ToList();

        var markers = new List<PreviewMarker>();
        foreach (var slot in layout.Slots)
        {
            var items = specs[slot.Zone];
            double tasks = tasksFitted[slot.Zone];
            double natural = items.Sum(w => WidthOf(w.Type, w.Spec, tasks)) * dpi;
            double x = slot.Zone switch
            {
                BarZone.Left => slot.Rect.X,
                BarZone.Right => slot.Rect.Right - natural,
                _ => slot.Rect.X + (slot.Rect.Width - natural) / 2,
            };
            double cy = winY + slot.Rect.Y + slot.Rect.Height / 2.0;
            var bounds = Scale(slot.Rect, winX, winY, s);
            foreach (var (type, spec) in items)
            {
                double w = WidthOf(type, spec, tasks) * dpi;
                AddMarkers(markers, type, spec, winX + x, w, cy, dpi, s, bounds);
                x += w;
            }
        }

        double outline = a.OutlineWidth <= 0 ? 0 : Math.Max(1, a.OutlineWidth * dpi * s);
        return new BarPreview(
            new PreviewRect(0, 0, mon.Width * s, mon.Height * s),
            Scale(layout.Window, 0, 0, s),
            surfaces, markers, outline);
    }

    private static void AddMarkers(List<PreviewMarker> list, string type, WidgetSpec spec, double x, double width, double centerY,
        double dpi, double s, PreviewRect bounds)
    {
        if (spec.Kind is not { } kind || width <= 0) return;
        switch (kind)
        {
            case PreviewMarkerKind.Icon:
            {
                double cell = width / Math.Max(1, spec.Cells), size = IconSize * dpi;
                for (int i = 0; i < Math.Max(1, spec.Cells); i++)
                    Add(list, type, kind, x + i * cell + (cell - size) / 2, centerY - size / 2, size, size, 5 * dpi, s, bounds);
                break;
            }
            case PreviewMarkerKind.Block:
            {
                double inset = 4 * dpi, h = BlockHeight * dpi;
                Add(list, type, kind, x + inset, centerY - h / 2, width - 2 * inset, h, 3 * dpi, s, bounds);
                break;
            }
            case PreviewMarkerKind.Tasks:
            {
                double inset = 2 * dpi, h = TasksHeight * dpi;
                Add(list, type, kind, x + inset, centerY - h / 2, width - 2 * inset, h, 6 * dpi, s, bounds);
                break;
            }
            default:
            {
                double h = 16 * dpi;
                Add(list, type, kind, x + (width - dpi) / 2, centerY - h / 2, dpi, h, 0, s, bounds);
                break;
            }
        }
    }

    private static void Add(List<PreviewMarker> list, string type, PreviewMarkerKind kind,
        double x, double y, double w, double h, double radius, double s, PreviewRect bounds)
    {
        var rect = new PreviewRect(x * s, y * s, w * s, h * s).Intersect(bounds);
        if (rect.Width <= 0 || rect.Height <= 0) return;
        list.Add(new PreviewMarker(type, kind, rect, Math.Min(radius * s, Math.Min(rect.Width, rect.Height) / 2)));
    }

    private static PreviewRect Scale(PixelRect r, double offsetX, double offsetY, double s) =>
        new((r.X + offsetX) * s, (r.Y + offsetY) * s, r.Width * s, r.Height * s);

    /// <summary>
    /// Los widgets de una zona en orden, con los de un grupo en línea (aplanados) entre 4 px de relleno a cada lado; un grupo vacío no aporta nada.
    /// </summary>
    private static List<(string Type, WidgetSpec Spec)> Items(IReadOnlyList<WidgetInstance> widgets, int barHeight)
    {
        var items = new List<(string Type, WidgetSpec Spec)>();
        foreach (var w in widgets)
        {
            if (w.Type != WidgetTypes.Group) { items.Add((w.Type, Spec(w.Type, barHeight))); continue; }
            var inner = Items(w.Children ?? [], barHeight);
            if (inner.Count == 0) continue;
            items.Add((w.Type, new WidgetSpec(GroupPadding, null)));
            items.AddRange(inner);
            items.Add((w.Type, new WidgetSpec(GroupPadding, null)));
        }
        return items;
    }

    private static double ZoneWidth(List<(string Type, WidgetSpec Spec)> items) => items.Sum(w => w.Spec.Width);

    private static double WidthOf(string type, WidgetSpec spec, double tasksFitted) => type == WidgetTypes.Tasks ? tasksFitted : spec.Width;

    // Un "X de Windows" mide lo mismo que su widget propio (la celda es la misma).
    private static WidgetSpec Spec(string type, int barHeight) => WidgetTypes.NativeTwinOf(type) is { } own ? Spec(own, barHeight) : type switch
    {
        WidgetTypes.Start => new(40, PreviewMarkerKind.Icon),
        WidgetTypes.Tasks => new(TasksCell * TasksSample, PreviewMarkerKind.Tasks),
        WidgetTypes.Tray => new(64, PreviewMarkerKind.Icon, 2),
        WidgetTypes.Clock => new(barHeight >= 44 ? 72 : 56, PreviewMarkerKind.Block),
        WidgetTypes.Volume or WidgetTypes.Network or WidgetTypes.Battery or WidgetTypes.Mic or WidgetTypes.Brightness or WidgetTypes.Bluetooth => new(36, PreviewMarkerKind.Icon),
        WidgetTypes.PowerPlan => new(150, PreviewMarkerKind.Block),
        WidgetTypes.Language => new(44, PreviewMarkerKind.Block),
        WidgetTypes.WinTitle => new(150, PreviewMarkerKind.Block),
        WidgetTypes.WinControls => new(84, PreviewMarkerKind.Icon, 3),
        WidgetTypes.RecycleBin => new(36, PreviewMarkerKind.Icon),
        WidgetTypes.Desktops => new(84, PreviewMarkerKind.Icon, 3),
        WidgetTypes.Weather => new(60, PreviewMarkerKind.Block),
        WidgetTypes.Pomodoro => new(52, PreviewMarkerKind.Block),
        WidgetTypes.Notes => new(36, PreviewMarkerKind.Icon),
        WidgetTypes.DoNotDisturb => new(36, PreviewMarkerKind.Icon),
        WidgetTypes.PowerMenu or WidgetTypes.Switcher or WidgetTypes.Control => new(36, PreviewMarkerKind.Icon),
        WidgetTypes.Apps => new(32 * 3, PreviewMarkerKind.Icon, 3),
        WidgetTypes.Custom => new(96, PreviewMarkerKind.Block),
        WidgetTypes.Servers => new(52, PreviewMarkerKind.Block),
        WidgetTypes.Notifications or WidgetTypes.NotificationCenter => new(52, PreviewMarkerKind.Block),
        WidgetTypes.Updates => new(52, PreviewMarkerKind.Block),
        WidgetTypes.Wallpaper or WidgetTypes.VsCode => new(52, PreviewMarkerKind.Block),
        WidgetTypes.Media => new(176, PreviewMarkerKind.Block),
        WidgetTypes.Stats => new(56, PreviewMarkerKind.Block),
        WidgetTypes.Disk or WidgetTypes.Gpu => new(56, PreviewMarkerKind.Block),
        WidgetTypes.Traffic => new(barHeight >= 44 ? 76 : 150, PreviewMarkerKind.Block),
        WidgetTypes.Spacer => new(12, null),
        WidgetTypes.Separator => new(9, PreviewMarkerKind.Separator),
        _ => new(0, null),
    };
}
