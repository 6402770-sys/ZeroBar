using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZeroBar.App.Shell;
using ZeroBar.App.Theming;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Botón Zero (SPEC §Diseño): celda 40 × alto con el ícono de ZeroStart a 24. Clic izquierdo → <c>toggle-at</c> a ZeroStart anclado
/// al centro del botón y al borde de la barra; sin ZeroStart, abre el Inicio nativo. Clic derecho: sube al menú de la barra.
/// </summary>
internal sealed class StartView : WidgetView
{
    private static readonly ZeroStartClient Client = new(action => Application.Current.Dispatcher.BeginInvoke(action));

    private readonly Border _cell;
    private bool _pressed;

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
        Loaded += (_, _) => icon.Source ??= TryLoadIcon((int)Math.Ceiling(24 * VisualTreeHelper.GetDpi(this).DpiScaleX));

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
        _cell.MouseEnter += (_, _) => UpdateBackground();
        _cell.MouseLeave += (_, _) => UpdateBackground();
        _cell.MouseLeftButtonDown += OnDown;
        _cell.MouseLeftButtonUp += OnUp;
        _cell.LostMouseCapture += (_, _) => { _pressed = false; UpdateBackground(); };
        Child = _cell;
    }

    private void UpdateBackground()
    {
        if (_cell.IsMouseOver || _pressed) _cell.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
        else _cell.Background = Brushes.Transparent;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = true;
        _cell.CaptureMouse();
        UpdateBackground();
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

        Point topLeft = _cell.PointToScreen(new Point(0, 0));
        DpiScale dpi = VisualTreeHelper.GetDpi(_cell);
        var rect = new PixelRect(
            (int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y),
            (int)Math.Round(_cell.ActualWidth * dpi.DpiScaleX), (int)Math.Round(_cell.ActualHeight * dpi.DpiScaleY));
        BarEdge edge = Context.Services.Edge();
        (int x, int y) = StartAnchor.Compute(rect, edge, Context.BarHeight, dpi.DpiScaleX);
        Client.Toggle(edge, x, y);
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
