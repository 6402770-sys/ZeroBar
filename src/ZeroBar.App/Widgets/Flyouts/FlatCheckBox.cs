using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Casilla plana del panel de Wi-Fi: caja de 18×18 (radio 4) y texto de 13 a su derecha. Desmarcada = borde de 1 px del color del texto
/// (opacidad 0.6) y sin relleno; marcada = relleno del acento y el glifo de check (12 px) en el color de contraste del acento. Marcar
/// anima el relleno (fundido) y el glifo (<see cref="Motion.Pop"/>, 0.6 → 1, 150 ms); sin animaciones cambia al instante. Clic en la
/// caja o en el texto alterna; con foco, Espacio también. Caja y texto se atenúan juntos al apretar. <see cref="Toggled"/> salta solo
/// por acción del usuario (no al asignar <see cref="IsChecked"/>).
/// </summary>
internal sealed class FlatCheckBox : Border
{
    private const double BoxSize = 18;
    private const int FadeMs = 150;
    private const string CheckGlyph = "";

    private readonly Border _fill, _outline;
    private readonly TextBlock _check;
    private bool _checked, _pressed;

    public FlatCheckBox(string text)
    {
        Background = Brushes.Transparent; // no nulo: así recibe el mouse
        Cursor = Cursors.Hand;
        Focusable = true;
        FocusVisualStyle = null;
        UseLayoutRounding = true;

        _outline = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Opacity = 0.6 };
        _outline.SetResourceReference(Border.BorderBrushProperty, BarResources.Text);
        _fill = new Border { CornerRadius = new CornerRadius(4), Opacity = 0 };
        _fill.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
        _check = Cells.Glyph(CheckGlyph, 12);
        _check.Opacity = 0;
        _check.Foreground = FlyoutHost.AccentContrastBrush();
        _check.IsHitTestVisible = false;

        var box = new Grid { Width = BoxSize, Height = BoxSize, VerticalAlignment = VerticalAlignment.Center };
        box.Children.Add(_outline);
        box.Children.Add(_fill);
        box.Children.Add(_check);

        TextBlock label = Cells.Label(text, 13);
        label.Margin = new Thickness(8, 0, 0, 0);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 8, 4) };
        content.Children.Add(box);
        if (text.Length > 0) content.Children.Add(label); // sin texto: solo la caja (el dueño pone su propio texto, p. ej. de varias líneas)
        Child = content;

        Motion.AttachPress(this, PressStyle.Row, paintBackground: false);
        MouseLeftButtonDown += (_, e) =>
        {
            _pressed = true;
            e.Handled = true;
        };
        MouseLeave += (_, _) => _pressed = false;
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_pressed) return;
            _pressed = false;
            e.Handled = true;
            Toggle();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Space) return;
            e.Handled = true;
            Toggle();
        };
    }

    /// <summary>El usuario cambió la casilla (con el valor nuevo).</summary>
    public event Action<bool>? Toggled;

    public bool IsChecked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Apply(animate: true);
        }
    }

    private void Toggle()
    {
        IsChecked = !_checked;
        Toggled?.Invoke(_checked);
    }

    private void Apply(bool animate)
    {
        // Animar algo que no se ve (la fila todavía plegada) solo lo dejaría a medio camino al mostrarse.
        animate &= IsVisible && Motion.Enabled;
        _check.Foreground = FlyoutHost.AccentContrastBrush();
        if (!animate)
        {
            Motion.Set(_fill, OpacityProperty, _checked ? 1 : 0);
            Motion.Set(_check, OpacityProperty, _checked ? 1 : 0);
            _outline.Visibility = _checked ? Visibility.Hidden : Visibility.Visible;
            return;
        }
        _outline.Visibility = Visibility.Visible; // se ve debajo mientras el relleno entra o sale
        if (_checked)
        {
            Motion.Animate(_fill, OpacityProperty, 1, FadeMs, Motion.EaseOut, done: () =>
            {
                if (_checked) _outline.Visibility = Visibility.Hidden;
            });
            Motion.Pop(_check, 0.6, FadeMs);
        }
        else
        {
            Motion.Animate(_fill, OpacityProperty, 0, FadeMs, Motion.EaseOut);
            Motion.Animate(_check, OpacityProperty, 0, FadeMs, Motion.EaseOut);
        }
    }
}
