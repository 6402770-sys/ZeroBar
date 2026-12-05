using System.IO;
using System.Diagnostics;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Ipc;
using ZeroBar.Core.Shell;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Shell;

/// <summary>
/// Los modos de línea de comandos que no abren la barra: <c>--restore-taskbar [--deep]</c>, <c>--quit</c>, <c>--watchdog</c> y
/// <c>--watchdog-launch</c> (SPEC §Invariante de seguridad). Sin WPF, solo Win32 vía Platform. Loguean todo.
/// </summary>
internal static class RescueModes
{
    private static readonly TimeSpan InstanceExitWait = TimeSpan.FromSeconds(3);
    private const uint ExplorerExitWaitMs = 5000;

    /// <summary>Rescate manual y del instalador: cierra la ZeroBar que corre, restaura la nativa y (con <paramref name="deep"/>) reinicia el Explorador.</summary>
    public static int RestoreTaskbar(bool deep)
    {
        Log.Info($"--restore-taskbar (deep={deep})");
        StopRunningInstance();

        bool ok = RestoreFromDisk(new TaskbarStateFile(), "restore-taskbar");
        NativeTaskbar.BroadcastTaskbarCreated();
        if (deep) RestartExplorer();
        return ok ? 0 : 1;
    }

    /// <summary><c>--quit</c>: pide a la ZeroBar que corre que salga (instalador). 0 también si no hay ninguna.</summary>
    public static int Quit()
    {
        bool sent = ControlPipe.TrySend(new QuitCommand(), out _);
        Log.Info(sent ? "--quit: comando enviado" : "--quit: no hay instancia que responda");
        return 0;
    }

    /// <summary><c>--watchdog-launch &lt;pid&gt;</c>: lanza el watchdog y sale enseguida, así el watchdog queda sin padre vivo y "finalizar árbol" no lo mata.</summary>
    public static int LaunchWatchdog(int pid)
    {
        SelfProcess.Start($"{LaunchMode.WatchdogArg} {pid}");
        Log.Info($"watchdog-launch: watchdog lanzado para el pid {pid}");
        return 0;
    }

    /// <summary><c>--watchdog &lt;pid&gt;</c>: espera a que muera ZeroBar y, si dejó la barra nativa oculta, la restaura.</summary>
    public static int RunWatchdog(int pid)
    {
        Log.Info($"watchdog: vigilando el pid {pid}");
        ProcessWait.WaitForExit((uint)pid, ProcessWait.Infinite);

        if (SingleInstance.Exists())
        {
            Log.Info("watchdog: ya arrancó otra ZeroBar; no hago nada");
            return 0;
        }
        var file = new TaskbarStateFile();
        if (!file.Exists)
        {
            Log.Info("watchdog: sin archivo de estado (salida limpia); no hago nada");
            return 0;
        }

        Log.Warn("watchdog: ZeroBar terminó sin restaurar la barra nativa; restaurando");
        bool ok = RestoreFromDisk(file, "watchdog");
        NativeTaskbar.BroadcastTaskbarCreated();
        return ok ? 0 : 1;
    }

    /// <summary>
    /// Restaura la barra nativa con el estado guardado en disco; si falta o está corrupto, con el estado en vivo (solo se muestra).
    /// Borra el archivo solo si la restauración salió bien. No difunde <c>TaskbarCreated</c>.
    /// </summary>
    private static bool RestoreFromDisk(TaskbarStateFile file, string who)
    {
        int state;
        if (file.TryRead() is int stored) state = stored;
        else
        {
            nint tray = NativeTaskbar.FindExplorerTray();
            if (tray == 0)
            {
                Log.Warn($"{who}: no hay Explorador y no hay estado guardado; nada que restaurar");
                return false;
            }
            state = TaskbarPolicy.ResolveState(null, NativeTaskbar.GetState(tray));
            Log.Warn($"{who}: estado guardado {(file.Exists ? "corrupto" : "ausente")}; se muestra la barra nativa con el estado en vivo ({state})");
        }

        bool ok = NativeTaskbar.Restore(state);
        if (ok) file.Delete();
        else Log.Warn($"{who}: no se pudo restaurar; el archivo de estado se conserva");
        return ok;
    }

    /// <summary>Si hay otra ZeroBar corriendo, le pide salir y espera (máx. ~3 s) a que suelte el mutex.</summary>
    private static void StopRunningInstance()
    {
        if (!SingleInstance.Exists()) return;
        Log.Info("hay una ZeroBar corriendo; se le pide salir");
        bool sent = ControlPipe.TrySend(new QuitCommand(), out uint pid);
        var clock = Stopwatch.StartNew();
        if (sent && pid != 0) ProcessWait.WaitForExit(pid, (uint)InstanceExitWait.TotalMilliseconds);
        while (SingleInstance.Exists() && clock.Elapsed < InstanceExitWait) Thread.Sleep(100);
        if (SingleInstance.Exists()) Log.Warn("la ZeroBar que corría no salió a tiempo; se sigue igual");
    }

    /// <summary>Salida limpia del Explorador (borra un auto-ocultar persistido) y relanzado.</summary>
    private static void RestartExplorer()
    {
        uint pid = NativeTaskbar.RequestExplorerExit();
        if (pid == 0)
        {
            Log.Warn("deep: no hay Explorador al que pedirle salir");
            return;
        }
        if (!ProcessWait.WaitForExit(pid, ExplorerExitWaitMs))
        {
            Log.Warn($"deep: el Explorador (pid {pid}) no salió en {ExplorerExitWaitMs} ms; no se relanza");
            return;
        }
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        using Process? started = Process.Start(new ProcessStartInfo(explorer) { UseShellExecute = false });
        Log.Info("deep: Explorador relanzado");
    }
}
