using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ZeroBar.App.Theming;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Slider plano 0-100 del panel de volumen (sin plantilla del Slider de WPF): pista de 4 px (gris al 50 %), parte llena en el acento y
/// pulgar de 18 px (fondo y borde del panel) con un punto de acento de 10 px (12 con el mouse encima, 8 apretado o arrastrando; es una escala
/// animada de 100 ms sobre el punto, no un cambio de ancho). Clic en la pista
/// salta ahí; arrastre con captura del mouse; rueda ±<see cref="VolumeText.WheelStep"/> por muesca; teclado con flechas, RePág/AvPág,
/// Inicio y Fin. <see cref="ValueChanged"/> solo salta por acción del usuario; asignar <see cref="Value"/> no lo dispara. Sin habilitar
/// se ve al 40 % y no responde. El cálculo valor↔posición es <see cref="SliderMath"/>.
/// </summary>
internal sealed class FlatSlider : Grid
{
    private const double TrackHeight = 4, ThumbSize = 18, DotSize = 10, DotHoverSize = 12, DotPressedSize = 8, HitHeight = 28;
    private const int DotMs = 100;

    private readonly Border _fill;
    private readonly Ellipse _dot;
    private readonly ScaleTransform _dotScale = new(1, 1);
    private readonly Canvas _canvas = new();
    private readonly Grid _thumb;
    private int _value, _wheel;
    private double _dotTarget = 1;
    private bool _dragging;

    public FlatSlider()
    {
        Height = HitHeight;
        Background = Brushes.Transparent; // no nulo: así recibe el mouse en toda su área
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        UseLayoutRounding = true;

        Border track = Cells.Bar(double.NaN, TrackHeight, TrackHeight / 2, BarResources.Gray);
        track.Opacity = 0.5;
        track.VerticalAlignment = VerticalAlignment.Center;
        _fill = Cells.Bar(0, TrackHeight, TrackHeight / 2, BarResources.Accent);
        _fill.HorizontalAlignment = HorizontalAlignment.Left;
        _fill.VerticalAlignment = VerticalAlignment.Center;

        var disc = new Ellipse { Width = ThumbSize, Height = ThumbSize, StrokeThickness = 1 };
        disc.SetResourceReference(Shape.FillProperty, BarResources.Flyout);
        disc.SetResourceReference(Shape.StrokeProperty, BarResources.FlyoutBorder);
        _dot = Cells.Dot(DotSize, BarResources.Accent);
        _dot.HorizontalAlignment = HorizontalAlignment.Center;
        _dot.VerticalAlignment = VerticalAlignment.Center;
        _dot.RenderTransformOrigin = new Point(0.5, 0.5);
        _dot.RenderTransform = _dotScale;
        _thumb = new Grid { Width = ThumbSize, Height = ThumbSize, IsHitTestVisible = false };
        _thumb.Children.Add(disc);
        _thumb.Children.Add(_dot);

        Children.Add(track);
        Children.Add(_fill);
        _canvas.IsHitTestVisible = false;
        _canvas.Children.Add(_thumb);
        Children.Add(_canvas);

        SizeChanged += (_, _) => Place();
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.4;
        MouseEnter += (_, _) => UpdateDot();
        MouseLeave += (_, _) => UpdateDot();
        Place();
    }

    /// <summary>El usuario movió el valor (clic, arrastre, rueda o teclado); ya acotado a 0-100 y solo si cambió.</summary>
    public event Action<int>? ValueChanged;

    /// <summary>Valor actual (0-100). Asignarlo refleja un cambio externo y no dispara <see cref="ValueChanged"/>.</summary>
    public int Value
    {
        get => _value;
        set
        {
            int next = SliderMath.Clamp(value);
            if (next == _value) return;
            _value = next;
            Place();
        }
    }

    /// <summary>Hay un arrastre en curso (con el mouse capturado): los cambios externos se ignoran hasta que termine.</summary>
    public bool IsDragging => _dragging;

    // ---- Dibujo ----

    private void Place()
    {
        double width = ActualWidth;
        double center = SliderMath.PositionFromValue(_value, width, ThumbSize / 2);
        _fill.Width = Math.Max(0, center);
        Canvas.SetLeft(_thumb, center - ThumbSize / 2);
        Canvas.SetTop(_thumb, (HitHeight - ThumbSize) / 2);
    }

    private void UpdateDot()
    {
        double size = _dragging ? DotPressedSize : IsMouseOver ? DotHoverSize : DotSize;
        double scale = size / DotSize;
        if (scale == _dotTarget) return;
        _dotTarget = scale;
        Motion.Animate(_dotScale, ScaleTransform.ScaleXProperty, scale, DotMs, Motion.EaseOut);
        Motion.Animate(_dotScale, ScaleTransform.ScaleYProperty, scale, DotMs, Motion.EaseOut);
    }

    // ---- Cambio por el usuario ----

    private void SetFromUser(int value)
    {
        int next = SliderMath.Clamp(value);
        if (next == _value) return;
        _value = next;
        Place();
        ValueChanged?.Invoke(next);
    }

    private void SetFromPoint(MouseEventArgs e) =>
        SetFromUser(SliderMath.ValueFromPosition(e.GetPosition(this).X, ActualWidth, ThumbSize / 2));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true;
        Focus();
        _dragging = true;
        CaptureMouse();
        UpdateDot();
        SetFromPoint(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetFromPoint(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        e.Handled = true;
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragging = false;
        UpdateDot();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        e.Handled = true;
        // Los touchpads mandan deltas parciales: se acumulan hasta completar una muesca (120).
        _wheel += e.Delta;
        int notches = _wheel / 120;
        if (notches == 0) return;
        _wheel -= notches * 120;
        SetFromUser(SliderMath.Step(_value, notches * VolumeText.WheelStep));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int? next = e.Key switch
        {
            Key.Left or Key.Down => SliderMath.Step(_value, -1),
            Key.Right or Key.Up => SliderMath.Step(_value, 1),
            Key.PageDown => SliderMath.Step(_value, -10),
            Key.PageUp => SliderMath.Step(_value, 10),
            Key.Home => SliderMath.Min,
            Key.End => SliderMath.Max,
            _ => null,
        };
        if (next is not { } value) return;
        e.Handled = true;
        SetFromUser(value);
    }
}
