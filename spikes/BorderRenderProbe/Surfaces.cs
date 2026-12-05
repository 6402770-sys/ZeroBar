// Spike T2b (descartable). Las tres islas en cada técnica.
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinRT;
using WUC = Windows.UI.Composition;

namespace BorderRenderProbe;

/// <summary>Geometría fija del probe (px físicos = DIP a 100 %).</summary>
internal static class Geo
{
    public static int W => (int)SystemParameters.PrimaryScreenWidth;
    public static int ScreenH => (int)SystemParameters.PrimaryScreenHeight;
    public const int H = 44, Margin = 8, LeftW = 220, RightW = 260, CenterSmall = 280, CenterBig = 520;
    public static int IslandY => ScreenH - 60 - H;           // 1336 en 1440
    public static int WinY => IslandY - Margin;               // ventana única: alto + 2 márgenes
    public const int WinH = H + 2 * Margin;
    public static Int32Rect Left => new(Margin, IslandY, LeftW, H);
    public static Int32Rect Right => new(W - Margin - RightW, IslandY, RightW, H);
    public static Int32Rect Center(double w) => new((int)Math.Round((W - w) / 2), IslandY, (int)Math.Round(w), H);
    public static readonly Color Fill = Color.FromArgb(0xEB, 0x1C, 0x1E, 0x24); // #1C1E24 al 92 %
    public static readonly Color Stroke = Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF); // blanco 8 %
}

internal interface IBarSurface
{
    string Name { get; }
    void Show();
    void SetRadius(int r);
    void SetStroke(bool on);
    void AnimateCenter(double from, double to);
    nint[] Hwnds { get; }
    void Close();
}

internal static class Content
{
    public static FrameworkElement Make(string label)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in new[] { Colors.Tomato, Colors.MediumSeaGreen, Colors.DodgerBlue, Colors.Goldenrod })
            sp.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(c), Margin = new Thickness(4, 0, 4, 0) });
        sp.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        return sp;
    }

    public static Window NewWindow(bool layered, Int32Rect r)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            ShowActivated = false, AllowsTransparency = layered, Background = Brushes.Transparent,
            Left = r.X, Top = r.Y, Width = r.Width, Height = r.Height, Title = "BorderRenderProbe",
            UseLayoutRounding = true,
        };
        w.SourceInitialized += (_, _) =>
        {
            nint h = new WindowInteropHelper(w).Handle;
            nint ex = Native.GetWindowLongPtrW(h, Native.GWL_EXSTYLE);
            Native.SetWindowLongPtrW(h, Native.GWL_EXSTYLE, ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        };
        return w;
    }

    /// <summary>Ventana no layered con el marco de DWM extendido a todo el cliente: WPF limpia a transparente y DWM respeta el alfa.</summary>
    public static void MakeGlass(nint h)
    {
        HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
        var m = new Native.MARGINS { L = -1, R = -1, T = -1, B = -1 };
        Native.DwmExtendFrameIntoClientArea(h, ref m);
        Native.SetDwmInt(h, 34, unchecked((int)0xFFFFFFFE)); // DWMWA_BORDER_COLOR = DWMWA_COLOR_NONE
    }

    public static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly Duration Dur = new(TimeSpan.FromMilliseconds(150));
}

/// <summary>(a) una ventana layered (AllowsTransparency) · (a2) una ventana no layered con glass + región rectangular ·
/// (c) como a2 + Windows.UI.Composition debajo (host backdrop + clip redondeado).</summary>
internal sealed class SingleWindowSurface : IBarSurface
{
    readonly bool _layered, _composition;
    readonly string _backdrop;
    readonly Window _win;
    readonly Canvas _canvas = new();
    readonly Border[] _isl = new Border[3];
    int _radius = 12;
    nint _h;
    double _centerW = Geo.CenterSmall;
    // composición
    WUC.Compositor _comp;
    Windows.UI.Composition.Desktop.DesktopWindowTarget _target;
    readonly WUC.ContainerVisual[] _cv = new WUC.ContainerVisual[3];
    readonly WUC.CompositionRoundedRectangleGeometry[] _geo = new WUC.CompositionRoundedRectangleGeometry[3];
    static object _dqController;

    // c2: la composición vive en una ventana de atrás (_back); la de adelante (_win, dueña = _back) tiene WPF.
    readonly bool _split;
    readonly Window _back;
    nint _hBack, _hComp;

    public string Name { get; }
    public nint[] Hwnds => _split ? [_h, _hBack] : [_h];

    public SingleWindowSurface(string name, bool layered, bool composition, string backdrop, bool split = false)
    {
        Name = name; _layered = layered; _composition = composition; _backdrop = backdrop; _split = split;
        _win = Content.NewWindow(layered, new Int32Rect(0, Geo.WinY, Geo.W, Geo.WinH));
        if (split)
        {
            _back = Content.NewWindow(false, new Int32Rect(0, Geo.WinY, Geo.W, Geo.WinH));
            _back.SourceInitialized += (_, _) =>
            {
                _hBack = _hComp = new WindowInteropHelper(_back).Handle;
                Content.MakeGlass(_hBack);
                Native.SetDwmInt(_hBack, 33, 1);
                SetRegion(_hBack, _centerW);
                InitComposition();
            };
        }
        var labels = new[] { "Izquierda", "Centro", "Derecha" };
        for (int i = 0; i < 3; i++)
        {
            _isl[i] = new Border
            {
                Height = Geo.H, CornerRadius = new CornerRadius(_radius),
                Background = composition ? Brushes.Transparent : new SolidColorBrush(Geo.Fill),
                BorderBrush = new SolidColorBrush(Geo.Stroke), BorderThickness = new Thickness(composition && CompStroke ? 0 : 1),
                Child = Content.Make(labels[i]), SnapsToDevicePixels = false,
            };
            Canvas.SetTop(_isl[i], Geo.Margin);
            _canvas.Children.Add(_isl[i]);
        }
        Place(0, Geo.Left); Place(1, Geo.Center(_centerW)); Place(2, Geo.Right);
        _win.Content = _canvas;
        _win.SourceInitialized += (_, _) =>
        {
            _h = new WindowInteropHelper(_win).Handle;
            if (!layered)
            {
                Content.MakeGlass(_h);
                Native.SetDwmInt(_h, 33, 1); // DWMWA_WINDOW_CORNER_PREFERENCE = DONOTROUND
                UpdateRegion(_centerW);
            }
            if (composition && !split) { _hComp = _h; InitComposition(); }
        };
    }

    void Place(int i, Int32Rect r) { _isl[i].Width = r.Width; Canvas.SetLeft(_isl[i], r.X); }

    void UpdateRegion(double centerW)
    {
        if (!_layered) SetRegion(_h, centerW);
        if (_split) SetRegion(_hBack, centerW);
    }

    void SetRegion(nint hwnd, double centerW)
    {
        nint rgn = Native.CreateRectRgn(0, 0, 0, 0);
        foreach (var r in new[] { Geo.Left, Geo.Center(centerW), Geo.Right })
        {
            nint part = Environment.GetEnvironmentVariable("PROBE_RGN_ROUND") == "1"
                ? Native.CreateRoundRectRgn(r.X - 1, Geo.Margin - 1, r.X + r.Width + 2, Geo.Margin + Geo.H + 2, 2 * _radius + 2, 2 * _radius + 2) // redondeada, 1 px hacia afuera
                : Native.CreateRectRgn(r.X, Geo.Margin, r.X + r.Width, Geo.Margin + Geo.H);
            Native.CombineRgn(rgn, rgn, part, 2); // RGN_OR
            Native.DeleteObject(part);
        }
        Native.SetWindowRgn(hwnd, rgn, true); // el sistema se queda con la región
    }

    void InitComposition()
    {
        if (_dqController == null && Windows.System.DispatcherQueue.GetForCurrentThread() == null)
        {
            var o = new Native.DispatcherQueueOptions { dwSize = Marshal.SizeOf<Native.DispatcherQueueOptions>(), threadType = 2, apartmentType = 2 };
            Marshal.ThrowExceptionForHR(Native.CreateDispatcherQueueController(o, out nint ctl));
            _dqController = ctl; // se mantiene viva mientras dure el proceso
        }
        if (_backdrop == "host") Native.SetAccent(_hComp, 5, 0); // ACCENT_ENABLE_HOSTBACKDROP
        _comp = new WUC.Compositor();
        nint unk = ((IWinRTObject)_comp).NativeObject.ThisPtr;
        nint t = Native.CreateDesktopWindowTarget(unk, _hComp, topmost: Environment.GetEnvironmentVariable("PROBE_COMP_TOPMOST") == "1");
        _target = Windows.UI.Composition.Desktop.DesktopWindowTarget.FromAbi(t);
        var root = _comp.CreateContainerVisual();
        _target.Root = root;
        var rects = new[] { Geo.Left, Geo.Center(_centerW), Geo.Right };
        for (int i = 0; i < 3; i++)
        {
            var cv = _comp.CreateContainerVisual();
            cv.Offset = new Vector3(rects[i].X, Geo.Margin, 0);
            cv.Size = new Vector2(rects[i].Width, Geo.H);
            var blur = _comp.CreateSpriteVisual();
            blur.RelativeSizeAdjustment = Vector2.One;
            blur.Brush = _backdrop switch { "host" or "hostna" => _comp.CreateHostBackdropBrush(), "mica" => _comp.TryCreateBlurredWallpaperBackdropBrush(), _ => _comp.CreateColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0)) };
            var tint = _comp.CreateSpriteVisual();
            tint.RelativeSizeAdjustment = Vector2.One;
            tint.Brush = _comp.CreateColorBrush(Windows.UI.Color.FromArgb(_backdrop switch { "host" or "hostna" => (byte)0x99, "mica" => (byte)0xB0, _ => Geo.Fill.A }, Geo.Fill.R, Geo.Fill.G, Geo.Fill.B));
            cv.Children.InsertAtTop(blur);
            cv.Children.InsertAtTop(tint);
            var g = _comp.CreateRoundedRectangleGeometry();
            g.CornerRadius = new Vector2(_radius, _radius);
            g.Size = cv.Size;
            var sizeExpr = _comp.CreateExpressionAnimation("cv.Size");
            sizeExpr.SetReferenceParameter("cv", cv);
            g.StartAnimation("Size", sizeExpr);
            cv.Clip = _comp.CreateGeometricClip(g);
            if (CompStroke)
            {
                // Contorno en composición con la misma geometría (el clip corta la mitad de afuera: queda 1 px adentro). 40 % para que se vea en la prueba.
                var sv = _comp.CreateShapeVisual();
                sv.RelativeSizeAdjustment = Vector2.One;
                var shape = _comp.CreateSpriteShape(g);
                shape.StrokeBrush = _comp.CreateColorBrush(Windows.UI.Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
                shape.StrokeThickness = 2;
                sv.Shapes.Add(shape);
                cv.Children.InsertAtTop(sv);
            }
            root.Children.InsertAtTop(cv);
            _cv[i] = cv; _geo[i] = g;
        }
    }

    public void Show()
    {
        if (_split) { _back.Show(); _win.Owner = _back; } // la dueña siempre queda debajo de la ventana con dueño
        _win.Show();
    }

    public void SetRadius(int r)
    {
        _radius = r;
        foreach (var b in _isl) b.CornerRadius = new CornerRadius(r);
        if (_composition) foreach (var g in _geo) g.CornerRadius = new Vector2(r, r);
        if (_h != 0) UpdateRegion(_centerW);
    }

    static readonly bool CompStroke = Environment.GetEnvironmentVariable("PROBE_COMP_STROKE") == "1";
    public void SetStroke(bool on) { foreach (var b in _isl) b.BorderThickness = new Thickness(on && !(_composition && CompStroke) ? 1 : 0); }

    public void AnimateCenter(double from, double to)
    {
        _centerW = to;
        var a = Geo.Center(from); var b = Geo.Center(to);
        if (to > from) UpdateRegion(to);
        else
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            t.Tick += (_, _) => { t.Stop(); UpdateRegion(to); };
            t.Start();
        }
        var wAnim = new DoubleAnimation(from, to, Content.Dur) { EasingFunction = Content.Ease };
        var xAnim = new DoubleAnimation(a.X, b.X, Content.Dur) { EasingFunction = Content.Ease };
        _isl[1].BeginAnimation(FrameworkElement.WidthProperty, wAnim);
        _isl[1].BeginAnimation(Canvas.LeftProperty, xAnim);
        if (_composition && Environment.GetEnvironmentVariable("PROBE_COMP_FOLLOW") == "1")
        {
            // Variante: la composición sigue a WPF cuadro a cuadro (mismo reloj que el contorno y el contenido).
            var sw = System.Diagnostics.Stopwatch.StartNew();
            EventHandler tick = null;
            tick = (_, _) =>
            {
                _cv[1].Offset = new Vector3((float)Canvas.GetLeft(_isl[1]), Geo.Margin, 0);
                _cv[1].Size = new Vector2((float)_isl[1].Width, Geo.H);
                if (sw.ElapsedMilliseconds > 200) CompositionTarget.Rendering -= tick;
            };
            CompositionTarget.Rendering += tick;
        }
        else if (_composition)
        {
            var ease = _comp.CreateCubicBezierEasingFunction(new Vector2(0.33f, 1f), new Vector2(0.68f, 1f)); // ease-out cúbica
            var size = _comp.CreateVector2KeyFrameAnimation();
            size.InsertKeyFrame(0f, new Vector2(a.Width, Geo.H));
            size.InsertKeyFrame(1f, new Vector2(b.Width, Geo.H), ease);
            size.Duration = TimeSpan.FromMilliseconds(150);
            var off = _comp.CreateVector3KeyFrameAnimation();
            off.InsertKeyFrame(0f, new Vector3(a.X, Geo.Margin, 0));
            off.InsertKeyFrame(1f, new Vector3(b.X, Geo.Margin, 0), ease);
            off.Duration = TimeSpan.FromMilliseconds(150);
            _cv[1].StartAnimation("Size", size);
            _cv[1].StartAnimation("Offset", off);
        }
    }

    public void Close() { _target?.Dispose(); _comp?.Dispose(); _win.Close(); _back?.Close(); }
}

/// <summary>(b) una ventana no layered por isla con backdrop de DWM; forma por (b1) DWMWA_WINDOW_CORNER_PREFERENCE o (b2) SetWindowRgn.</summary>
internal sealed class IslandWindowsSurface : IBarSurface
{
    readonly bool _region;
    readonly string _backdrop;
    readonly Window[] _w = new Window[3];
    readonly Border[] _fill = new Border[3];
    readonly nint[] _h = new nint[3];
    int _radius = 12;
    double _animFrom, _animTo; long _animStart; bool _animating;

    public string Name { get; }
    public nint[] Hwnds => _h;

    public IslandWindowsSurface(string name, bool region, string backdrop)
    {
        Name = name; _region = region; _backdrop = backdrop;
        var rects = new[] { Geo.Left, Geo.Center(Geo.CenterSmall), Geo.Right };
        var labels = new[] { "Izquierda", "Centro", "Derecha" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var w = Content.NewWindow(false, rects[i]);
            _fill[i] = new Border
            {
                Background = backdrop == "solid" ? new SolidColorBrush(Geo.Fill) : Brushes.Transparent,
                BorderBrush = new SolidColorBrush(Geo.Stroke), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(EffectiveRadius()), Child = Content.Make(labels[i]),
            };
            w.Content = _fill[i];
            w.SourceInitialized += (_, _) =>
            {
                nint h = _h[idx] = new WindowInteropHelper(w).Handle;
                Content.MakeGlass(h);
                Native.SetDwmInt(h, 20, 1); // DWMWA_USE_IMMERSIVE_DARK_MODE
                switch (backdrop)
                {
                    case "sys": Native.SetDwmInt(h, 38, 3); break;   // DWMSBT_TRANSIENTWINDOW (acrílico)
                    case "mica": Native.SetDwmInt(h, 38, 2); break;  // DWMSBT_MAINWINDOW
                    case "accent": Native.SetAccent(h, 4, 0x99241E1C); break; // ACCENT_ENABLE_ACRYLICBLURBEHIND, tinte ABGR
                    case "blur": Native.SetAccent(h, 3, 0x99241E1C); break;   // ACCENT_ENABLE_BLURBEHIND
                }
                ApplyShape(idx, rects[idx].Width);
                if (Environment.GetEnvironmentVariable("PROBE_FORCEACTIVE") == "1")
                {
                    // Truco: DefWindowProc(WM_NCACTIVATE, TRUE) siempre, para que DWM pinte el backdrop "activo".
                    HwndSource.FromHwnd(h).AddHook((nint hw, int msg, nint wp, nint lp, ref bool handled) =>
                    {
                        if (msg == 0x86) { handled = true; return Native.DefWindowProcW(hw, 0x86, 1, lp); }
                        return 0;
                    });
                    Native.SendMessageW(h, 0x86, 1, 0);
                }
            };
            _w[i] = w;
        }
    }

    int EffectiveRadius() => _region ? _radius : (_radius <= 4 ? 4 : 8);

    void ApplyShape(int i, int width)
    {
        nint h = _h[i];
        if (h == 0) return;
        if (_region)
        {
            Native.SetDwmInt(h, 33, 1); // DONOTROUND
            int d = 2 * _radius;
            Native.SetWindowRgn(h, Native.CreateRoundRectRgn(0, 0, width + 1, Geo.H + 1, d, d), true);
        }
        else Native.SetDwmInt(h, 33, _radius <= 4 ? 3 : 2); // ROUNDSMALL (4 px) / ROUND (8 px)
    }

    public void Show() { foreach (var w in _w) w.Show(); }

    public void SetRadius(int r)
    {
        _radius = r;
        for (int i = 0; i < 3; i++)
        {
            _fill[i].CornerRadius = new CornerRadius(EffectiveRadius());
            ApplyShape(i, (int)_w[i].ActualWidth);
        }
    }

    public void SetStroke(bool on) { foreach (var b in _fill) b.BorderThickness = new Thickness(on ? 1 : 0); }

    // Sin animación de WPF posible: se mueve la ventana cuadro a cuadro.
    public void AnimateCenter(double from, double to)
    {
        _animFrom = from; _animTo = to; _animStart = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!_animating) { _animating = true; CompositionTarget.Rendering += Tick; }
    }

    void Tick(object s, EventArgs e)
    {
        double t = Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(_animStart).TotalMilliseconds / 150.0);
        double k = 1 - Math.Pow(1 - t, 3);
        double w = _animFrom + (_animTo - _animFrom) * k;
        var r = Geo.Center(w);
        Native.SetWindowPos(_h[1], 0, r.X, r.Y, r.Width, r.Height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        if (_region) ApplyShape(1, r.Width);
        if (t >= 1) { _animating = false; CompositionTarget.Rendering -= Tick; }
    }

    public void Close() { foreach (var w in _w) w.Close(); }
}
