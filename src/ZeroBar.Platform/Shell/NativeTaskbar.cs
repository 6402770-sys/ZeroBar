using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Shell;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// La barra de tareas del Explorador vista desde Win32 puro (sin ManagedShell): encontrarla, guardar su estado, ocultarla y
/// restaurarla. Es la pieza que comparten la salida limpia, los caminos de emergencia, el watchdog y <c>--restore-taskbar</c>
/// (SPEC §Invariante de seguridad, docs/SPIKE-managedshell.md §Receta de restauración). Todo es seguro desde otro proceso.
/// </summary>
public static class NativeTaskbar
{
    private const string TrayClass = "Shell_TrayWnd", SecondaryTrayClass = "Shell_SecondaryTrayWnd";

    /// <summary>Mensaje que el Explorador difunde al (re)crear su barra; las apps re-registran sus íconos de bandeja.</summary>
    public static readonly uint TaskbarCreatedMessage = PInvoke.RegisterWindowMessage("TaskbarCreated");

    /// <summary>El Shell_TrayWnd del Explorador: el primero cuyo PID no es el nuestro (ManagedShell crea uno falso en nuestro proceso).</summary>
    public static nint FindExplorerTray() => FindForeign(TrayClass).FirstOrDefault();

    /// <summary>Abre o cierra el Inicio nativo sin simular teclas: <c>WM_SYSCOMMAND/SC_TASKLIST</c> a la barra del Explorador. False si no hay barra del Explorador.</summary>
    public static bool OpenStartMenu()
    {
        nint tray = FindExplorerTray();
        if (tray == 0) return false;
        PInvoke.PostMessage(new HWND(tray), PInvoke.WM_SYSCOMMAND, (nuint)PInvoke.SC_TASKLIST, default);
        return true;
    }

    /// <summary>PID del proceso dueño de <paramref name="window"/>; 0 si no existe.</summary>
    public static uint ProcessIdOf(nint window)
    {
        if (window == 0) return 0;
        uint pid = 0;
        unsafe { _ = PInvoke.GetWindowThreadProcessId(new HWND(window), &pid); }
        return pid;
    }

    /// <summary>Estado de auto-ocultar (<c>ABM_GETSTATE</c>: 1 auto-ocultar, 2 siempre visible).</summary>
    public static int GetState(nint tray) => (int)SendAppBar(PInvoke.ABM_GETSTATE, tray, 0);

    public static void SetState(nint tray, int state) => SendAppBar(PInvoke.ABM_SETSTATE, tray, state);

    /// <summary>
    /// Oculta la barra nativa del monitor principal: auto-ocultar (libera el área de trabajo que reservaba) y
    /// <c>SW_HIDE</c>. Los <c>Shell_SecondaryTrayWnd</c> quedan como están (el auto-ocultar es global).
    /// </summary>
    public static void Hide(nint tray)
    {
        if (GetState(tray) != TaskbarStateFile.AutoHide) SetState(tray, TaskbarStateFile.AutoHide);
        PInvoke.ShowWindow(new HWND(tray), SHOW_WINDOW_CMD.SW_HIDE);
    }

    /// <summary>
    /// Restaura el estado original y vuelve a mostrar la barra nativa y las secundarias. Devuelve false si no hay Explorador
    /// (no hay nada que restaurar todavía). No difunde <c>TaskbarCreated</c>: ver <see cref="BroadcastTaskbarCreated"/>.
    /// </summary>
    public static bool Restore(int state)
    {
        nint tray = FindExplorerTray();
        if (tray == 0)
        {
            Log.Warn("restore: no se encontró el Shell_TrayWnd del Explorador");
            return false;
        }
        SetState(tray, state);
        PInvoke.ShowWindow(new HWND(tray), SHOW_WINDOW_CMD.SW_SHOW);
        foreach (nint secondary in FindForeign(SecondaryTrayClass))
            PInvoke.ShowWindow(new HWND(secondary), SHOW_WINDOW_CMD.SW_SHOW);
        Log.Info($"restore: estado {state}, visible={(bool)PInvoke.IsWindowVisible(new HWND(tray))}");
        return true;
    }

    /// <summary>Pide a todas las apps que vuelvan a registrar sus íconos de bandeja.</summary>
    public static void BroadcastTaskbarCreated()
    {
        PInvoke.SendNotifyMessage(HWND.HWND_BROADCAST, TaskbarCreatedMessage, default, default);
        Log.Info("difundido TaskbarCreated");
    }

    /// <summary>Salida limpia del Explorador (<c>WM_USER+436</c>, "Salir del Explorador"). Devuelve el PID del proceso o 0.</summary>
    public static uint RequestExplorerExit()
    {
        nint tray = FindExplorerTray();
        if (tray == 0) return 0;
        uint pid = ProcessIdOf(tray);
        PInvoke.PostMessage(new HWND(tray), 0x5B4, default, default);
        return pid;
    }

    private static IEnumerable<nint> FindForeign(string windowClass)
    {
        uint self = (uint)Environment.ProcessId;
        HWND h = HWND.Null;
        while ((h = PInvoke.FindWindowEx(HWND.Null, h, windowClass, null)) != HWND.Null)
        {
            if (ProcessIdOf(h) != self) yield return h;
        }
    }

    private static unsafe nuint SendAppBar(uint message, nint tray, nint lParam)
    {
        var data = new APPBARDATA { cbSize = (uint)sizeof(APPBARDATA), hWnd = new HWND(tray), lParam = lParam };
        return PInvoke.SHAppBarMessage(message, ref data);
    }
}
