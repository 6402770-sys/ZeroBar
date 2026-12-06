// Origen: ZeroStart/src/ZeroStart.Platform/Shell/StaWorker.cs (sin RunOnNewThread)
using Windows.Win32;
using Windows.Win32.System.Com;

namespace ZeroBar.Platform.Apps;

/// <summary>
/// Un único hilo STA (COM inicializado) que procesa una cola de trabajos de a uno. El hilo se crea al primer
/// trabajo y termina solo tras <see cref="IdleTimeout"/> sin trabajo (no hay polling: espera en un semáforo).
/// </summary>
internal sealed class StaWorker : IDisposable
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(30);

    private readonly object _lock = new();
    private readonly Queue<Action> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly string _name;
    private Thread? _thread;
    private bool _disposed;

    public StaWorker(string name) => _name = name;

    /// <summary>Encola <paramref name="work"/>; si <paramref name="ct"/> se cancela antes de ejecutarse, no corre.</summary>
    public Task<T> RunAsync<T>(Func<T> work, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (ct.IsCancellationRequested) { tcs.SetCanceled(ct); return tcs.Task; }
        var reg = ct.CanBeCanceled ? ct.Register(static s => ((TaskCompletionSource<T>)s!).TrySetCanceled(), tcs) : default;
        Enqueue(() =>
        {
            try
            {
                if (tcs.Task.IsCompleted) return; // cancelado mientras esperaba
                tcs.TrySetResult(work());
            }
            catch (Exception ex) { tcs.TrySetException(ex); }
            finally { reg.Dispose(); }
        });
        return tcs.Task;
    }

    private void Enqueue(Action a)
    {
        lock (_lock)
        {
            if (_disposed) { a(); return; }
            _queue.Enqueue(a);
            if (_thread is null)
            {
                _thread = new Thread(Loop) { IsBackground = true, Name = _name };
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }
        }
        _signal.Release();
    }

    private void Loop()
    {
        bool com = PInvoke.CoInitializeEx(COINIT.COINIT_APARTMENTTHREADED | COINIT.COINIT_DISABLE_OLE1DDE).Succeeded;
        try
        {
            while (true)
            {
                if (!_signal.Wait(IdleTimeout))
                {
                    lock (_lock)
                    {
                        // Carrera: llegó trabajo justo al vencer el timeout; el semáforo ya fue liberado.
                        if (_queue.Count > 0 || _signal.CurrentCount > 0) continue;
                        _thread = null;
                        return;
                    }
                }
                Action? a;
                lock (_lock)
                {
                    if (!_queue.TryDequeue(out a))
                    {
                        if (_disposed) { _thread = null; return; }
                        continue;
                    }
                }
                a();
            }
        }
        finally { if (com) PInvoke.CoUninitialize(); }
    }

    public void Dispose()
    {
        lock (_lock) _disposed = true;
        _signal.Release();
    }
}
