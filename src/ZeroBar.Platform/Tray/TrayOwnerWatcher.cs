using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Tray;

/// <summary>
/// Avisa cuando termina alguno de los procesos dueños de los íconos de la bandeja, para sacar los que una app dejó sin borrar
/// (<c>NIM_DELETE</c>) al cerrarse. Sin polling: <c>OpenProcess(SYNCHRONIZE)</c> + <see cref="ThreadPool.RegisterWaitForSingleObject"/>,
/// una espera por proceso. Un proceso que no se puede abrir queda sin vigilar (sus íconos muertos salen con el próximo cambio de la
/// bandeja o al abrir el desplegable). <see cref="Sync"/> y <see cref="Dispose"/>, en el hilo de UI.
/// </summary>
internal sealed class TrayOwnerWatcher : IDisposable
{
    private readonly Action _onExit;
    private readonly Dictionary<uint, Watch?> _watches = []; // null = no se pudo abrir: no se reintenta mientras siga siendo dueño

    /// <param name="onExit">Terminó un proceso vigilado. Se llama desde el pool.</param>
    public TrayOwnerWatcher(Action onExit) => _onExit = onExit;

    /// <summary>Deja vigilados exactamente los procesos <paramref name="owners"/> (el 0 se ignora).</summary>
    public void Sync(IReadOnlySet<uint> owners)
    {
        // Los que ya terminaron se sueltan aunque su número siga en la lista: puede ser otro proceso que lo reusó.
        foreach (var (pid, watch) in _watches.ToArray())
        {
            if (owners.Contains(pid) && watch is not { Exited: true }) continue;
            watch?.Dispose();
            _watches.Remove(pid);
        }
        foreach (uint pid in owners)
        {
            if (pid == 0 || _watches.ContainsKey(pid)) continue;
            HANDLE process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, pid);
            if (process.IsNull) Log.Info($"bandeja: no se pudo vigilar el proceso {pid} dueño de un ícono");
            _watches[pid] = process.IsNull ? null : new Watch(process, _onExit);
        }
    }

    public void Dispose()
    {
        foreach (Watch? watch in _watches.Values) watch?.Dispose();
        _watches.Clear();
    }

    private sealed class Watch : IDisposable
    {
        private readonly ProcessWaitHandle _process;
        private readonly RegisteredWaitHandle _registered;
        private volatile bool _exited, _disposed;

        // El SafeWaitHandle es dueño del handle del proceso y la espera registrada le toma una referencia: cerrarlo después de
        // Unregister no lo invalida bajo el hilo de espera (igual que ExplorerRestartWatcher).
        public Watch(HANDLE process, Action onExit)
        {
            _process = new ProcessWaitHandle(process);
            _registered = ThreadPool.RegisterWaitForSingleObject(_process, (_, _) =>
            {
                _exited = true;
                if (!_disposed) onExit();
            }, null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public bool Exited => _exited;

        public void Dispose()
        {
            _disposed = true;
            _registered.Unregister(null);
            _process.Dispose();
        }
    }

    private sealed class ProcessWaitHandle : WaitHandle
    {
        public ProcessWaitHandle(nint process) => SafeWaitHandle = new SafeWaitHandle(process, ownsHandle: true);
    }
}
