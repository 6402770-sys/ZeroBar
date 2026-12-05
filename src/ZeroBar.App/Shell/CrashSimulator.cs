#if DEBUG
using System.Windows.Threading;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.App.Shell;

/// <summary>
/// Solo en Debug: simula un crash ~3 s después del arranque según la variable de entorno <c>ZB_CRASH</c> para probar los caminos de
/// salida de emergencia. <c>1</c> = excepción en el Dispatcher · <c>2</c> = excepción en un hilo de fondo · <c>3</c> = tarea con
/// excepción no observada (no debe matar el proceso).
/// </summary>
internal static class CrashSimulator
{
    public static void ArmFromEnvironment(Dispatcher dispatcher)
    {
        string? mode = Environment.GetEnvironmentVariable("ZB_CRASH");
        if (mode is not ("1" or "2" or "3")) return;

        Log.Warn($"ZB_CRASH={mode}: se simulará un crash en 3 s");
        var timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            switch (mode)
            {
                case "1":
                    throw new InvalidOperationException("ZB_CRASH=1: excepción simulada en el Dispatcher");
                case "2":
                    new Thread(() => throw new InvalidOperationException("ZB_CRASH=2: excepción simulada en un hilo de fondo"))
                        { IsBackground = true }.Start();
                    break;
                default:
                    _ = Task.Run(() => throw new InvalidOperationException("ZB_CRASH=3: excepción de tarea no observada"));
                    Thread.Sleep(200); // que la tarea falle antes de recolectarla
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    Log.Info("ZB_CRASH=3: recolección forzada; el proceso debe seguir vivo");
                    break;
            }
        };
        timer.Start();
    }
}
#endif
