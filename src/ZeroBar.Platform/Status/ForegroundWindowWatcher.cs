using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// La última ventana de aplicación que estuvo en primer plano (T15c), para los widgets de Título y Controles de ventana. Sin timers; mientras hay
/// un oyente de <see cref="StatusWatcher{T}.Changed"/> hay estos ganchos <c>SetWinEventHook</c> fuera de contexto, todos con
/// <c>WINEVENT_SKIPOWNPROCESS</c> (las ventanas de la propia barra y sus paneles nunca llegan):
/// <list type="bullet">
/// <item><c>EVENT_SYSTEM_FOREGROUND</c> (global): decide con <see cref="ForegroundRules.Decide"/> si la ventana pasa a ser la objetivo
/// (<c>Track</c>), se ignora y queda la anterior (<c>Keep</c>: herramientas, invisibles, ocultas, propias) o no hay ventana (<c>Clear</c>:
/// escritorio y barras de Windows);</item>
/// <item><c>EVENT_OBJECT_NAMECHANGE</c> y <c>EVENT_OBJECT_LOCATIONCHANGE</c> (título y maximizada) y <c>EVENT_OBJECT_DESTROY</c>, estos tres
/// solo del proceso de la ventana objetivo (se reinstalan al cambiarla) y filtrados por ella y por <c>OBJID_WINDOW</c> (los movimientos
/// del cursor y del cursor de texto no llegan al callback con trabajo). Destruida la objetivo → no hay ventana.</item>
/// </list>
/// Los callbacks corren en el hilo de UI (el que instaló los ganchos) y solo piden una relectura agrupada.
/// </summary>
public sealed unsafe class ForegroundWindowWatcher : StatusWatcher<ForegroundWindowSnapshot>
{
    private static ForegroundWindowWatcher? s_current;

    private HWINEVENTHOOK _foregroundHook, _changeHook, _destroyHook;
    private nint _target;
    private uint _targetPid;
    private bool _zoomed, _started;

    public ForegroundWindowWatcher(Action<Action> post) : base(post) { }

    protected override ForegroundWindowSnapshot Fallback => ForegroundWindowSnapshot.None;

    protected override void OnStart()
    {
        s_current = this;
        _started = true;
        _foregroundHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, HMODULE.Null, &ForegroundCallback, 0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        if (_foregroundHook.IsNull) Log.Warn("ventana activa: SetWinEventHook(foreground) falló; el cambio de ventana no se avisa");
        Consider(PInvoke.GetForegroundWindow());
    }

    protected override void OnStop()
    {
        _started = false;
        if (ReferenceEquals(s_current, this)) s_current = null;
        if (!_foregroundHook.IsNull) PInvoke.UnhookWinEvent(_foregroundHook);
        _foregroundHook = default;
        Unhook();
        _target = 0;
        _targetPid = 0;
    }

    protected override ForegroundWindowSnapshot Read()
    {
        nint target = _started ? _target : ResolveOnce();
        HWND hwnd = new(target);
        if (target == 0 || !PInvoke.IsWindow(hwnd)) return ForegroundWindowSnapshot.None;
        long style = StyleOf(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        return new ForegroundWindowSnapshot(target, TitleOf(hwnd), ForegroundRules.HasMinimizeBox(style), ForegroundRules.HasMaximizeBox(style), PInvoke.IsZoomed(hwnd));
    }

    // Lectura de una sola vez (sin ganchos): la ventana en primer plano si cuenta.
    private nint ResolveOnce()
    {
        HWND fg = PInvoke.GetForegroundWindow();
        return !fg.IsNull && Decide(fg) == ForegroundDecision.Track ? fg : 0;
    }

    // ---- Acciones sobre la ventana objetivo ----

    /// <summary>La ventana pasa a primer plano (restaurada si estaba minimizada). false si ya no existe.</summary>
    public bool Activate(long hwnd)
    {
        HWND window = new((nint)hwnd);
        if (hwnd == 0 || !PInvoke.IsWindow(window)) return false;
        if (PInvoke.IsIconic(window)) PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_RESTORE);
        PInvoke.SetForegroundWindow(window);
        return true;
    }

    /// <summary>Manda <c>WM_SYSCOMMAND</c> (<c>SC_MINIMIZE</c>, <c>SC_MAXIMIZE</c>, <c>SC_RESTORE</c>, <c>SC_CLOSE</c>) a la ventana. false si ya no existe.</summary>
    public bool PostSysCommand(long hwnd, int command)
    {
        HWND window = new((nint)hwnd);
        if (hwnd == 0 || !PInvoke.IsWindow(window)) return false;
        return PInvoke.PostMessage(window, PInvoke.WM_SYSCOMMAND, (WPARAM)(nuint)command, 0);
    }

    // ---- Decisión ----

    private ForegroundDecision Decide(HWND hwnd)
    {
        uint ownPid = (uint)Environment.ProcessId;
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        uint ownerPid = 0;
        HWND owner = PInvoke.GetWindow(hwnd, GET_WINDOW_CMD.GW_OWNER);
        if (!owner.IsNull) PInvoke.GetWindowThreadProcessId(owner, &ownerPid);
        int cloaked = 0;
        PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(int));
        var facts = new ForegroundWindowFacts(ClassOf(hwnd), StyleOf(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE), StyleOf(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE),
            cloaked != 0, pid == ownPid, ownerPid == ownPid);
        return ForegroundRules.Decide(facts);
    }

    /// <summary>Aplica la decisión sobre una ventana que pasó al primer plano (hilo de UI).</summary>
    private void Consider(HWND hwnd)
    {
        if (hwnd.IsNull) return;
        HWND root = PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOT); // el aviso puede venir de una ventana hija
        if (!root.IsNull) hwnd = root;
        switch (Decide(hwnd))
        {
            case ForegroundDecision.Clear:
                SetTarget(default);
                break;
            case ForegroundDecision.Track:
                SetTarget(hwnd);
                break;
        }
    }

    private void SetTarget(HWND hwnd)
    {
        uint pid = 0;
        if (!hwnd.IsNull) PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        bool samePid = pid == _targetPid && !_changeHook.IsNull;
        _target = hwnd;
        _zoomed = !hwnd.IsNull && PInvoke.IsZoomed(hwnd);
        if (hwnd.IsNull)
        {
            Unhook();
            _targetPid = 0;
        }
        else if (!samePid)
        {
            Unhook();
            _targetPid = pid;
            const uint flags = PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS;
            _changeHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_LOCATIONCHANGE, PInvoke.EVENT_OBJECT_NAMECHANGE, HMODULE.Null, &ChangeCallback, pid, 0, flags);
            _destroyHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_DESTROY, PInvoke.EVENT_OBJECT_DESTROY, HMODULE.Null, &DestroyCallback, pid, 0, flags);
            if (_changeHook.IsNull || _destroyHook.IsNull) Log.Warn("ventana activa: SetWinEventHook(título/destruir) falló; el título no se actualiza solo");
        }
        RequestRefresh();
    }

    private void Unhook()
    {
        if (!_changeHook.IsNull) PInvoke.UnhookWinEvent(_changeHook);
        if (!_destroyHook.IsNull) PInvoke.UnhookWinEvent(_destroyHook);
        _changeHook = default;
        _destroyHook = default;
    }

    // ---- Avisos ----

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void ForegroundCallback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try { s_current?.Consider(hwnd); }
        catch (Exception ex) { Log.Error("ventana activa: error en el callback de primer plano", ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void ChangeCallback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            ForegroundWindowWatcher? self = s_current;
            if (self is null || idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || (nint)hwnd != self._target) return;
            if (evt == PInvoke.EVENT_OBJECT_LOCATIONCHANGE)
            {
                // Mover o cambiar el tamaño no cambia nada que se muestre; solo maximizar/restaurar.
                bool zoomed = PInvoke.IsZoomed(hwnd);
                if (zoomed == self._zoomed) return;
                self._zoomed = zoomed;
            }
            self.RequestRefresh();
        }
        catch (Exception ex) { Log.Error("ventana activa: error en el callback de cambios", ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void DestroyCallback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            ForegroundWindowWatcher? self = s_current;
            if (self is null || idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || (nint)hwnd != self._target) return;
            self._target = 0; // los ganchos del proceso se sueltan en el próximo cambio de ventana
            self.RequestRefresh();
        }
        catch (Exception ex) { Log.Error("ventana activa: error en el callback de destrucción", ex); }
    }

    // ---- Lecturas ----

    private static long StyleOf(HWND hwnd, WINDOW_LONG_PTR_INDEX index) => (uint)PInvoke.GetWindowLongPtr(hwnd, index);

    private static string ClassOf(HWND hwnd)
    {
        char* buffer = stackalloc char[256];
        int n = PInvoke.GetClassName(hwnd, new PWSTR(buffer), 256);
        return n > 0 ? new string(buffer, 0, n) : "";
    }

    private static string TitleOf(HWND hwnd)
    {
        int length = PInvoke.GetWindowTextLength(hwnd);
        if (length <= 0) return "";
        var buffer = new char[length + 1];
        fixed (char* p = buffer)
        {
            int n = PInvoke.GetWindowText(hwnd, new PWSTR(p), buffer.Length);
            return n > 0 ? new string(p, 0, n) : "";
        }
    }
}
