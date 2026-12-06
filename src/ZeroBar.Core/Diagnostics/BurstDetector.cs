namespace ZeroBar.Core.Diagnostics;

/// <summary>
/// Detecta ráfagas de un evento (p. ej. cambios de orden Z de la barra: una pelea con otra ventana topmost) para dejarlas en el log
/// sin inundarlo: avisa una sola vez cuando hay más de <c>max</c> eventos dentro de <c>window</c>, y se rearma recién después de un
/// intervalo <c>window</c> sin eventos. Puro (el que llama pasa la hora en milisegundos monótonos). No es thread-safe.
/// </summary>
public sealed class BurstDetector(int max, TimeSpan window)
{
    private readonly Queue<long> _stamps = new();
    private bool _reported;
    private long _last;

    /// <summary>Registra un evento en <paramref name="nowMs"/>. True solo en el evento que hace que se detecte la ráfaga.</summary>
    public bool Record(long nowMs)
    {
        long windowMs = (long)window.TotalMilliseconds;
        if (_reported && nowMs - _last >= windowMs) _reported = false; // hubo calma: se rearma
        _last = nowMs;
        if (_reported) return false;

        while (_stamps.Count > 0 && nowMs - _stamps.Peek() >= windowMs) _stamps.Dequeue();
        _stamps.Enqueue(nowMs);
        if (_stamps.Count <= max) return false;
        _stamps.Clear();
        _reported = true;
        return true;
    }
}
