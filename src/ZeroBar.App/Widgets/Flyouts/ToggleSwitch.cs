using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Interruptor plano del panel de Wi-Fi: píldora de 40×20 (radio 10). Encendido = relleno del acento y círculo de 12 px con el color de
/// contraste del acento a la derecha; apagado = borde de 1 px del color del texto (opacidad 0.6), sin relleno, y círculo del color del
/// texto a la izquierda. Deshabilitado se ve al 40 % y no responde. <see cref="Clicked"/> salta al soltar el mouse sobre él (no cambia
/// <see cref="IsOn"/>: el dueño decide, porque encender el radio puede fallar).
/// <para>
/// Movimiento (solo si el interruptor se ve y las animaciones están activas): al cambiar <see cref="IsOn"/> el círculo se desliza de
/// un lado al otro y el relleno (una capa de acento sobre la del borde) aparece o se va con un fundido de opacidad, 150 ms ease-out;
/// mientras se aprieta el círculo se estira a 16×12 (escala horizontal desde su centro, como en Windows 11).
/// </para>
/// </summary>
internal sealed class ToggleSwitch : Grid
{
    private const double SwitchWidth = 40, SwitchHeight = 20, KnobSize = 12, KnobInset = 4, KnobPressedWidth = 16;
    private const double Travel = SwitchWidth - 2 * KnobInset - KnobSize; // de la izquierda a la derecha
    private const int SlideMs = 150;

    private readonly Border _fill, _outline;
    private readonly Ellipse _knob;
    private readonly ScaleTransform _stretch = new(1, 1);
    private readonly TranslateTransform _slide = new();
    private bool _on, _pressed;

    public ToggleSwitch()
    {
        Width = SwitchWidth;
        Height = SwitchHeight;
        Background = Brushes.Transparent; // no nulo: así recibe el mouse en toda su área
        Focusable = false;
        UseLayoutRounding = true;

        _outline = new Border { CornerRadius = new CornerRadius(SwitchHeight / 2), BorderThickness = new Thickness(1), Opacity = 0.6 };
        _outline.SetResourceReference(Border.BorderBrushProperty, BarResources.Text);
        _fill = new Border { CornerRadius = new CornerRadius(SwitchHeight / 2), Opacity = 0 };
        _fill.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
        _knob = new Ellipse
        {
            Width = KnobSize,
            Height = KnobSize,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(KnobInset, 0, 0, 0),
            IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { _stretch, _slide } },
        };

        // El relleno va encima del borde: encender es subirle la opacidad, apagar es bajársela.
        Children.Add(_outline);
        Children.Add(_fill);
        Children.Add(_knob);
        MouseLeftButtonDown += (_, e) =>
        {
            _pressed = true;
            e.Handled = true;
            UpdateStretch();
        };
        MouseLeave += (_, _) =>
        {
            _pressed = false;
            UpdateStretch();
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_pressed) return;
            _pressed = false;
            e.Handled = true;
            UpdateStretch();
            Clicked?.Invoke();
        };
        IsEnabledChanged += (_, _) => Apply(animate: false);
        Apply(animate: false);
    }

    /// <summary>El usuario soltó el mouse sobre el interruptor (solo si está habilitado).</summary>
    public event Action? Clicked;

    public bool IsOn
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            Apply(animate: true);
        }
    }

    /// <summary>Vuelve a pintar con el acento actual (cambia con el tema).</summary>
    public void Refresh() => Apply(animate: false);

    private void Apply(bool animate)
    {
        // Animar algo que no se ve (el panel todavía cerrado) solo lo dejaría a medio camino al abrirse.
        animate &= IsVisible && Motion.Enabled;
        if (_on) _knob.Fill = FlyoutHost.AccentContrastBrush();
        else _knob.SetResourceReference(Shape.FillProperty, BarResources.Text);
        Opacity = IsEnabled ? 1 : 0.4;
        Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow;

        double fill = _on ? 1 : 0, x = _on ? Travel : 0;
        if (animate)
        {
            _outline.Visibility = Visibility.Visible; // se ve debajo mientras el relleno entra o sale
            Motion.Animate(_fill, OpacityProperty, fill, SlideMs, Motion.EaseOut, done: () =>
            {
                if (_on) _outline.Visibility = Visibility.Hidden; // el relleno ya lo tapa
            });
            Motion.Animate(_slide, TranslateTransform.XProperty, x, SlideMs, Motion.EaseOut);
            return;
        }
        Motion.Set(_fill, OpacityProperty, fill);
        Motion.Set(_slide, TranslateTransform.XProperty, x);
        _outline.Visibility = _on ? Visibility.Hidden : Visibility.Visible;
    }

    // Apretado: el círculo se estira a 16 de ancho (12 de alto); al soltar vuelve.
    private void UpdateStretch()
    {
        double scale = _pressed && IsEnabled ? KnobPressedWidth / KnobSize : 1;
        int ms = scale > 1 ? Motion.PressMs : Motion.ReleaseMs;
        Motion.Animate(_stretch, ScaleTransform.ScaleXProperty, scale, ms, Motion.EaseOut);
    }
}
