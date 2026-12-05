// Spike T2a (descartable): prueba ManagedShell 0.0.379 en Windows 11 26300.
// Modos:
//   ManagedShellProbe.exe                     barra de prueba (AppBar abajo, 48 px)
//   ManagedShellProbe.exe --restore-taskbar   restaura la barra nativa y sale
//   ManagedShellProbe.exe --watchdog <pid>    espera a que <pid> muera y restaura la barra nativa
// Variables de entorno:
//   PROBE_THROW=1        lanza una excepción en el Dispatcher a los 5 s
//   PROBE_NOHANDLER=1    no instala los handlers de excepción (línea base)
//   PROBE_NO_TBC=1       no maneja TaskbarCreated (reinicio del Explorador) por su cuenta
//   PROBE_TRANSPARENT=1  AllowsTransparency + cápsula con margen 8 y radio 12
//   PROBE_WATCHDOG=1     lanza un proceso watchdog al arrancar
//   PROBE_LOG=<ruta>     archivo de log (default %TEMP%\ManagedShellProbe.log)
// Eventos con nombre (para manejarla desde fuera sin mandar teclas):
//   ManagedShellProbe.Quit / .Dump / .Activate / .TrayLeft / .TrayRight / .Trim
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Logging;
using ManagedShell.Interop;

namespace ManagedShellProbe;

public static class Program
{
    public static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static readonly string LogPath = Environment.GetEnvironmentVariable("PROBE_LOG")
        ?? Path.Combine(Path.GetTempPath(), "ManagedShellProbe.log");
    public static readonly string StatePath = Path.Combine(Path.GetTempPath(), "ManagedShellProbe.taskbarstate");
    private static readonly object LogLock = new();

    public static void Log(string msg)
    {
        lock (LogLock)
        {
            try { File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {msg}{Environment.NewLine}"); } catch { }
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--restore-taskbar")
        {
            Log("--restore-taskbar");
            NativeRestore.Restore("cli");
            NativeRestore.BroadcastTaskbarCreated();
            return 0;
        }
        if (args.Length > 1 && args[0] == "--watchdog")
        {
            return Watchdog(int.Parse(args[1]));
        }

        Log($"=== probe start, process start→Main {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:F0} ms");
        var app = new ProbeApp();
        return app.Run();
    }

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    private static int Watchdog(int pid)
    {
        Log($"watchdog: waiting for {pid}");
        // Nota: Process.WaitForExit() no volvía en este modo (STA): se usa OpenProcess + WaitForSingleObject.
        IntPtr h = OpenProcess(0x00100000 /* SYNCHRONIZE */, false, pid);
        if (h == IntPtr.Zero) Log("watchdog: process already gone");
        else
        {
            uint r = WaitForSingleObject(h, 0xFFFFFFFF);
            CloseHandle(h);
            Log($"watchdog: {pid} exited (wait result {r})");
        }
        NativeRestore.Restore("watchdog");
        NativeRestore.BroadcastTaskbarCreated();
        return 0;
    }
}

/// <summary>Restauración sin ManagedShell: Win32 puro, válida desde otro proceso.</summary>
public static class NativeRestore
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("shell32.dll")] static extern uint SHAppBarMessage(uint msg, ref NativeMethods.APPBARDATA d);

    public static IntPtr FindExplorerTray()
    {
        IntPtr h = IntPtr.Zero;
        while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(h, out uint pid);
            if (pid != (uint)Environment.ProcessId) return h;
        }
        return IntPtr.Zero;
    }

    public static int ReadSavedState()
    {
        try { return int.Parse(File.ReadAllText(Program.StatePath).Trim()); } catch { return 0; }
    }

    public static void SaveState(int state)
    {
        try { File.WriteAllText(Program.StatePath, state.ToString()); } catch { }
    }

    public static void Restore(string why)
    {
        IntPtr tray = FindExplorerTray();
        int state = ReadSavedState();
        if (tray == IntPtr.Zero) { Program.Log($"restore({why}): explorer tray not found"); return; }
        var abd = new NativeMethods.APPBARDATA
        {
            cbSize = Marshal.SizeOf<NativeMethods.APPBARDATA>(),
            hWnd = tray,
            lParam = (IntPtr)state,
        };
        SHAppBarMessage((uint)NativeMethods.ABMsg.ABM_SETSTATE, ref abd);
        ShowWindow(tray, 5 /* SW_SHOW */);
        IntPtr sec = IntPtr.Zero;
        while ((sec = FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) ShowWindow(sec, 5);
        Program.Log($"restore({why}): state={state} visible={IsWindowVisible(tray)}");
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string s);
    [DllImport("user32.dll")] static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

    /// <summary>Pide a todas las apps que vuelvan a registrar sus íconos (con el Explorador).</summary>
    public static void BroadcastTaskbarCreated()
    {
        SendNotifyMessage((IntPtr)0xFFFF, RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);
        Program.Log("broadcast TaskbarCreated");
    }
}

public sealed class ProbeApp : Application
{
    private ShellManager _shell;
    private BarWindow _bar;
    private int _restored;
    private readonly List<RegisteredWaitHandle> _waits = new();
    private readonly Dictionary<string, int> _msLogCounts = new();

    public ShellManager Shell => _shell;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        bool noHandler = Env("PROBE_NOHANDLER");
        if (!noHandler)
        {
            DispatcherUnhandledException += (_, a) =>
            {
                Program.Log("DispatcherUnhandledException: " + a.Exception.Message);
                EmergencyRestore("dispatcher");
                // Sin PROBE_EXIT no se marca Handled (el runtime termina el proceso por su cuenta).
                // Con PROBE_EXIT=1: tras restaurar, salir explícitamente.
                if (Env("PROBE_EXIT"))
                {
                    a.Handled = true;
                    Program.Log("Environment.Exit(3) after restore");
                    Environment.Exit(3);
                }
            };
            AppDomain.CurrentDomain.UnhandledException += (_, a) =>
            {
                Program.Log("AppDomain.UnhandledException: " + (a.ExceptionObject as Exception)?.Message);
                EmergencyRestore("appdomain");
            };
            TaskScheduler.UnobservedTaskException += (_, a) =>
            {
                Program.Log("UnobservedTaskException: " + a.Exception.Message);
                a.SetObserved();
            };
            SessionEnding += (_, _) => GracefulShutdown("session-ending");
        }

        ShellLogger.Log += (_, a) =>
        {
            string key = a.Severity.ToString();
            lock (_msLogCounts) _msLogCounts[key] = _msLogCounts.TryGetValue(key, out int n) ? n + 1 : 1;
            Program.Log($"[MS {a.Severity}] {a.Message}");
        };

        long t0 = Program.Clock.ElapsedMilliseconds;
        var cfg = ShellManager.DefaultShellConfig;
        cfg.TaskIconSize = ManagedShell.Common.Enums.IconSize.Small;
        _shell = new ShellManager(cfg);
        long t1 = Program.Clock.ElapsedMilliseconds;
        Program.Log($"ShellManager ctor {t1 - t0} ms (thread {Environment.CurrentManagedThreadId}, apartment {Thread.CurrentThread.GetApartmentState()}); tray failed={_shell.NotificationArea.IsFailed}");

        // Guardar el estado original de la barra nativa ANTES de ocultarla (para restaurar desde otro proceso).
        var originalState = _shell.ExplorerHelper.GetTaskbarState();
        NativeRestore.SaveState((int)originalState);
        Program.Log($"native taskbar original ABState={originalState}");

        _bar = new BarWindow(this, _shell, Env("PROBE_TRANSPARENT"), !Env("PROBE_NO_TBC"));
        _bar.ContentRendered += (_, _) =>
            Program.Log($"bar ContentRendered at {Program.Clock.ElapsedMilliseconds} ms since Main; process start→now {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:F0} ms");
        _bar.Show();

        _shell.ExplorerHelper.HideExplorerTaskbar = true;
        Program.Log($"bar shown + native hidden at {Program.Clock.ElapsedMilliseconds} ms");

        if (Env("PROBE_THROW"))
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            t.Tick += (_, _) => { t.Stop(); Program.Log("PROBE_THROW: throwing on dispatcher"); throw new InvalidOperationException("PROBE_THROW test"); };
            t.Start();
        }

        if (Env("PROBE_WATCHDOG"))
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!, $"--watchdog {Environment.ProcessId}") { UseShellExecute = false };
            var wd = Process.Start(psi);
            Program.Log($"watchdog started pid {wd?.Id}");
        }

        if (Env("PROBE_STOPTIMERS"))
        {
            // Medición: detener los DispatcherTimer de 100 ms internos de ManagedShell (reflexión).
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            (typeof(ExplorerHelper).GetField("taskbarMonitor", bf)?.GetValue(_shell.ExplorerHelper) as DispatcherTimer)?.Stop();
            (typeof(ManagedShell.WindowsTray.TrayService).GetField("trayMonitor", bf)?.GetValue(_shell.TrayService) as DispatcherTimer)?.Stop();
            Program.Log("PROBE_STOPTIMERS: ManagedShell 100 ms timers stopped");
        }

        Hook("Quit", () => GracefulShutdown("quit-event"));
        Hook("Dump", Dump);
        Hook("Activate", () => _bar.ActivateNextTask());
        Hook("TrayLeft", () => _bar.ClickTray(System.Windows.Input.MouseButton.Left));
        Hook("TrayRight", () => _bar.ClickTray(System.Windows.Input.MouseButton.Right));
        Hook("Trim", () => { Program.Log("Trim: EmptyWorkingSet=" + EmptyWorkingSet(Process.GetCurrentProcess().Handle)); });
    }

    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);

    private static bool Env(string name) => Environment.GetEnvironmentVariable(name) == "1";

    private void Hook(string name, Action action)
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, "ManagedShellProbe." + name);
        _waits.Add(ThreadPool.RegisterWaitForSingleObject(ev, (_, _) => Dispatcher.BeginInvoke(action), null, Timeout.Infinite, false));
    }

    public void Dump()
    {
        Program.Log("---- DUMP ----");
        Program.Log($"bar rect {_bar.WindowRect.Left},{_bar.WindowRect.Top},{_bar.WindowRect.Right},{_bar.WindowRect.Bottom} registered={_shell.AppBarManager.AppBars.Contains(_bar)} topmost={_bar.Topmost} AllowsTransparency={_bar.AllowsTransparency} WindowStyle={_bar.WindowStyle}");
        Program.Log($"tasks: {_shell.Tasks.GroupedWindows.Cast<object>().Count()} shown");
        foreach (var w in _shell.Tasks.GroupedWindows.Cast<ManagedShell.WindowsTasks.ApplicationWindow>())
            Program.Log($"  task show={w.ShowInTaskbar} state={w.State} icon={(w.Icon != null)} title='{w.Title}' aumid={w.AppUserModelID}");
        Program.Log($"tray: {_shell.NotificationArea.TrayIcons.Count} icons");
        foreach (var i in _shell.NotificationArea.TrayIcons)
            Program.Log($"  tray hidden={i.IsHidden} pinned={i.IsPinned} icon={(i.Icon != null)} v={i.Version} guid={i.GUID} path='{i.Path}' title='{i.Title?.Replace('\n', ' ')}'");
        lock (_msLogCounts) Program.Log("ShellLogger counts: " + string.Join(", ", _msLogCounts.Select(kv => $"{kv.Key}={kv.Value}")));
        Program.Log($"GC: total={GC.GetTotalMemory(false) / 1024} KB gen0={GC.CollectionCount(0)} gen2={GC.CollectionCount(2)}");
    }

    public void GracefulShutdown(string why)
    {
        if (Interlocked.Exchange(ref _restored, 1) == 1) return;
        Program.Log($"graceful shutdown ({why})");
        try
        {
            _shell.AppBarManager.SignalGracefulShutdown();
            _shell.ExplorerHelper.HideExplorerTaskbar = false;
            _bar.AllowClose = true;
            _bar.Close();
            _shell.Dispose();
        }
        catch (Exception ex) { Program.Log("graceful shutdown error: " + ex); NativeRestore.Restore("graceful-fallback"); }
        Program.Log("graceful shutdown done");
        Shutdown();
    }

    /// <summary>Ruta de emergencia: puede correr en cualquier hilo y con el estado a medias.</summary>
    public void EmergencyRestore(string why)
    {
        if (Interlocked.Exchange(ref _restored, 1) == 1) return;
        Program.Log($"emergency restore ({why}) on thread {Environment.CurrentManagedThreadId}, ui={Dispatcher.CheckAccess()}");
        if (Dispatcher.CheckAccess())
        {
            try { _shell.AppBarManager.SignalGracefulShutdown(); } catch { }
            try { _shell.ExplorerHelper.HideExplorerTaskbar = false; } catch (Exception ex) { Program.Log("show: " + ex.Message); }
            try { _bar.AllowClose = true; _bar.Close(); } catch { }
            try { _shell.Dispose(); } catch (Exception ex) { Program.Log("dispose: " + ex.Message); }
        }
        // Siempre: restauración Win32 independiente de ManagedShell.
        try { NativeRestore.Restore("emergency-" + why); } catch (Exception ex) { Program.Log("native restore: " + ex.Message); }
    }
}
