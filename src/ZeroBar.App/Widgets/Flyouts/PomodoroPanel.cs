using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del Pomodoro (T15d2): fila de 32 px con el nombre de la fase (SemiBold 14) y "Sesión 2 de 4" en gris a la derecha; el tiempo grande
/// centrado (40 px SemiBold, cifras tabulares); el avance de la fase con <see cref="MeterBar"/>; y los botones: el principal (Iniciar / Pausar /
/// Reanudar), Reiniciar (oculto con la fase intacta) y Saltar. Espacio o Enter = botón principal. Solo escucha al servicio mientras está abierto
/// y se repinta con cada cambio (cada segundo si corre).
/// </summary>
internal sealed class PomodoroPanel : FlyoutContent
{
    private readonly PomodoroService _pomodoro;
    private readonly TextBlock _phase = Cells.Label("", 14), _session = Cells.Label("", 12), _time = Cells.Label("", 40, TextAlignment.Center);
    private readonly MeterBar _meter = new();
    private Border? _primary, _reset;
    private bool _subscribed;

    public PomodoroPanel(PomodoroService pomodoro) => _pomodoro = pomodoro;

    public override UIElement Build(FlyoutHost host)
    {
        var root = new StackPanel();

        _phase.FontWeight = FontWeights.SemiBold;
        _session.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _session.HorizontalAlignment = HorizontalAlignment.Right;
        var header = new Grid { Height = 32 };
        header.Children.Add(_phase);
        header.Children.Add(_session);
        root.Children.Add(header);

        _time.FontWeight = FontWeights.SemiBold;
        _time.HorizontalAlignment = HorizontalAlignment.Stretch;
        _time.Margin = new Thickness(0, 8, 0, 8);
        Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
        root.Children.Add(_time);

        root.Children.Add(_meter);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        _primary = FlyoutHost.CreateTextButton(PomodoroText.StartLabel(PomodoroRun.Idle, L.Current), _pomodoro.TogglePrimary, primary: true);
        _reset = FlyoutHost.CreateTextButton(L.T("Reiniciar", "Reset"), _pomodoro.Reset);
        _reset.Margin = new Thickness(8, 0, 0, 0);
        Border skip = FlyoutHost.CreateTextButton(L.T("Saltar", "Skip"), _pomodoro.Skip);
        skip.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(_primary);
        buttons.Children.Add(_reset);
        buttons.Children.Add(skip);
        root.Children.Add(buttons);

        Paint(_pomodoro.State);
        return root;
    }

    /// <summary>Sombra de legibilidad: todo menos la barra de avance de la fase (se mueve cada segundo corriendo).</summary>
    public override IEnumerable<UIElement> ShadowTargets(UIElement built) =>
        ((Panel)built).Children.Cast<UIElement>().Where(child => !ReferenceEquals(child, _meter));

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _pomodoro.Changed += Paint;
        }
        Paint(_pomodoro.State);
    }

    public override void OnClosed()
    {
        if (!_subscribed) return;
        _subscribed = false;
        _pomodoro.Changed -= Paint;
    }

    public override bool OnKeyDown(Key key)
    {
        if (key is not (Key.Space or Key.Enter)) return false;
        _pomodoro.TogglePrimary();
        return true;
    }

    private void Paint(PomodoroState state)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Lang lang = L.Current;
        _phase.Text = PomodoroText.PhaseName(state.Phase, lang);
        _session.Text = PomodoroText.SessionLabel(state.Session, state.Durations.SessionsBeforeLong, lang);
        _time.Text = PomodoroText.Clock(state.Remaining(now));
        _meter.Set(state.Progress(now), critical: false);
        if (_primary?.Child is TextBlock label) label.Text = PomodoroText.StartLabel(state.Run, lang);
        if (_reset is not null) _reset.Visibility = state.IsAtFullLength ? Visibility.Collapsed : Visibility.Visible;
    }
}
