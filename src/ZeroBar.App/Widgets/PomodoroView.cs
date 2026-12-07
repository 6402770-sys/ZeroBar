using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Pomodoro (T15d2): cronómetro (Segoe Fluent Icons E916, 16 px); quieto, solo el glifo; corriendo, glifo y "24:59" (12 px, cifras tabulares para
/// que el ancho no baile; gris en los descansos); en pausa, el texto atenuado a 0,6. Solo se pide redibujar la barra cuando el texto aparece
/// o desaparece, no cada segundo. El tooltip ("Pomodoro · Enfoque · quedan 24:59") se recalcula al pasar el mouse y con cada cambio. Al
/// terminar una fase la celda destella: tres pulsos del relleno de acento (35 % a transparente) en 1,5 s; con las animaciones apagadas queda
/// el relleno fijo 3 s. El clic abre <see cref="PomodoroPanel"/>. El estado vive en <see cref="PomodoroService"/> (uno por proceso): la vista
/// solo lo muestra, y le avisa si está activa (cargada y barra visible) para que el timer lata cada segundo.
/// </summary>
internal sealed class PomodoroView : ClickableCellView
{
    private const double FlashOpacity = 0.35;
    private const int PulseMs = 500, PulseCount = 3, StaticFlashMs = 3000;

    private readonly PomodoroService _pomodoro;
    private readonly FlyoutHost _flyout;
    private readonly TextBlock _time;
    private readonly Border _flash;
    private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(StaticFlashMs) };
    private int _flashId;
    private bool _loaded, _showsTime;
    private PomodoroPhase? _phaseShown;

    public PomodoroView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Label("", 12), NewFlash()) { }

    private PomodoroView(WidgetInstance instance, WidgetContext context, TextBlock time, Border flash)
        : base(instance, context, double.NaN, Content(time, flash))
    {
        _time = time;
        _flash = flash;
        _pomodoro = context.Services.Pomodoro;
        _pomodoro.Configure(WidgetOptions.PomodoroDurationsOf(instance), WidgetOptions.PomodoroSound(instance));
        _flyout = new FlyoutHost(context, Cell, new PomodoroPanel(_pomodoro));
        Apply(_pomodoro.State, notifyWidth: false);
        Cell.MouseEnter += (_, _) => RefreshTip(_pomodoro.State);
        _flashTimer.Tick += (_, _) => StopFlash();
        Loaded += (_, _) =>
        {
            _loaded = true;
            _pomodoro.Changed -= OnChanged;
            _pomodoro.Changed += OnChanged;
            _pomodoro.PhaseFinished -= OnPhaseFinished;
            _pomodoro.PhaseFinished += OnPhaseFinished;
            Context.Services.BarHiddenChanged -= UpdateActive;
            Context.Services.BarHiddenChanged += UpdateActive;
            Apply(_pomodoro.State, notifyWidth: true);
            UpdateActive();
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            _pomodoro.Changed -= OnChanged;
            _pomodoro.PhaseFinished -= OnPhaseFinished;
            Context.Services.BarHiddenChanged -= UpdateActive;
            _pomodoro.SetActive(this, false);
            StopFlash();
        };
    }

    private static Border NewFlash()
    {
        Border flash = Cells.Bar(double.NaN, double.NaN, 6, BarResources.Accent);
        flash.HorizontalAlignment = HorizontalAlignment.Stretch;
        flash.VerticalAlignment = VerticalAlignment.Stretch;
        flash.IsHitTestVisible = false;
        flash.Opacity = 0;
        return flash;
    }

    private static Grid Content(TextBlock time, Border flash)
    {
        TextBlock glyph = Cells.Glyph(PomodoroText.Glyph, 16);
        glyph.Margin = new Thickness(0, 0, 4, 0);
        time.Visibility = Visibility.Collapsed;
        Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        row.Children.Add(time);
        var grid = new Grid();
        grid.Children.Add(flash); // detrás del contenido
        grid.Children.Add(row);
        return grid;
    }

    private void UpdateActive() => _pomodoro.SetActive(this, _loaded && !Context.Services.IsBarHidden());

    private void OnChanged(PomodoroState state) => Apply(state, notifyWidth: true);

    private void Apply(PomodoroState state, bool notifyWidth)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        bool show = state.Run != PomodoroRun.Idle;
        if (show)
        {
            string text = PomodoroText.Clock(state.Remaining(now));
            if (_time.Text != text) _time.Text = text;
            double opacity = state.Run == PomodoroRun.Paused ? 0.6 : 1;
            if (_time.Opacity != opacity) _time.Opacity = opacity;
            if (_phaseShown != state.Phase)
            {
                _phaseShown = state.Phase;
                if (state.Phase == PomodoroPhase.Focus) _time.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
                else _time.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            }
        }
        bool changed = show != _showsTime;
        if (changed)
        {
            _showsTime = show;
            _time.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
        RefreshTip(state);
        if (changed && notifyWidth) Context.Services.RequestRender();
    }

    private void RefreshTip(PomodoroState state) => SetTip(PomodoroText.Tooltip(state, DateTimeOffset.UtcNow, L.Current));

    protected override void OnClick() => _flyout.Toggle();

    // ---- Destello al terminar una fase ----

    private void OnPhaseFinished(PomodoroPhase phase)
    {
        if (!_loaded) return;
        int id = ++_flashId;
        _flashTimer.Stop();
        if (!Context.Services.Animations())
        {
            Motion.Set(_flash, OpacityProperty, FlashOpacity);
            _flashTimer.Start();
            return;
        }
        Pulse(id, 1);
    }

    private void Pulse(int id, int n) =>
        Motion.Animate(_flash, OpacityProperty, 0, PulseMs, Motion.EaseOut, from: FlashOpacity, done: () =>
        {
            if (id == _flashId && n < PulseCount) Pulse(id, n + 1);
        });

    private void StopFlash()
    {
        _flashTimer.Stop();
        _flashId++;
        Motion.Set(_flash, OpacityProperty, 0);
    }
}
