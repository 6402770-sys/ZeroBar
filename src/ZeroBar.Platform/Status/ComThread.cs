using System.Collections.Concurrent;
using Windows.Win32;
using Windows.Win32.System.Com;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Hilo STA con una cola para llamar a objetos COM de otro proceso sin tocar el hilo de UI (escritorios virtuales y "No molestar", los dos que
/// usan interfaces internas). Corre los trabajos de a uno; al completar la cola suelta los objetos COM (<c>onExit</c>) y termina.
/// <see cref="RunAsync{T}"/> pone un plazo a cada llamada: si el servicio no responde, la llamada se da por fallida y las siguientes se omiten
/// hasta que la colgada vuelva (un servicio ocupado no congela la barra).
/// </summary>
internal sealed class ComThread
{
    private readonly BlockingCollection<Action> _queue = [];
    private readonly string _owner, _logPrefix, _service;
    private int _hung;

    /// <param name="name">Nombre del hilo.</param>
    /// <param name="logPrefix">Prefijo de los mensajes del log ("escritorios").</param>
    /// <param name="service">Quién atiende las llamadas, para el log ("el Explorador").</param>
    /// <param name="onExit">Suelta los objetos COM; corre en este hilo al terminar.</param>
    public ComThread(string name, string logPrefix, string service, Action onExit)
    {
        _owner = name;
        _logPrefix = logPrefix;
        _service = service;
        var thread = new Thread(() => Loop(onExit)) { IsBackground = true, Name = name };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public Task<T> Run<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _queue.Add(() =>
            {
                try { tcs.TrySetResult(work()); }
                catch (Exception ex) { tcs.TrySetException(ex); }
            });
        }
        catch (InvalidOperationException) { tcs.TrySetException(new ObjectDisposedException(_owner)); }
        return tcs.Task;
    }

    /// <summary>Corre <paramref name="work"/> en el hilo con un plazo de <paramref name="timeout"/>: <paramref name="timedOut"/> si venció o si la anterior sigue colgada, <paramref name="failed"/> si lanzó.</summary>
    public async Task<T> RunAsync<T>(string what, Func<T> work, T timedOut, T failed, TimeSpan timeout)
    {
        if (Volatile.Read(ref _hung) != 0)
        {
            Log.Warn($"{_logPrefix}: {what}: se omite, {_service} sigue sin responder a la llamada anterior");
            return timedOut;
        }
        Task<T> task = Run(work);
        try
        {
            return await task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Interlocked.Exchange(ref _hung, 1);
            _ = task.ContinueWith(_ => Volatile.Write(ref _hung, 0), TaskScheduler.Default);
            Log.Warn($"{_logPrefix}: {what}: {_service} no respondió en {timeout.TotalSeconds:0} s");
            return timedOut;
        }
        catch (Exception ex)
        {
            Log.Warn($"{_logPrefix}: falló {what}", ex);
            return failed;
        }
    }

    public void Complete() => _queue.CompleteAdding();

    private void Loop(Action onExit)
    {
        bool com = PInvoke.CoInitializeEx(COINIT.COINIT_APARTMENTTHREADED | COINIT.COINIT_DISABLE_OLE1DDE).Succeeded;
        try
        {
            foreach (Action work in _queue.GetConsumingEnumerable()) work();
        }
        catch (Exception ex) { Log.Error($"{_logPrefix}: error en el hilo COM", ex); }
        finally
        {
            try { onExit(); } catch (Exception ex) { Log.Warn($"{_logPrefix}: no se pudo soltar la API interna", ex); }
            if (com) PInvoke.CoUninitialize();
        }
    }
}
