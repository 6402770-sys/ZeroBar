// Origen: ZeroStart/src/ZeroStart.App/TrimService.cs (disparado por actividad de la barra en vez de por ocultar el launcher)
using System.Windows.Threading;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Platform.Memory;

namespace ZeroBar.App.Shell;

/// <summary>
/// SPEC §Presupuesto: 30 s después de la última interacción, un solo disparo de GC compactante + recorte del working set. No es un
/// polling: el timer corre solo tras <see cref="Idle"/> y se detiene con <see cref="Busy"/> (puntero sobre la barra, popup o menú
/// abierto). Hilo de UI.
/// </summary>
public sealed class MemoryTrimmer
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(30);
    private readonly DispatcherTimer _timer;

    public MemoryTrimmer(Dispatcher dispatcher)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = Delay };
        _timer.Tick += OnTick;
    }

    /// <summary>Terminó una interacción: recortar dentro de 30 s si no hay otra.</summary>
    public void Idle()
    {
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Empezó una interacción: no recortar mientras dura.</summary>
    public void Busy() => _timer.Stop();

    public void Stop() => _timer.Stop();

    private void OnTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        try
        {
            long started = Environment.TickCount64;
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            long gc = Environment.TickCount64 - started;
            WorkingSet.Trim();
            // Con los tiempos: mientras dura, el hilo de UI no atiende a las apps que le mandan mensajes (UiStallMonitor).
            Log.Info($"memoria: GC compactante ({gc} ms) + recorte del working set ({Environment.TickCount64 - started - gc} ms)");
        }
        catch (Exception ex)
        {
            Log.Warn("memoria: falló el recorte", ex);
        }
    }
}
