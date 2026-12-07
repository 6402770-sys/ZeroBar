using System.Media;
using System.Windows.Threading;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Pomodoro (T15d2): un servicio por proceso para la celda y su panel, así reconstruir las vistas o cambiar ajustes nunca reinicia un
/// temporizador en marcha. Solo hilo de UI, sin P/Invoke. Guarda el <see cref="PomodoroState"/> (transiciones puras de Core) y usa el reloj de
/// pared (<see cref="DateTimeOffset.UtcNow"/>). Un único <see cref="DispatcherTimer"/>, y solo corriendo: con alguna vista activa
/// (<see cref="SetActive"/>: cargada y barra no auto-ocultada) late alineado al próximo segundo del reloj; sin vistas activas es un solo
/// disparo al final de la fase, que termina a tiempo igual. Quieto o en pausa no hay timer. Al terminar una fase suena
/// <see cref="SystemSounds.Asterisk"/> (si el ajuste lo permite) y se avisa por <see cref="PhaseFinished"/>.
/// </summary>
public sealed class PomodoroService : IDisposable
{
    private readonly DispatcherTimer _timer = new();
    private readonly HashSet<object> _active = [];
    private PomodoroState _state = PomodoroState.Initial();
    private bool _sound = true, _disposed;

    public PomodoroService() => _timer.Tick += OnTimer;

    public PomodoroState State => _state;

    /// <summary>Cambió el estado (arranque, pausa, tick con un cambio visible, fin de fase, duraciones).</summary>
    public event Action<PomodoroState>? Changed;

    /// <summary>Terminó una fase (el estado ya es el de la siguiente, quieta).</summary>
    public event Action<PomodoroPhase>? PhaseFinished;

    /// <summary>Duraciones y sonido de los ajustes del widget. Quieto, las duraciones rigen ya; si no, desde la fase siguiente.</summary>
    public void Configure(PomodoroDurations durations, bool sound)
    {
        _sound = sound;
        PomodoroState next = _state.WithDurations(durations);
        if (ReferenceEquals(next, _state)) return;
        Set(next);
    }

    /// <summary>Una vista pasa a estar activa o inactiva (cargada y barra visible). Cambia el ritmo del timer, no el estado.</summary>
    public void SetActive(object owner, bool active)
    {
        if (_disposed) return;
        if (active ? _active.Add(owner) : _active.Remove(owner)) Schedule();
    }

    /// <summary>El botón principal: Iniciar (quieto), Pausar (corriendo) o Reanudar (en pausa).</summary>
    public void TogglePrimary()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Set(_state.Run switch
        {
            PomodoroRun.Running => _state.Pause(now),
            PomodoroRun.Paused => _state.Resume(now),
            _ => _state.Start(now),
        });
    }

    public void Reset() => Set(_state.Reset());

    public void Skip() => Set(_state.Skip());

    private void Set(PomodoroState state)
    {
        if (_disposed) return;
        _state = state;
        Schedule();
        Changed?.Invoke(_state);
    }

    private void Schedule()
    {
        _timer.Stop();
        if (_disposed || _state.Run != PomodoroRun.Running) return;
        _timer.Interval = _state.NextTickDelay(DateTimeOffset.UtcNow, aligned: _active.Count > 0);
        _timer.Start();
    }

    private void OnTimer(object? sender, EventArgs e)
    {
        _timer.Stop();
        PomodoroTickResult tick = _state.Tick(DateTimeOffset.UtcNow);
        _state = tick.State;
        Schedule();
        if (!tick.Finished)
        {
            if (_active.Count > 0) Changed?.Invoke(_state); // sin vistas activas el disparo único solo llega al final
            return;
        }
        if (_sound) SystemSounds.Asterisk.Play();
        Changed?.Invoke(_state);
        PhaseFinished?.Invoke(tick.FinishedPhase);
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _active.Clear();
    }
}
