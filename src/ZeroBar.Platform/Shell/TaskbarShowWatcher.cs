using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Shell;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Re-oculta la barra nativa si alguien la vuelve a mostrar (RoundedTB, TranslucentTB...): <c>SetWinEventHook(EVENT_OBJECT_SHOW)</c>
/// filtrado al proceso del Explorador y al <c>Shell_TrayWnd</c> (sin timers). Si hay más de 10 re-ocultados en 5 s deja de
/// pelear y lo loguea, para no entrar en un ping-pong con otra herramienta (hasta el próximo <see cref="Attach"/>).
/// Hay que usarlo desde el hilo de UI (el callback llega por su bucle de mensajes). Solo puede haber una instancia viva
/// enganchada: CsWin32 sin marshaling pide un puntero a función, que no puede capturar estado, y usa <see cref="s_current"/>.
/// </summary>
public sealed unsafe class TaskbarShowWatcher : IDisposable
{
    private const int MaxRehides = 10;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

    private static TaskbarShowWatcher? s_current;

    private readonly Action<nint> _rehide;
    private readonly RateLimiter _limiter = new(MaxRehides, Window);
    private HWINEVENTHOOK _hook;
    private nint _tray;
    private bool _gaveUp;

    /// <param name="rehide">Oculta la barra nativa cuyo <c>Shell_TrayWnd</c> recibe.</param>
    public TaskbarShowWatcher(Action<nint> rehide) => _rehide = rehide;

    /// <summary>Engancha el hook a la barra <paramref name="tray"/> del Explorador <paramref name="explorerPid"/> (reemplaza el anterior).</summary>
    public void Attach(nint tray, uint explorerPid)
    {
        Detach();
        _tray = tray;
        _gaveUp = false;
        _limiter.Reset();
        s_current = this;
        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_SHOW, PInvoke.EVENT_OBJECT_SHOW, HMODULE.Null, &Callback,
            explorerPid, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
        if (_hook.IsNull) Log.Warn("watcher: SetWinEventHook falló");
        else Log.Info($"watcher: enganchado al Explorador {explorerPid}");
    }

    public void Detach()
    {
        if (_hook.IsNull) return;
        PInvoke.UnhookWinEvent(_hook);
        _hook = default;
        if (ReferenceEquals(s_current, this)) s_current = null;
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
        if ((nint)hwnd.Value != _tray || idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || _gaveUp) return;
        if (!_limiter.TryAcquire(Environment.TickCount64))
        {
            _gaveUp = true;
            Log.Warn("watcher: la barra nativa reaparece sin parar (otra herramienta la muestra); se deja de re-ocultar");
            return;
        }
        try
        {
            _rehide(_tray);
            Log.Info("watcher: la barra nativa reapareció; vuelta a ocultar");
        }
        catch (Exception ex)
        {
            Log.Error("watcher: no se pudo re-ocultar", ex);
        }
    }
}
