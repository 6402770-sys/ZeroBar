// Origen: ZeroStart/src/ZeroStart.App/Program.cs
using System.Runtime.CompilerServices;
using ZeroBar.App.Shell;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Shell;

namespace ZeroBar.App;

/// <summary>
/// Punto de entrada propio. Los modos de rescate (<c>--restore-taskbar</c>, <c>--quit</c>, <c>--watchdog</c>,
/// <c>--watchdog-launch</c>) no tocan WPF: el camino de la barra vive en <see cref="RunBar"/> con NoInlining, así que
/// compilar <c>Main</c> no carga PresentationFramework (SPEC §Invariante de seguridad).
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        LaunchMode mode = LaunchMode.Parse(args);
        try
        {
            return mode.Kind switch
            {
                LaunchKind.Invalid => LaunchMode.InvalidExitCode,
                LaunchKind.RestoreTaskbar => RescueModes.RestoreTaskbar(mode.Deep),
                LaunchKind.Quit => RescueModes.Quit(),
                LaunchKind.WatchdogLaunch => RescueModes.LaunchWatchdog(mode.Pid),
                LaunchKind.Watchdog => RescueModes.RunWatchdog(mode.Pid),
                _ => RunBar(),
            };
        }
        catch (Exception ex)
        {
            Log.Error($"error fatal en el modo {mode.Kind}", ex);
            return 1;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunBar()
    {
        // El mutex se mantiene vivo hasta el final del proceso (la instancia única y el watchdog dependen de él).
        Mutex? instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            Log.Info("ya hay otra instancia de ZeroBar; salgo");
            return 0;
        }

        StartupTrace.Mark("main");
        var app = new App();
        app.InitializeComponent();
        StartupTrace.Mark("app");
        int code = app.Run();
        GC.KeepAlive(instance);
        return code;
    }
}
