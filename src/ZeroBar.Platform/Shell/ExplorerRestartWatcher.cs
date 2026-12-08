using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Detecta la barra nativa nueva apenas aparece cuando el Explorador se reinicia, sin esperar a <c>TaskbarCreated</c> (que llega 6 a
/// 11 s después y deja la nativa visible entre medio). Dos piezas, ninguna sondea:
/// <list type="bullet">
/// <item><see cref="Watch"/>: espera, sin hilo propio ni timer, a que muera el proceso del Explorador vigilado
/// (<c>OpenProcess(SYNCHRONIZE)</c> + <c>ThreadPool.RegisterWaitForSingleObject</c>).</item>
/// <item><see cref="StartTrayHook"/>: un <c>SetWinEventHook(EVENT_OBJECT_SHOW)</c> global, temporal: solo existe desde que muere el
/// Explorador hasta que se muestra un <c>Shell_TrayWnd</c> ajeno o vence un tope de <see cref="TrayHookCap"/> (un timer de un disparo).
/// Se desengancha solo al primer acierto.</item>
/// </list>
/// Todos los avisos (<c>onExit</c>, <c>onTrayShown</c>, <c>onTimeout</c>) llegan por el hilo de UI: el hook es fuera de contexto
/// (su callback llega por el bucle de mensajes del hilo que lo instaló) y lo demás se reenvía con el <c>post</c> del constructor.
/// Hay que crearlo y usarlo desde el hilo de UI. Solo puede haber una instancia con el hook activo: CsWin32 sin marshaling pide un
/// puntero a función, que no puede capturar estado, y usa <see cref="s_current"/> (igual que <see cref="TaskbarShowWatcher"/>).
/// </summary>
public sealed unsafe class ExplorerRestartWatcher : IDisposable
{
    /// <summary>Tras este tiempo sin barra nueva el hook se suelta; queda el camino normal de <c>TaskbarCreated</c>.</summary>
    public static readonly TimeSpan TrayHookCap = TimeSpan.FromSeconds(30);

    private const string TrayClass = "Shell_TrayWnd";

    private static ExplorerRestartWatcher? s_current;

    private readonly Action<Action> _post;

    // Espera del proceso. _watchGeneration invalida los avisos de una espera ya reemplazada o cancelada (el callback del pool puede
    // correr a la vez que Watch/Dispose); solo el hilo de UI lo incrementa.
    private RegisteredWaitHandle? _registered;
    private WaitHandle? _processHandle;
    private int _watchGeneration;

    // Hook temporal. Se usa solo desde el hilo de UI.
    private HWINEVENTHOOK _hook;
    private Timer? _capTimer;
    private Action<nint>? _onTrayShown;
    private Action? _onTimeout;
    private int _hookGeneration;

    private bool _disposed;

    /// <param name="post">Encola una acción en el hilo de UI (p. ej. <c>a =&gt; dispatcher.BeginInvoke(a)</c>); se llama desde el pool.</param>
    public ExplorerRestartWatcher(Action<Action> post) => _post = post;

    /// <summary>¿El hook temporal está enganchado ahora mismo?</summary>
    public bool IsHooking => !_hook.IsNull;

    /// <summary>
    /// Vigila el proceso <paramref name="explorerPid"/> (reemplaza la espera anterior). Cuando termina, llama a
    /// <paramref name="onExit"/> en el hilo de UI. Si no se puede abrir el proceso solo se loguea: queda <c>TaskbarCreated</c>.
    /// </summary>
    public void Watch(uint explorerPid, Action onExit)
    {
        StopWatch();
        if (_disposed || explorerPid == 0) return;

        HANDLE process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, explorerPid);
        if (process.IsNull)
        {
            Log.Warn($"reinicio del Explorador: no se pudo abrir el proceso {explorerPid} para vigilarlo; se espera TaskbarCreated");
            return;
        }

        int generation = Interlocked.Increment(ref _watchGeneration);
        // El SafeWaitHandle es dueño del handle del proceso: RegisteredWaitHandle le toma una referencia mientras dure el registro,
        // así que cerrar el WaitHandle justo después de Unregister no invalida el handle bajo el hilo de espera.
        var wait = new ProcessWaitHandle((nint)process.Value);
        _processHandle = wait;
        _registered = ThreadPool.RegisterWaitForSingleObject(wait, (_, _) =>
        {
            if (Volatile.Read(ref _watchGeneration) != generation) return;
            _post(() =>
            {
                if (_disposed || Volatile.Read(ref _watchGeneration) != generation) return;
                onExit();
            });
        }, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>Deja de vigilar el proceso actual (idempotente).</summary>
    public void StopWatch()
    {
        Interlocked.Increment(ref _watchGeneration);
        RegisteredWaitHandle? registered = _registered;
        WaitHandle? handle = _processHandle;
        _registered = null;
        _processHandle = null;
        try { registered?.Unregister(null); }
        catch (Exception ex) { Log.Warn("reinicio del Explorador: no se pudo cancelar la espera", ex); }
        handle?.Dispose();
    }

    /// <summary>
    /// Engancha el hook global de <c>EVENT_OBJECT_SHOW</c> (reemplaza uno anterior). Al primer <c>Shell_TrayWnd</c> ajeno que se
    /// muestre se desengancha y llama a <paramref name="onTrayShown"/> con su hwnd; si pasan <see cref="TrayHookCap"/> sin que
    /// aparezca, se desengancha y llama a <paramref name="onTimeout"/>. Ambos en el hilo de UI.
    /// </summary>
    public void StartTrayHook(Action<nint> onTrayShown, Action onTimeout)
    {
        StopTrayHook();
        if (_disposed) return;

        _onTrayShown = onTrayShown;
        _onTimeout = onTimeout;
        s_current = this;
        // idProcess = 0: todos los procesos (la barra nueva es de un Explorador que todavía no existe). SKIPOWNPROCESS descarta
        // además el Shell_TrayWnd falso que ManagedShell crea en nuestro proceso.
        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_SHOW, PInvoke.EVENT_OBJECT_SHOW, HMODULE.Null, &Callback, 0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        if (_hook.IsNull)
        {
            Log.Warn("reinicio del Explorador: SetWinEventHook global falló; se espera TaskbarCreated");
            ClearHookState();
            return;
        }

        int generation = Interlocked.Increment(ref _hookGeneration);
        _capTimer = new Timer(_ => _post(() => OnCap(generation)), null, TrayHookCap, Timeout.InfiniteTimeSpan);
        Log.Info($"reinicio del Explorador: hook global de EVENT_OBJECT_SHOW enganchado (tope {TrayHookCap.TotalSeconds:0} s)");
    }

    /// <summary>Suelta el hook temporal y su timer de tope (idempotente).</summary>
    public void StopTrayHook()
    {
        Interlocked.Increment(ref _hookGeneration);
        _capTimer?.Dispose();
        _capTimer = null;
        if (!_hook.IsNull)
        {
            PInvoke.UnhookWinEvent(_hook);
            _hook = default;
            Log.Info("reinicio del Explorador: hook global de EVENT_OBJECT_SHOW soltado");
        }
        ClearHookState();
    }

    public void Dispose()
    {
        _disposed = true;
        StopWatch();
        StopTrayHook();
    }

    private void ClearHookState()
    {
        _onTrayShown = null;
        _onTimeout = null;
        if (ReferenceEquals(s_current, this)) s_current = null;
    }

    private void OnCap(int generation)
    {
        if (_disposed || generation != _hookGeneration || _hook.IsNull) return;
        Action? onTimeout = _onTimeout;
        StopTrayHook();
        onTimeout?.Invoke();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static void Callback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try { s_current?.OnShow(hwnd, idObject, idChild); }
        catch (Exception ex) { Log.Error("reinicio del Explorador: error en el callback del hook", ex); }
    }

    // Barato: este hook ve cada ventana que se muestra en el sistema, así que lo más frecuente se descarta sin llamar a nada.
    private void OnShow(HWND hwnd, int idObject, int idChild)
    {
        if (_hook.IsNull || _disposed) return;
        if (idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || idChild != (int)PInvoke.CHILDID_SELF || hwnd.IsNull) return;
        if (!IsTrayClass(hwnd)) return;

        Action<nint>? onTrayShown = _onTrayShown;
        StopTrayHook(); // un solo aviso: el hook ya cumplió
        onTrayShown?.Invoke((nint)hwnd.Value);
    }

    private static bool IsTrayClass(HWND hwnd)
    {
        char* buffer = stackalloc char[32];
        int length = PInvoke.GetClassName(hwnd, buffer, 32);
        return length == TrayClass.Length && new ReadOnlySpan<char>(buffer, length).SequenceEqual(TrayClass);
    }

    /// <summary>Un <see cref="WaitHandle"/> sobre un handle de proceso (señalado cuando el proceso termina).</summary>
    private sealed class ProcessWaitHandle : WaitHandle
    {
        public ProcessWaitHandle(nint processHandle) => SafeWaitHandle = new SafeWaitHandle(processHandle, ownsHandle: true);
    }
}
