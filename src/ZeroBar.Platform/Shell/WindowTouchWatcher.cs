using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Auto-ocultar <c>WhenTouched</c> (PLAN §Decisiones T5c): avisa si alguna ventana de nivel superior "toca" la zona de la barra
/// (<see cref="AutoHidePolicy.Touches"/>). Sin timers ni polling: hooks <c>SetWinEventHook</c> fuera de contexto y acotados a
/// <list type="bullet">
/// <item>foreground, fin de mover/redimensionar y minimizar/restaurar (eventos del sistema, poco frecuentes);</item>
/// <item>show/hide y cloak/uncloak de objetos (se filtra a ventanas de nivel superior antes de hacer nada);</item>
/// <item><c>EVENT_OBJECT_LOCATIONCHANGE</c> solo del proceso de la ventana en primer plano (se re-engancha al cambiar de foreground):
/// así maximizar, Aero Snap o arrastrar cerca de la barra se ven en vivo sin un hook global de ubicación.</item>
/// </list>
/// Todos con <c>WINEVENT_SKIPOWNPROCESS</c>. Cada evento relevante pide un escaneo (<c>EnumWindows</c>), a lo sumo uno por tanda: el
/// llamador da <c>post</c> para correrlo después en el hilo de UI. Hilo de UI (los callbacks llegan por su bucle de mensajes). Una sola
/// instancia enganchada a la vez (<see cref="s_current"/>, como <see cref="TaskbarShowWatcher"/>).
/// </summary>
public sealed unsafe class WindowTouchWatcher : IDisposable
{
    private static WindowTouchWatcher? s_current;
    private static List<HWND>? s_enumBuffer;

    private readonly Action<Action> _post;
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly List<HWINEVENTHOOK> _hooks = [];
    private HashSet<nint> _touching = [];
    private HWINEVENTHOOK _locationHook;
    private uint _locationPid;
    private PixelRect _zone;
    private bool _attached, _queued;

    /// <param name="post">Corre la acción más tarde en el hilo de UI (p. ej. <c>Dispatcher.BeginInvoke</c> con prioridad Background).</param>
    public WindowTouchWatcher(Action<Action> post) => _post = post;

    /// <summary>Hay al menos una ventana tocando la zona (según el último escaneo).</summary>
    public bool Touched => _touching.Count > 0;

    /// <summary>Cambió <see cref="Touched"/>.</summary>
    public event Action<bool>? Changed;

    /// <summary>Engancha los hooks (si no lo estaban) con la zona <paramref name="zone"/> (pantalla, px físicos) y pide un escaneo.</summary>
    public void Attach(PixelRect zone)
    {
        _zone = zone;
        if (!_attached)
        {
            _attached = true;
            s_current?.Detach();
            s_current = this;
            Hook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND);
            Hook(PInvoke.EVENT_SYSTEM_MOVESIZEEND, PInvoke.EVENT_SYSTEM_MOVESIZEEND);
            Hook(PInvoke.EVENT_SYSTEM_MINIMIZESTART, PInvoke.EVENT_SYSTEM_MINIMIZEEND);
            Hook(PInvoke.EVENT_OBJECT_SHOW, PInvoke.EVENT_OBJECT_HIDE);
            Hook(PInvoke.EVENT_OBJECT_CLOAKED, PInvoke.EVENT_OBJECT_UNCLOAKED);
            FollowForeground(PInvoke.GetForegroundWindow());
            Log.Info($"auto-ocultar: vigilando ventanas que tocan {zone.X},{zone.Y} {zone.Width}x{zone.Height} ({_hooks.Count} hooks + ubicación del foreground)");
        }
        RequestScan();
    }

    /// <summary>Cambió la zona de la barra (otro modo, alto, borde o ancho de las islas): vuelve a escanear.</summary>
    public void SetZone(PixelRect zone)
    {
        if (!_attached || zone == _zone) return;
        _zone = zone;
        RequestScan();
    }

    /// <summary>Suelta todos los hooks. <see cref="Touched"/> pasa a false sin avisar.</summary>
    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        foreach (var hook in _hooks) PInvoke.UnhookWinEvent(hook);
        _hooks.Clear();
        UnhookLocation();
        _touching = [];
        if (ReferenceEquals(s_current, this)) s_current = null;
    }

    public void Dispose() => Detach();

    private void Hook(uint min, uint max)
    {
        HWINEVENTHOOK hook = PInvoke.SetWinEventHook(min, max, HMODULE.Null, &Callback, 0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        if (hook.IsNull) Log.Warn($"auto-ocultar: SetWinEventHook(0x{min:X}-0x{max:X}) falló");
        else _hooks.Add(hook);
    }

    // EVENT_OBJECT_LOCATIONCHANGE solo del proceso en primer plano.
    private void FollowForeground(HWND foreground)
    {
        uint pid = 0;
        if (!foreground.IsNull) PInvoke.GetWindowThreadProcessId(foreground, &pid);
        if (pid == _locationPid && (!_locationHook.IsNull || pid == 0 || pid == _ownPid)) return;
        UnhookLocation();
        _locationPid = pid;
        if (pid == 0 || pid == _ownPid) return;
        _locationHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_LOCATIONCHANGE, PInvoke.EVENT_OBJECT_LOCATIONCHANGE, HMODULE.Null,
            &Callback, pid, 0, PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        if (_locationHook.IsNull) Log.Warn($"auto-ocultar: no se pudo vigilar la ubicación de las ventanas del proceso {pid}");
    }

    private void UnhookLocation()
    {
        if (!_locationHook.IsNull) PInvoke.UnhookWinEvent(_locationHook);
        _locationHook = default;
        _locationPid = 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void Callback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try { s_current?.OnEvent(evt, hwnd, idObject, idChild); }
        catch (Exception ex) { Log.Error("auto-ocultar: error en el callback de eventos", ex); }
    }

    private void OnEvent(uint evt, HWND hwnd, int idObject, int idChild)
    {
        if (!_attached) return;
        if (evt == PInvoke.EVENT_SYSTEM_FOREGROUND)
        {
            FollowForeground(hwnd);
            RequestScan();
            return;
        }
        if (idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || idChild != (int)PInvoke.CHILDID_SELF || hwnd.IsNull) return;

        bool relevant = evt switch
        {
            // Una ventana que se va solo importa si estaba tocando (puede estar ya destruida: no se le pregunta nada).
            PInvoke.EVENT_OBJECT_HIDE or PInvoke.EVENT_OBJECT_CLOAKED or PInvoke.EVENT_SYSTEM_MINIMIZESTART => _touching.Contains(hwnd),
            // Una que aparece, se mueve o se restaura importa si es de nivel superior.
            _ => _touching.Contains(hwnd) || IsTopLevel(hwnd),
        };
        if (relevant) RequestScan();
    }

    private static bool IsTopLevel(HWND hwnd) => PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOT) == hwnd;

    private void RequestScan()
    {
        if (_queued || !_attached) return;
        _queued = true;
        _post(() =>
        {
            _queued = false;
            if (!_attached) return;
            try { Scan(); }
            catch (Exception ex) { Log.Error("auto-ocultar: no se pudieron revisar las ventanas", ex); }
        });
    }

    private void Scan()
    {
        var buffer = s_enumBuffer ??= new List<HWND>(256);
        buffer.Clear();
        PInvoke.EnumWindows(&EnumCallback, default);

        var touching = new HashSet<nint>();
        foreach (HWND hwnd in buffer)
        {
            if (!PInvoke.IsWindowVisible(hwnd)) continue; // la mayoría: corta antes de preguntar nada más
            if (AutoHidePolicy.Touches(Facts(hwnd), _zone)) touching.Add(hwnd);
        }
        buffer.Clear();

        bool before = Touched;
        _touching = touching;
        if (Touched != before) Changed?.Invoke(Touched);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL EnumCallback(HWND hwnd, LPARAM param)
    {
        s_enumBuffer?.Add(hwnd);
        return true;
    }

    private WindowFacts Facts(HWND hwnd)
    {
        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        var style = (WINDOW_STYLE)(uint)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        var ex = (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);

        int cloaked = 0;
        bool isCloaked = PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(int)).Succeeded && cloaked != 0;

        return new WindowFacts(
            Bounds: VisibleBounds(hwnd),
            Visible: true,
            Minimized: PInvoke.IsIconic(hwnd),
            Cloaked: isCloaked,
            OwnProcess: pid == _ownPid,
            Child: (style & WINDOW_STYLE.WS_CHILD) != 0,
            ToolWindow: (ex & WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) != 0,
            NoActivate: (ex & WINDOW_EX_STYLE.WS_EX_NOACTIVATE) != 0,
            ClickThrough: (ex & WINDOW_EX_STYLE.WS_EX_TRANSPARENT) != 0,
            Topmost: (ex & WINDOW_EX_STYLE.WS_EX_TOPMOST) != 0,
            ClassName: ClassName(hwnd));
    }

    // El rect visible (sin los bordes invisibles de redimensionar de Windows 10/11); si DWM no lo da, GetWindowRect.
    private static PixelRect VisibleBounds(HWND hwnd)
    {
        RECT r;
        if (PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)).Failed
            && !PInvoke.GetWindowRect(hwnd, out r)) return default;
        return new PixelRect(r.left, r.top, r.right - r.left, r.bottom - r.top);
    }

    private static string ClassName(HWND hwnd)
    {
        char* buffer = stackalloc char[64];
        int length = PInvoke.GetClassName(hwnd, buffer, 64);
        return length > 0 ? new string(buffer, 0, length) : "";
    }
}
