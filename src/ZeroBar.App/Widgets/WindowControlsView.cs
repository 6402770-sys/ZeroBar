using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Controles de ventana (T15c): minimizar, maximizar/restaurar y cerrar la ventana activa (<see cref="ForegroundWindowWatcher"/>), tres botones de glifo de
/// 28 px de ancho, cada uno con su propio hover (<see cref="PressVisual"/>). Cerrar se pinta rojo crítico (#C42B1C) con el glifo blanco al pasar el mouse,
/// como Windows. Cada botón manda <c>WM_SYSCOMMAND</c> con <c>PostMessage</c> (<see cref="WindowControlsText.Command"/>). Sin ventana, o sin
/// <c>WS_MINIMIZEBOX</c>/<c>WS_MAXIMIZEBOX</c> en el estilo, el botón queda atenuado y sin hover ni clic. El ancho es fijo (84).
/// </summary>
internal sealed class WindowControlsView : WidgetView
{
    private const double ButtonWidth = 28, GlyphSize = 10;

    private static readonly Brush CloseHover = Freeze(new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)));

    private readonly ForegroundWindowWatcher _foreground;
    private readonly Dictionary<WindowControl, ControlButton> _buttons = [];
    private ForegroundWindowSnapshot _snapshot = ForegroundWindowSnapshot.None;
    private ForegroundWindowSnapshot? _shown;

    public WindowControlsView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        _foreground = context.Services.Foreground;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (WindowControl control in new[] { WindowControl.Minimize, WindowControl.Maximize, WindowControl.Close })
        {
            var button = new ControlButton(this, control, context.CellHeight);
            _buttons[control] = button;
            row.Children.Add(button.Cell);
        }
        Child = row;
        Apply(_foreground.Current);
        Loaded += (_, _) =>
        {
            _foreground.Changed -= Apply;
            _foreground.Changed += Apply;
            Apply(_foreground.Current);
        };
        Unloaded += (_, _) => _foreground.Changed -= Apply;
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private void Apply(ForegroundWindowSnapshot snapshot)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        _snapshot = snapshot;
        foreach (ControlButton button in _buttons.Values) button.Update(snapshot);
    }

    private void Run(WindowControl control)
    {
        if (!WindowControlsText.IsEnabled(control, _snapshot)) return;
        _foreground.PostSysCommand(_snapshot.Hwnd, WindowControlsText.Command(control, _snapshot.IsMaximized));
    }

    private sealed class ControlButton
    {
        private readonly WindowControl _control;
        private readonly TextBlock _glyph;
        private readonly PressVisual _press;
        private bool _enabled;

        public ControlButton(WindowControlsView owner, WindowControl control, double height)
        {
            _control = control;
            _glyph = Cells.Glyph(WindowControlsText.Glyph(control, false), GlyphSize);
            Cell = Cells.Cell(ButtonWidth, height, _glyph, control == WindowControl.Close ? PressStyle.Row : PressStyle.Icon);
            // Cerrar no usa el hover del tema: lo pinta él mismo en rojo (el PressVisual deja el fondo en paz).
            if (control == WindowControl.Close)
            {
                _press = Motion.AttachPress(Cell, PressStyle.Row, paintBackground: false);
                _press.Changed += PaintClose;
            }
            else
            {
                _press = Motion.AttachPress(Cell, PressStyle.Icon);
            }
            Cells.OnClick(Cell, () => owner.Run(control));
            Update(ForegroundWindowSnapshot.None);
        }

        public Border Cell { get; }

        public void Update(ForegroundWindowSnapshot snapshot)
        {
            _enabled = WindowControlsText.IsEnabled(_control, snapshot);
            string glyph = WindowControlsText.Glyph(_control, snapshot.IsMaximized);
            if (_glyph.Text != glyph) _glyph.Text = glyph;
            string tip = WindowControlsText.Tooltip(_control, snapshot.IsMaximized, L.Current);
            if (Cell.ToolTip as string != tip) Cell.ToolTip = tip;
            // Sin ventana o sin esa capacidad: atenuado, sin hover ni clic. Va en la celda: el apretado anima el glifo.
            Cell.IsHitTestVisible = _enabled;
            if (!_enabled) _press.Reset();
            if (_control == WindowControl.Close) PaintClose();
            else Cell.Opacity = _enabled ? 1 : 0.4;
        }

        // Rojo con el mouse encima (y algo más oscuro apretado) y glifo blanco; en reposo, transparente y glifo del tema.
        private void PaintClose()
        {
            if (_control != WindowControl.Close) return;
            bool hot = _enabled && _press.IsOver;
            Cell.Background = hot ? CloseHover : Brushes.Transparent;
            Cell.Opacity = !_enabled ? 0.4 : hot && _press.IsPressed ? 0.8 : 1;
            if (hot) _glyph.Foreground = Brushes.White;
            else _glyph.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
        }
    }
}
