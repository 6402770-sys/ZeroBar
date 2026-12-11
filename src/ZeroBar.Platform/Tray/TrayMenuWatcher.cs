using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Tray;

/// <summary>
/// Vigila, solo mientras el desplegable de la bandeja está en "modo menú" (la app dueña de un ícono muestra su menú contextual), tres cosas
/// del resto del sistema: el cambio de primer plano y el inicio y fin de los menús emergentes (<c>EVENT_SYSTEM_MENUPOPUPSTART/END</c>; un
/// submenú también los genera). Un solo hook global fuera de contexto con <c>EVENT_SYSTEM_FOREGROUND</c> .. <c>EVENT_SYSTEM_MENUPOPUPEND</c>
/// (0x3 a 0x7; MENUSTART/MENUEND, que caen en el medio, se descartan) y <c>WINEVENT_SKIPOWNPROCESS</c>: los eventos de ZeroBar no llegan.
/// Los menús no se filtran por <c>idObject</c> (solo por el id del evento): cada evento trae el proceso de la ventana. Sin timers ni polling:
/// los callbacks llegan por el bucle de mensajes del hilo de UI, donde se creó el hook. Se engancha en <see cref="Start"/> y se suelta en
/// <see cref="Stop"/>; se identifica la instancia por el handle del hook, así que pueden convivir varias (una por widget de bandeja).
/// </summary>
public sealed unsafe class TrayMenuWatcher : IDisposable
{
    private static readonly Dictionary<nint, TrayMenuWatcher> s_hooks = [];

    private HWINEVENTHOOK _hook;

    // Proceso de cada ventana de menú vista al abrirse: el fin llega fuera de contexto y para entonces la ventana del menú puede estar
    // destruida (GetWindowThreadProcessId daría 0 y la profundidad nunca volvería a 0).
    private readonly Dictionary<nint, uint> _menuPids = [];

    /// <summary>El primer plano pasó a una ventana del proceso dado (0 si no hay ventana o no se pudo resolver).</summary>
    public event Action<uint>? Foreground;

    /// <summary>Un proceso mostró un menú emergente (o un submenú).</summary>
    public event Action<uint>? MenuPopupStart;

    /// <summary>Un proceso cerró un menú emergente (o un submenú).</summary>
    public event Action<uint>? MenuPopupEnd;

    /// <summary>Está enganchado.</summary>
    public bool IsRunning => !_hook.IsNull;

    /// <summary>Engancha el hook (si no lo estaba). false si Windows lo rechazó.</summary>
    public bool Start()
    {
        if (IsRunning) return true;
        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_MENUPOPUPEND, HMODULE.Null, &Callback, 0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        if (_hook.IsNull)
        {
            Log.Warn("bandeja: SetWinEventHook del modo menú falló");
            return false;
        }
        s_hooks[(nint)_hook.Value] = this;
        return true;
    }

    /// <summary>Suelta el hook. Lo que ya estaba en cola se descarta.</summary>
    public void Stop()
    {
        if (!IsRunning) return;
        s_hooks.Remove((nint)_hook.Value);
        PInvoke.UnhookWinEvent(_hook);
        _hook = default;
        _menuPids.Clear();
    }

    public void Dispose() => Stop();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void Callback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            if (!s_hooks.TryGetValue((nint)hook.Value, out TrayMenuWatcher? self)) return;
            uint pid = 0;
            if (!hwnd.IsNull) PInvoke.GetWindowThreadProcessId(hwnd, &pid);
            if (evt == PInvoke.EVENT_SYSTEM_FOREGROUND) self.Foreground?.Invoke(pid);
            else if (evt == PInvoke.EVENT_SYSTEM_MENUPOPUPSTART)
            {
                if (pid != 0 && !hwnd.IsNull) self._menuPids[(nint)hwnd.Value] = pid;
                self.MenuPopupStart?.Invoke(pid);
            }
            else if (evt == PInvoke.EVENT_SYSTEM_MENUPOPUPEND)
            {
                if (self._menuPids.Remove((nint)hwnd.Value, out uint seen) && pid == 0) pid = seen;
                self.MenuPopupEnd?.Invoke(pid);
            }
        }
        catch (Exception ex) { Log.Error("bandeja: error en el callback del modo menú", ex); }
    }
}
