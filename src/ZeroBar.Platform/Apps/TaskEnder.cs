using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Apps;

/// <summary>
/// "Finalizar tarea" del menú de un botón: mata el proceso dueño de cada ventana. Una app de la Store tiene su ventana dentro de
/// ApplicationFrameHost.exe: el dueño real es el de su ventana hija <c>Windows.UI.Core.CoreWindow</c>. Nunca mata al Explorador,
/// a ApplicationFrameHost ni al propio proceso. Sin confirmación (como Windows).
/// </summary>
internal static class TaskEnder
{
    private const string FrameHost = "ApplicationFrameHost", CoreWindowClass = "Windows.UI.Core.CoreWindow";

    public static void End(IReadOnlyList<long> handles)
    {
        var pids = new HashSet<uint>();
        foreach (long handle in handles)
        {
            try
            {
                uint pid = OwnerPid(new HWND((nint)handle));
                if (pid != 0) pids.Add(pid);
            }
            catch (Exception ex) { Log.Warn($"tareas: no se pudo leer el proceso de la ventana 0x{handle:X}", ex); }
        }

        foreach (uint pid in pids)
        {
            try
            {
                if (pid == (uint)Environment.ProcessId) continue;
                using Process process = Process.GetProcessById((int)pid);
                if (IsProtected(process.ProcessName)) continue;
                process.Kill();
                Log.Info($"tareas: finalizada la tarea {process.ProcessName} (pid {pid})");
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // El proceso ya terminó.
            }
            catch (Exception ex)
            {
                Log.Warn($"tareas: no se pudo finalizar el proceso {pid}", ex);
            }
        }
    }

    private static bool IsProtected(string name) =>
        name.Equals("explorer", StringComparison.OrdinalIgnoreCase) || name.Equals(FrameHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>El pid dueño de la ventana; para una de ApplicationFrameHost, el de su CoreWindow (0 si no se encuentra).</summary>
    private static unsafe uint OwnerPid(HWND window)
    {
        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(window, &pid);
        if (pid == 0) return 0;

        string name;
        try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return 0; }
        if (!name.Equals(FrameHost, StringComparison.OrdinalIgnoreCase)) return pid;

        HWND child = HWND.Null;
        while ((child = PInvoke.FindWindowEx(window, child, CoreWindowClass, null)) != HWND.Null)
        {
            uint childPid = 0;
            _ = PInvoke.GetWindowThreadProcessId(child, &childPid);
            if (childPid != 0 && childPid != pid) return childPid;
        }
        return 0;
    }
}
