using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Geometry;

/// <summary>Rect en píxeles físicos enteros. <see cref="Right"/>/<see cref="Bottom"/> son exclusivos.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public PixelRect Inflate(int d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);

    public PixelRect Intersect(PixelRect other)
    {
        int x0 = Math.Max(X, other.X), y0 = Math.Max(Y, other.Y);
        int x1 = Math.Min(Right, other.Right), y1 = Math.Min(Bottom, other.Bottom);
        return x1 <= x0 || y1 <= y0 ? new(x0, y0, 0, 0) : new(x0, y0, x1 - x0, y1 - y0);
    }

    public bool Contains(PixelRect other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;
}

/// <summary>Ancho medido del contenido de cada zona, en píxeles lógicos (96 DPI). 0 = zona vacía.</summary>
public readonly record struct ZoneWidths(double Left, double Center, double Right)
{
    public double this[BarZone zone] => zone switch
    {
        BarZone.Left => Left,
        BarZone.Right => Right,
        _ => Center,
    };

    public ZoneWidths With(BarZone zone, double width) => zone switch
    {
        BarZone.Left => this with { Left = width },
        BarZone.Right => this with { Right = width },
        _ => this with { Center = width },
    };
}

/// <param name="Monitor">Rect del monitor en píxeles físicos de pantalla (el monitor entero, no el área de trabajo).</param>
/// <param name="Scale">DPI / 96 (1.0 = 100 %, 1.5 = 150 %).</param>
/// <param name="Appearance">Ajustes de bordes; se normalizan (rangos) antes de usarse.</param>
/// <param name="Content">Ancho del contenido de cada zona, en píxeles lógicos.</param>
public sealed record BarGeometryInput(PixelRect Monitor, double Scale, AppearanceSettings Appearance, ZoneWidths Content);

/// <summary>Una superficie visible (isla o barra entera). <see cref="Zone"/> es null si la superficie contiene todas las zonas.</summary>
public sealed record BarSurface(BarZone? Zone, PixelRect Rect, int Radius);

/// <summary>
/// Parte de la región de la ventana (hit-test): la superficie 2 px hacia afuera con radio + 2, recortada a la ventana (con 1 px la
/// escalera de <c>CreateRoundRectRgn</c>, que redondea hacia adentro abajo y a la derecha, mordía el antialiasing de la curva).
/// Para <c>CreateRoundRectRgn</c> el ancho/alto de la elipse es <c>2 * Radius</c>; Radius 0 = rect simple.
/// </summary>
public sealed record HitRegion(PixelRect Rect, int Radius);

/// <summary>Dónde va el contenido de una zona (ya sin el relleno interno de la superficie).</summary>
public sealed record ZoneSlot(BarZone Zone, PixelRect Rect);

/// <summary>
/// Resultado de <see cref="BarGeometry.Compute"/>. <see cref="Window"/> y <see cref="Reserved"/> en coordenadas de pantalla;
/// superficies, regiones y slots relativos a la ventana. Todo en píxeles físicos.
/// </summary>
public sealed record BarLayout(
    PixelRect Window,
    PixelRect Reserved,
    IReadOnlyList<BarSurface> Surfaces,
    IReadOnlyList<HitRegion> HitRegions,
    IReadOnlyList<ZoneSlot> Slots);

/// <summary>
/// Geometría de la barra (SPEC §Bordes dinámicos, docs/SPIKE-render.md §Técnica elegida). Función pura: nada más en la app
/// calcula rects de la barra.
/// <list type="bullet">
/// <item>La ventana ocupa el ancho del monitor; su alto es el de la barra más el margen al borde de los dos lados
/// (Docked: solo el alto). No depende del contenido, así que no cambia al animar.</item>
/// <item>Rect reservado (AppBar): Docked = la ventana; con "Reservar el margen" = la ventana; sin él = margen al borde +
/// alto (las maximizadas llegan hasta la barra). Con auto-ocultar no se reserva nada (alto 0).</item>
/// <item>Docked ignora radio y margen. Si el contenido no entra, se recorta para no salir del monitor ni pisar otra
/// zona (la compresión de <c>tasks</c> la decide antes <see cref="Layout.ZoneLayout"/>).</item>
/// </list>
/// </summary>
public static class BarGeometry
{
    /// <summary>Relleno horizontal entre el borde de cada superficie y su contenido, en píxeles lógicos.</summary>
    public const double ContentPadding = 4;

    public static BarLayout Compute(BarGeometryInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var m = Metrics.From(input);

        int windowHeight = m.Height + 2 * m.EdgeMargin;
        var mon = input.Monitor;
        bool top = m.Edge == BarEdge.Top;
        var window = new PixelRect(mon.X, top ? mon.Y : mon.Bottom - windowHeight, m.MonitorWidth, windowHeight);

        int reservedHeight = m.AutoHide != AutoHideMode.Never ? 0
            : m.Mode == BarMode.Docked || m.ReserveMargin ? windowHeight
            : m.EdgeMargin + m.Height;
        var reserved = new PixelRect(mon.X, top ? mon.Y : mon.Bottom - reservedHeight, m.MonitorWidth, reservedHeight);

        var surfaces = new List<BarSurface>(3);
        var slots = new List<ZoneSlot>(3);
        switch (m.Mode)
        {
            case BarMode.Islands: LayoutIslands(m, surfaces, slots); break;
            case BarMode.Dynamic: LayoutDynamic(m, surfaces, slots); break;
            default: LayoutFullWidth(m, surfaces, slots); break;
        }

        var bounds = new PixelRect(0, 0, window.Width, window.Height);
        var hit = new List<HitRegion>(surfaces.Count);
        foreach (var s in surfaces)
        {
            hit.Add(m.Mode == BarMode.Docked
                ? new HitRegion(s.Rect.Intersect(bounds), 0)
                : new HitRegion(s.Rect.Inflate(2).Intersect(bounds), s.Radius > 0 ? s.Radius + 2 : 0));
        }

        return new BarLayout(window, reserved, surfaces, hit, slots);
    }

    /// <summary>
    /// Ancho máximo (píxeles lógicos) que puede tener el contenido de <paramref name="zone"/> sin recortarse, con las otras
    /// zonas como vienen en <see cref="BarGeometryInput.Content"/> (el valor de <paramref name="zone"/> se ignora).
    /// </summary>
    public static double MaxZoneWidth(BarGeometryInput input, BarZone zone)
    {
        ArgumentNullException.ThrowIfNull(input);
        var m = Metrics.From(input);
        int l = zone == BarZone.Left ? 0 : m.L;
        int c = zone == BarZone.Center ? 0 : m.C;
        int r = zone == BarZone.Right ? 0 : m.R;
        int gap = m.Gap, pad2 = 2 * m.Pad;

        int max;
        switch (m.Mode)
        {
            case BarMode.Islands:
            {
                int wl = l > 0 ? l + pad2 : 0, wc = c > 0 ? c + pad2 : 0, wr = r > 0 ? r + pad2 : 0;
                max = zone switch
                {
                    BarZone.Center => m.Inner - 2 * Math.Max(Side(wl, gap), Side(wr, gap)),
                    BarZone.Left => SideMax(m.Inner, wr, wc, gap),
                    _ => SideMax(m.Inner, wl, wc, gap),
                } - pad2;
                break;
            }
            case BarMode.Dynamic:
            {
                int others = (l > 0 ? 1 : 0) + (c > 0 ? 1 : 0) + (r > 0 ? 1 : 0);
                max = m.Inner - pad2 - l - c - r - gap * others;
                break;
            }
            default:
            {
                int aw = Math.Max(0, m.Inner - pad2);
                max = zone switch
                {
                    BarZone.Center => aw - 2 * Math.Max(Side(l, gap), Side(r, gap)),
                    BarZone.Left => SideMax(aw, r, c, gap),
                    _ => SideMax(aw, l, c, gap),
                };
                break;
            }
        }
        return Math.Max(0, max) / m.Scale;
    }

    // Espacio que ocupa una zona lateral contando la separación con el centro (0 si está vacía).
    private static int Side(int width, int gap) => width > 0 ? width + gap : 0;

    // Máximo de una zona lateral: no pisar la del lado opuesto ni la del centro (que va centrada).
    private static int SideMax(int available, int opposite, int center, int gap) =>
        Math.Min(available - Side(opposite, gap), center > 0 ? (available - center) / 2 - gap : available);

    private static void LayoutFullWidth(in Metrics m, List<BarSurface> surfaces, List<ZoneSlot> slots)
    {
        var rect = new PixelRect(m.SideMargin, m.EdgeMargin, m.Inner, m.Height);
        int radius = m.Mode == BarMode.Docked ? 0 : Math.Min(m.Radius, m.Height / 2);
        surfaces.Add(new BarSurface(null, rect, radius));

        int x0 = rect.X + m.Pad, aw = Math.Max(0, rect.Width - 2 * m.Pad);
        int l = Math.Min(m.L, aw);
        int r = Math.Min(m.R, Math.Max(0, aw - l - (l > 0 ? m.Gap : 0)));
        int c = Math.Min(m.C, Math.Max(0, aw - 2 * Math.Max(Side(l, m.Gap), Side(r, m.Gap))));
        AddSlot(slots, BarZone.Left, x0, l, m);
        AddSlot(slots, BarZone.Center, x0 + (aw - c) / 2, c, m);
        AddSlot(slots, BarZone.Right, x0 + aw - r, r, m);
    }

    private static void LayoutIslands(in Metrics m, List<BarSurface> surfaces, List<ZoneSlot> slots)
    {
        int pad2 = 2 * m.Pad, x0 = m.SideMargin;
        int wl = m.L > 0 ? Math.Min(m.L + pad2, m.Inner) : 0;
        int wr = m.R > 0 ? Math.Min(m.R + pad2, Math.Max(0, m.Inner - Side(wl, m.Gap))) : 0;
        int wc = m.C > 0 ? Math.Min(m.C + pad2, Math.Max(0, m.Inner - 2 * Math.Max(Side(wl, m.Gap), Side(wr, m.Gap)))) : 0;
        AddIsland(BarZone.Left, x0, wl, m, surfaces, slots);
        AddIsland(BarZone.Center, x0 + (m.Inner - wc) / 2, wc, m, surfaces, slots);
        AddIsland(BarZone.Right, x0 + m.Inner - wr, wr, m, surfaces, slots);
    }

    private static void LayoutDynamic(in Metrics m, List<BarSurface> surfaces, List<ZoneSlot> slots)
    {
        Span<(BarZone Zone, int Width)> zones = [(BarZone.Left, m.L), (BarZone.Center, m.C), (BarZone.Right, m.R)];
        int count = 0, sum = 0;
        foreach (var z in zones)
            if (z.Width > 0) { count++; sum += z.Width; }
        if (count == 0) return;

        int width = Math.Min(sum + m.Gap * (count - 1) + 2 * m.Pad, m.Inner);
        if (width <= 0) return;
        int x = m.SideMargin + (m.Inner - width) / 2;
        surfaces.Add(new BarSurface(null, new PixelRect(x, m.EdgeMargin, width, m.Height), CapsuleRadius(m, width)));

        int cursor = x + m.Pad, end = x + width - m.Pad;
        foreach (var z in zones)
        {
            if (z.Width <= 0) continue;
            int w = Math.Min(z.Width, Math.Max(0, end - cursor));
            AddSlot(slots, z.Zone, cursor, w, m);
            cursor += w + m.Gap;
        }
    }

    private static void AddIsland(BarZone zone, int x, int width, in Metrics m, List<BarSurface> surfaces, List<ZoneSlot> slots)
    {
        if (width <= 0) return;
        surfaces.Add(new BarSurface(zone, new PixelRect(x, m.EdgeMargin, width, m.Height), CapsuleRadius(m, width)));
        AddSlot(slots, zone, x + m.Pad, Math.Max(0, width - 2 * m.Pad), m);
    }

    private static void AddSlot(List<ZoneSlot> slots, BarZone zone, int x, int width, in Metrics m)
    {
        if (width > 0) slots.Add(new ZoneSlot(zone, new PixelRect(x, m.EdgeMargin, width, m.Height)));
    }

    private static int CapsuleRadius(in Metrics m, int width) => Math.Min(m.Radius, Math.Min(m.Height, width) / 2);

    /// <summary>Ajustes ya normalizados y pasados a píxeles físicos.</summary>
    private readonly record struct Metrics(
        BarMode Mode, BarEdge Edge, AutoHideMode AutoHide, bool ReserveMargin, double Scale,
        int Height, int EdgeMargin, int SideMargin, int Radius, int Gap, int Pad,
        int MonitorWidth, int Inner, int L, int C, int R)
    {
        public static Metrics From(BarGeometryInput input)
        {
            var a = (input.Appearance ?? new AppearanceSettings()).Normalized();
            double scale = double.IsFinite(input.Scale) && input.Scale > 0 ? input.Scale : 1.0;
            bool docked = a.Mode == BarMode.Docked;
            int px(double logical) => ToPhysical(logical, scale);

            int monitorWidth = Math.Max(0, input.Monitor.Width);
            int sideMargin = docked ? 0 : Math.Min(px(a.SideMargin), monitorWidth / 2);
            return new Metrics(
                a.Mode, a.Position, a.AutoHide, a.ReserveMargin, scale,
                Height: px(a.Height),
                EdgeMargin: docked ? 0 : px(a.EdgeMargin),
                SideMargin: sideMargin,
                Radius: docked ? 0 : px(a.CornerRadius),
                Gap: px(a.IslandGap),
                Pad: px(ContentPadding),
                MonitorWidth: monitorWidth,
                Inner: monitorWidth - 2 * sideMargin,
                L: px(input.Content.Left),
                C: px(input.Content.Center),
                R: px(input.Content.Right));
        }
    }

    private static int ToPhysical(double logical, double scale)
    {
        if (!double.IsFinite(logical) || logical <= 0) return 0;
        double v = logical * scale;
        return v >= int.MaxValue / 8 ? int.MaxValue / 8 : (int)Math.Round(v, MidpointRounding.AwayFromZero);
    }
}
