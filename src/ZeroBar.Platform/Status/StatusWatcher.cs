using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Base de los vigilantes de estado del sistema (volumen, red, energía; T9). Una instancia por proceso. La suscripción al sistema
/// operativo empieza cuando se engancha el primer oyente de <see cref="Changed"/> y termina cuando se va el último, así un widget que no
/// está en la barra no cuesta nada. Todo el acceso (suscribir, <see cref="Current"/>, <see cref="Refresh"/>) es del hilo de UI; los
/// avisos del sistema llegan en hilos ajenos y solo piden una relectura que corre en el hilo de UI (<c>post</c>), agrupada: una
/// ráfaga de avisos hace una sola lectura. La instantánea es un registro de Core: solo se avisa si cambió de verdad.
/// </summary>
public abstract class StatusWatcher<T> : IDisposable where T : class
{
    private readonly Action<Action> _post;
    private Action<T>? _changed;
    private T? _current;
    private int _pending;
    private bool _running, _disposed;

    /// <param name="post">Ejecuta una acción en el hilo de UI; se puede llamar desde cualquier hilo.</param>
    protected StatusWatcher(Action<Action> post) => _post = post;

    /// <summary>Cambió la instantánea (ya en el hilo de UI). Enganchar el primer oyente arranca la vigilancia; soltar el último la detiene.</summary>
    public event Action<T>? Changed
    {
        add
        {
            bool first = _changed is null;
            _changed += value;
            if (first && _changed is not null) Start();
        }
        remove
        {
            _changed -= value;
            if (_changed is null) Stop();
        }
    }

    /// <summary>La instantánea actual: la guardada mientras hay oyentes; una lectura de una sola vez si no hay ninguno.</summary>
    public T Current => _running && _current is not null ? _current : SafeRead();

    /// <summary>Vuelve a leer ahora (hilo de UI) y avisa si cambió. Para lo que el sistema no avisa (las barras de señal del Wi-Fi).</summary>
    public void Refresh()
    {
        if (!_running || _disposed) return;
        T next = SafeRead();
        if (next.Equals(_current)) return;
        _current = next;
        _changed?.Invoke(next);
    }

    /// <summary>Lo que llaman los avisos del sistema, desde cualquier hilo: pide una relectura en el hilo de UI (una por ráfaga).</summary>
    protected void RequestRefresh()
    {
        if (_disposed || Interlocked.Exchange(ref _pending, 1) == 1) return;
        _post(() =>
        {
            Volatile.Write(ref _pending, 0);
            Refresh();
        });
    }

    /// <summary>Empieza a escuchar al sistema (hilo de UI). Lo que lance se registra y se sigue sin avisos en vivo.</summary>
    protected abstract void OnStart();

    /// <summary>Deja de escuchar y libera todo lo que <see cref="OnStart"/> tomó (hilo de UI). Debe poder llamarse tras un <see cref="OnStart"/> a medias.</summary>
    protected abstract void OnStop();

    /// <summary>Lee el estado del sistema ahora. Puede llamarse con la vigilancia detenida (lectura de una sola vez).</summary>
    protected abstract T Read();

    /// <summary>La instantánea de "no hay nada" (si la lectura falla sin tener una anterior).</summary>
    protected abstract T Fallback { get; }

    private T SafeRead()
    {
        try { return Read(); }
        catch (Exception ex)
        {
            Log.Warn($"{GetType().Name}: falló la lectura", ex);
            return _current ?? Fallback;
        }
    }

    private void Start()
    {
        if (_running || _disposed) return;
        _running = true;
        try { OnStart(); }
        catch (Exception ex) { Log.Warn($"{GetType().Name}: falló el arranque; sin avisos en vivo", ex); }
        _current = SafeRead();
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;
        _current = null;
        try { OnStop(); }
        catch (Exception ex) { Log.Warn($"{GetType().Name}: falló la detención", ex); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
        _changed = null;
    }
}
