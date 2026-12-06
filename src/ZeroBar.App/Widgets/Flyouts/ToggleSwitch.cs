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
/// </summary>
internal sealed class ToggleSwitch : Grid
{
    private const double SwitchWidth = 40, SwitchHeight = 20, KnobSize = 12, KnobInset = 4;

    private readonly Border _fill, _outline;
    private readonly Ellipse _knob;
    private bool _on, _pressed;

    public ToggleSwitch()
    {
        Width = SwitchWidth;
        Height = SwitchHeight;
        Background = Brushes.Transparent; // no nulo: así recibe el mouse en toda su área
        Focusable = false;
        UseLayoutRounding = true;

        _fill = new Border { CornerRadius = new CornerRadius(SwitchHeight / 2) };
        _fill.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
        _outline = new Border { CornerRadius = new CornerRadius(SwitchHeight / 2), BorderThickness = new Thickness(1), Opacity = 0.6 };
        _outline.SetResourceReference(Border.BorderBrushProperty, BarResources.Text);
        _knob = new Ellipse { Width = KnobSize, Height = KnobSize, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };

        Children.Add(_fill);
        Children.Add(_outline);
        Children.Add(_knob);
        MouseLeftButtonDown += (_, e) => { _pressed = true; e.Handled = true; };
        MouseLeave += (_, _) => _pressed = false;
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_pressed) return;
            _pressed = false;
            e.Handled = true;
            Clicked?.Invoke();
        };
        IsEnabledChanged += (_, _) => Apply();
        Apply();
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
            Apply();
        }
    }

    /// <summary>Vuelve a pintar con el acento actual (cambia con el tema).</summary>
    public void Refresh() => Apply();

    private void Apply()
    {
        _fill.Visibility = _on ? Visibility.Visible : Visibility.Hidden;
        _outline.Visibility = _on ? Visibility.Hidden : Visibility.Visible;
        if (_on) _knob.Fill = FlyoutHost.AccentContrastBrush();
        else _knob.SetResourceReference(Shape.FillProperty, BarResources.Text);
        _knob.HorizontalAlignment = _on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _knob.Margin = _on ? new Thickness(0, 0, KnobInset, 0) : new Thickness(KnobInset, 0, 0, 0);
        Opacity = IsEnabled ? 1 : 0.4;
        Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow;
    }
}
