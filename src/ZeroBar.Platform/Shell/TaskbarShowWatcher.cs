using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Shell;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Re-oculta la barra nativa si alguien la vuelve a mostrar (el Explorador al iniciarse, RoundedTB, TranslucentTB...):
/// <c>SetWinEventHook(EVENT_OBJECT_SHOW)</c> filtrado al proceso del Explorador y al <c>Shell_TrayWnd</c> (sin polling). Nunca se
/// rinde: <see cref="RehideThrottle"/> da 5 s de gracia tras <see cref="Attach"/> y, si después la barra reaparece más de 10 veces
/// en 5 s, pausa (2, 5, 15 y 30 s según la insistencia) y al terminar la pausa vuelve a ocultarla una vez. La pausa termina con un
/// aviso de un solo disparo (<c>scheduleOnce</c>), no con un timer periódico. <see cref="Detach"/> cancela ese aviso y lo invalida,
/// así que nada vuelve a ocultar la barra después de restaurarla (puede llamarse desde cualquier hilo).
/// El hook y el aviso de fin de pausa corren en el hilo de UI (el callback llega por su bucle de mensajes). Solo puede haber una
/// instancia viva enganchada: CsWin32 sin marshaling pide un puntero a función, que no puede capturar estado, y usa <see cref="s_current"/>.
/// </summary>
public sealed unsafe class TaskbarShowWatcher : IDisposable
{
    private static TaskbarShowWatcher? s_current;

    private readonly Action<nint> _rehide;
    private readonly Func<TimeSpan, Action, IDisposable> _scheduleOnce;
    private readonly RehideThrottle _throttle = new();
    // Protege hook, tray, aviso pendiente y estado del throttle frente a Detach desde otro hilo (RestoreAll puede correr fuera de la UI):
    // ocultar y desenganchar no se solapan, así que nada oculta la barra después de que Detach volvió.
    private readonly object _gate = new();
    private HWINEVENTHOOK _hook;
    private nint _tray;
    private IDisposable? _pendingResume;
    private int _generation; // sube con cada Attach y Detach: un aviso de fin de pausa de otra generación no hace nada

    /// <param name="rehide">Oculta la barra nativa cuyo <c>Shell_TrayWnd</c> recibe.</param>
    /// <param name="scheduleOnce">Corre la acción una sola vez tras el plazo, en el hilo de UI; liberar lo devuelto la cancela (y tolera otro hilo).</param>
    public TaskbarShowWatcher(Action<nint> rehide, Func<TimeSpan, Action, IDisposable> scheduleOnce)
    {
        _rehide = rehide;
        _scheduleOnce = scheduleOnce;
    }

    /// <summary>Engancha el hook a la barra <paramref name="tray"/> del Explorador <paramref name="explorerPid"/> (reemplaza el anterior).</summary>
    public void Attach(nint tray, uint explorerPid)
    {
        Detach();
        lock (_gate)
        {
            Interlocked.Increment(ref _generation);
            _tray = tray;
            _throttle.Attached(Environment.TickCount64);
            s_current = this;
            _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_SHOW, PInvoke.EVENT_OBJECT_SHOW, HMODULE.Null, &Callback,
                explorerPid, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
            if (_hook.IsNull) Log.Warn("watcher: SetWinEventHook falló");
            else Log.Info($"watcher: enganchado al Explorador {explorerPid}");
        }
    }

    /// <summary>Suelta el hook, cancela el fin de pausa pendiente y lo invalida. Seguro desde cualquier hilo e idempotente.</summary>
    public void Detach()
    {
        IDisposable? pending;
        lock (_gate)
        {
            Interlocked.Increment(ref _generation);
            pending = _pendingResume;
            _pendingResume = null;
            if (!_hook.IsNull)
            {
                PInvoke.UnhookWinEvent(_hook);
                _hook = default;
            }
            if (ReferenceEquals(s_current, this)) s_current = null;
        }
        // Fuera del candado. Si el aviso ya salió o se libera desde otro hilo, no debe impedir el resto de la restauración.
        try { pending?.Dispose(); }
        catch (Exception ex) { Log.Error("watcher: no se pudo cancelar el fin de pausa", ex); }
    }

    public void Dispose() => Detach();

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static void Callback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try { s_current?.OnShow(hwnd, idObject); }
        catch (Exception ex) { Log.Error("watcher: error en el callback", ex); }
    }

    private void OnShow(HWND hwnd, int idObject)
    {
        if ((nint)hwnd.Value != _tray || idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW) return;
        lock (_gate)
        {
            if (_hook.IsNull) return; // ya desenganchado
            long now = Environment.TickCount64;
            RehideDecision decision = _throttle.OnShow(now);
            switch (decision.Kind)
            {
                case RehideKind.Ignore:
                    return;
                case RehideKind.Pause:
                    PauseFor(decision.PauseMs, now);
                    return;
                default:
                    RehideNow("la barra nativa reapareció; vuelta a ocultar");
                    return;
            }
        }
    }

    // Con el candado tomado. Un solo aviso de fin de pausa por pausa (durante ella los avisos del hook se ignoran).
    private void PauseFor(long pauseMs, long now)
    {
        Log.Warn($"watcher: la barra nativa reaparece sin parar; pausa de {pauseMs / 1000.0:0.#} s y se vuelve a ocultar");
        // Se oculta una vez al empezar: si fue una ráfaga del propio Explorador, la nativa no queda a la vista toda la pausa.
        RehideNow("inicio de la pausa; vuelta a ocultar");
        int generation = Volatile.Read(ref _generation);
        // Un aviso anterior que venció sin disparar todavía (la pausa la cerró OnShow) no debe cortar esta pausa antes de tiempo.
        try { _pendingResume?.Dispose(); }
        catch (Exception ex) { Log.Error("watcher: no se pudo cancelar el fin de pausa anterior", ex); }
        _pendingResume = null;
        try
        {
            _pendingResume = _scheduleOnce(TimeSpan.FromMilliseconds(pauseMs), () => OnResume(generation));
        }
        catch (Exception ex)
        {
            // Sin aviso no habría quien termine la pausa: se termina ya, para no dejar la nativa a la vista.
            Log.Error("watcher: no se pudo programar el fin de pausa", ex);
            _throttle.Resume(now);
            RehideNow("fin de pausa inmediato");
        }
    }

    private void OnResume(int generation)
    {
        try
        {
            lock (_gate)
            {
                if (generation != Volatile.Read(ref _generation) || _hook.IsNull) return; // Detach o un Attach nuevo se adelantó
                _pendingResume = null; // ya disparó
                _throttle.Resume(Environment.TickCount64);
                RehideNow("fin de la pausa; vuelta a ocultar");
            }
        }
        catch (Exception ex)
        {
            Log.Error("watcher: error al terminar la pausa", ex);
        }
    }

    // Con el candado tomado.
    private void RehideNow(string info)
    {
        try
        {
            _rehide(_tray);
            Log.Info($"watcher: {info}");
        }
        catch (Exception ex)
        {
            Log.Error("watcher: no se pudo re-ocultar", ex);
        }
    }
}
