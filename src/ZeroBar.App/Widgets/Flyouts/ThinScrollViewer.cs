using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Lista con desplazamiento y barra fina propia (la de Windows se ve pesada en un panel): un <see cref="ScrollViewer"/> sin barras y,
/// encima, un pulgar de 4 px (radio 2, <see cref="BarResources.Gray"/>) pegado al borde derecho que solo existe si el contenido es más
/// alto que <see cref="MaxHeight"/>. Va superpuesto: no le quita ancho al contenido. Opacidad 0.5 en reposo y 1 con el mouse sobre la
/// lista; al pasar por el pulgar pasa a 6 px de ancho; se arrastra. La rueda mueve 3 filas (<c>lineHeight</c>) por muesca, animado
/// 150 ms ease-out (instantáneo si <see cref="Motion.Enabled"/> es false).
/// </summary>
internal sealed class ThinScrollViewer : Grid
{
    private const double ThumbWidth = 4, HitWidth = 8, HoverScale = 1.5, MinThumbHeight = 20, RowsPerNotch = 3;
    private const double RestOpacity = 0.5;
    private const int WheelMs = 150, FadeMs = 120;

    // El desplazamiento animado: quien lo anima es Motion.Animate (necesita una propiedad de dependencia).
    private static readonly DependencyProperty OffsetProperty = DependencyProperty.Register(
        "Offset", typeof(double), typeof(ThinScrollViewer),
        new PropertyMetadata(0.0, (d, e) => ((ThinScrollViewer)d).OnOffsetChanged((double)e.NewValue)));

    private readonly ScrollViewer _viewer;
    private readonly Border _thumb, _bar;
    private readonly ScaleTransform _barScale = new(1, 1);
    private readonly double _lineHeight;
    private bool _animating;
    private double _target, _dragStartY, _dragStartOffset;

    public ThinScrollViewer(double lineHeight, double maxHeight)
    {
        _lineHeight = lineHeight;
        MaxHeight = maxHeight;
        Background = Brushes.Transparent; // así MouseEnter vale también en los huecos
        _viewer = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };

        _bar = new Border
        {
            Width = ThumbWidth,
            CornerRadius = new CornerRadius(ThumbWidth / 2),
            HorizontalAlignment = HorizontalAlignment.Right,
            RenderTransformOrigin = new Point(1, 0.5), // crece hacia la izquierda: sigue pegado al borde
            RenderTransform = _barScale,
            UseLayoutRounding = true,
        };
        _bar.SetResourceReference(Border.BackgroundProperty, BarResources.Gray);
        _thumb = new Border
        {
            Width = HitWidth,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Background = Brushes.Transparent, // área de agarre más ancha que la barra visible
            Child = _bar,
            Opacity = RestOpacity,
            Visibility = Visibility.Collapsed,
            Cursor = Cursors.Arrow,
        };
        Children.Add(_viewer);
        Children.Add(_thumb);

        _viewer.ScrollChanged += (_, _) => UpdateThumb();
        PreviewMouseWheel += OnWheel;
        MouseEnter += (_, _) => FadeThumb(1);
        MouseLeave += (_, _) =>
        {
            if (!_thumb.IsMouseCaptured) FadeThumb(RestOpacity);
        };
        _thumb.MouseEnter += (_, _) => ScaleBar(HoverScale);
        _thumb.MouseLeave += (_, _) =>
        {
            if (!_thumb.IsMouseCaptured) ScaleBar(1);
        };
        _thumb.MouseLeftButtonDown += OnThumbDown;
        _thumb.MouseMove += OnThumbMove;
        _thumb.MouseLeftButtonUp += OnThumbUp;
        _thumb.LostMouseCapture += (_, _) =>
        {
            if (!_thumb.IsMouseOver) ScaleBar(1);
            if (!IsMouseOver) FadeThumb(RestOpacity);
        };
    }

    public UIElement? Content
    {
        get => _viewer.Content as UIElement;
        set => _viewer.Content = value;
    }

    // ---- Desplazamiento ----

    private void OnOffsetChanged(double value)
    {
        if (Math.Abs(_viewer.VerticalOffset - value) > 0.01) _viewer.ScrollToVerticalOffset(value);
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        double max = _viewer.ScrollableHeight;
        if (max <= 0.5 || e.Delta == 0) return; // nada que desplazar: la rueda no es de esta lista
        e.Handled = true;
        double from = _viewer.VerticalOffset;
        double start = _animating ? _target : from;
        _target = Math.Clamp(start - e.Delta / 120.0 * RowsPerNotch * _lineHeight, 0, max);
        _animating = true;
        Motion.Animate(this, OffsetProperty, _target, WheelMs, Motion.EaseOut, from: from, done: () => _animating = false);
    }

    private void StopAnimation()
    {
        _animating = false;
        Motion.Set(this, OffsetProperty, _viewer.VerticalOffset);
    }

    // ---- Pulgar ----

    private void UpdateThumb()
    {
        double view = _viewer.ViewportHeight, extent = _viewer.ExtentHeight;
        bool scrollable = view > 0 && extent > view + 0.5;
        _thumb.Visibility = scrollable ? Visibility.Visible : Visibility.Collapsed;
        if (!scrollable) return;
        double height = Math.Min(view, Math.Max(MinThumbHeight, view * view / extent));
        double max = extent - view;
        double y = _viewer.VerticalOffset / max * (view - height);
        _thumb.Height = height;
        _thumb.Margin = new Thickness(0, y, 0, 0);
    }

    private void FadeThumb(double opacity) => Motion.Animate(_thumb, OpacityProperty, opacity, FadeMs, Motion.EaseOut);

    private void ScaleBar(double scale) => Motion.Animate(_barScale, ScaleTransform.ScaleXProperty, scale, FadeMs, Motion.EaseOut);

    private void OnThumbDown(object sender, MouseButtonEventArgs e)
    {
        StopAnimation();
        _dragStartY = e.GetPosition(this).Y;
        _dragStartOffset = _viewer.VerticalOffset;
        _thumb.CaptureMouse();
        e.Handled = true;
    }

    private void OnThumbMove(object sender, MouseEventArgs e)
    {
        if (!_thumb.IsMouseCaptured) return;
        double track = _viewer.ViewportHeight - _thumb.ActualHeight;
        if (track <= 0) return;
        double dy = e.GetPosition(this).Y - _dragStartY;
        double offset = _dragStartOffset + dy * _viewer.ScrollableHeight / track;
        _viewer.ScrollToVerticalOffset(Math.Clamp(offset, 0, _viewer.ScrollableHeight));
    }

    private void OnThumbUp(object sender, MouseButtonEventArgs e)
    {
        if (!_thumb.IsMouseCaptured) return;
        _thumb.ReleaseMouseCapture();
        e.Handled = true;
    }
}
