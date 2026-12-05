namespace ZeroBar.Core.Shell;

/// <summary>
/// Ventana deslizante: permite como máximo <c>max</c> eventos en cualquier intervalo de <c>window</c>. Lo usa el re-ocultado de
/// la barra nativa para no pelear sin fin con otra herramienta que la vuelve a mostrar. No es thread-safe (un solo hilo, el de UI).
/// </summary>
public sealed class RateLimiter(int max, TimeSpan window)
{
    private readonly Queue<long> _stamps = new();

    /// <summary>Registra un evento en <paramref name="nowMs"/> (milisegundos monótonos). False si superaría el límite.</summary>
    public bool TryAcquire(long nowMs)
    {
        long windowMs = (long)window.TotalMilliseconds;
        while (_stamps.Count > 0 && nowMs - _stamps.Peek() >= windowMs) _stamps.Dequeue();
        if (_stamps.Count >= max) return false;
        _stamps.Enqueue(nowMs);
        return true;
    }

    public void Reset() => _stamps.Clear();
}
