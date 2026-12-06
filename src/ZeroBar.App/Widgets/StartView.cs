using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ZeroBar.App.Bar;
using ZeroBar.App.Shell;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Ipc;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Botón Zero (SPEC §Diseño): celda 40 × alto con el ícono de ZeroStart a 24. Clic izquierdo → <c>toggle-at</c> a ZeroStart anclado
/// al centro del botón y al borde de la barra; con ZeroStart cerrado, lo lanza o abre el Inicio nativo según el ajuste (ver <see cref="ZeroStartClient"/>). Clic derecho: menú tipo Win+X (<see cref="QuickLinksMenu"/>).
/// </summary>
internal sealed class StartView : WidgetView
{
    private static readonly ZeroStartClient Client = new(action => Application.Current.Dispatcher.BeginInvoke(action));

    private readonly Border _cell;
    private readonly QuickLinksMenu _quickLinks;
    private bool _pressed, _refreshQueued;

    public StartView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        var icon = new Image
        {
            Width = 24,
            Height = 24,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        Loaded += (_, _) =>
        {
            icon.Source ??= TryLoadIcon((int)Math.Ceiling(24 * VisualTreeHelper.GetDpi(this).DpiScaleX));
            RefreshAnchor();
        };
        Unloaded += (_, _) => StartAnchorCache.Clear(this); // sacaron el widget: ZeroStart ya no tiene dónde anclarse

        _cell = new Border
        {
            Width = 40,
            Height = context.CellHeight,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent, // no nulo: así recibe el mouse
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true,
            Child = icon,
            ToolTip = L.T("Inicio", "Start"),
        };
        // Hover, apretado y achicado del ícono (el mouse queda capturado al apretar: la posición decide si sigue "encima").
        Motion.AttachPress(_cell, PressStyle.Icon);
        _cell.MouseLeftButtonDown += OnDown;
        _cell.MouseLeftButtonUp += OnUp;
        _cell.LostMouseCapture += (_, _) => _pressed = false;
        _cell.MouseRightButtonUp += OnRightUp;
        _quickLinks = new QuickLinksMenu(context.Services, OpenSearch);
        Child = _cell;
    }

    // Menú tipo Win+X del botón Zero: lo maneja el botón, no sube al menú del área vacía.
    private void OnRightUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        try { _quickLinks.Show(_cell); }
        catch (Exception ex) { Log.Error("inicio: no se pudo abrir el menú del botón Zero", ex); }
    }

    // "Buscar" del menú: el mismo toggle-at del clic izquierdo (con el ajuste de ZeroStart cerrado).
    private void OpenSearch()
    {
        if (PresentationSource.FromVisual(_cell) is null) return;
        StartAnchorReply anchor = ComputeAnchor();
        Client.Toggle(anchor.Edge, anchor.X, anchor.Y, Context.Services.WhenZeroStartClosed());
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = true;
        _cell.CaptureMouse();
        e.Handled = true;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        bool inside = new Rect(_cell.RenderSize).Contains(e.GetPosition(_cell));
        _cell.ReleaseMouseCapture();
        e.Handled = true;
        if (!inside || PresentationSource.FromVisual(_cell) is null) return;

        StartAnchorReply anchor = ComputeAnchor();
        Client.Toggle(anchor.Edge, anchor.X, anchor.Y, Context.Services.WhenZeroStartClosed());
    }

    /// <summary>El punto de anclaje según dónde está el botón ahora (requiere la vista en un <see cref="PresentationSource"/>).</summary>
    private StartAnchorReply ComputeAnchor()
    {
        Point topLeft = _cell.PointToScreen(new Point(0, 0));
        DpiScale dpi = VisualTreeHelper.GetDpi(_cell);
        var rect = new PixelRect(
            (int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y),
            (int)Math.Round(_cell.ActualWidth * dpi.DpiScaleX), (int)Math.Round(_cell.ActualHeight * dpi.DpiScaleY));
        BarEdge edge = Context.Services.Edge();
        (int x, int y) = StartAnchor.Compute(rect, edge, Context.BarHeight, dpi.DpiScaleX);
        return new StartAnchorReply(edge, x, y);
    }

    /// <summary>
    /// La posición del botón en pantalla pudo cambiar (la barra se acaba de dibujar: <see cref="ZeroBar.App.Bar.BarController"/> lo llama al final de
    /// cada render): vuelve a publicar el anclaje en <see cref="StartAnchorCache"/> cuando el layout ya se aplicó. Sin timer: va atado a
    /// los renders de la barra, que ya se juntan en una sola tanda, y varios pedidos seguidos hacen una sola medición.
    /// </summary>
    internal void RefreshAnchor()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        // Loaded está por debajo de Render: corre cuando el layout pendiente (los Canvas.SetLeft del render) ya se organizó.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _refreshQueued = false;
            if (!IsLoaded || PresentationSource.FromVisual(_cell) is null) return;
            StartAnchorCache.Set(this, ComputeAnchor());
        }));
    }

    private static ImageSource? TryLoadIcon(int size)
    {
        try { return LoadIcon(size); }
        catch (Exception) { return null; }
    }

    // Origen: ZeroStart/src/ZeroStart.App/AppIcon.cs
    private static ImageSource LoadIcon(int size)
    {
        var decoder = new IconBitmapDecoder(new Uri("pack://application:,,,/Assets/zerostart.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        BitmapFrame best = decoder.Frames[0];
        foreach (var f in decoder.Frames)
            if (f.PixelWidth >= size && (best.PixelWidth < size || f.PixelWidth < best.PixelWidth)) best = f;
        best.Freeze();
        return best;
    }
}
