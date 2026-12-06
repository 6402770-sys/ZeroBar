namespace ZeroBar.Core.Diagnostics;

/// <summary>
/// Mide cuánto tarda cada tarea del hilo de UI (empieza / termina, con anidamiento) y dice cuáles pasaron el umbral sin bombear
/// mensajes. Una tarea que dentro corre otras (un bucle de mensajes anidado: <c>MessageBox</c>, <c>PushFrame</c>) sí bombeó, así que no
/// se reporta: mientras tanto el hilo atendía los mensajes que otras apps le mandan con <c>SendMessage</c>. Puro, sin timers: el que
/// llama pasa la hora (milisegundos monótonos). No es thread-safe (un solo hilo, el de UI).
/// </summary>
public sealed class StallTracker(long thresholdMs)
{
    /// <summary>Tope de tareas abiertas: si una nunca avisó que terminó (excepción), no se acumulan para siempre.</summary>
    public const int MaxDepth = 64;

    private readonly List<Frame> _stack = [];

    public long ThresholdMs => thresholdMs;

    /// <summary>Tareas empezadas y todavía sin terminar.</summary>
    public int Depth => _stack.Count;

    /// <summary>Empezó la tarea <paramref name="key"/>. La que la contiene (si hay) pasa a contar como "bombeó".</summary>
    public void Begin(object key, long nowMs)
    {
        if (_stack.Count >= MaxDepth) _stack.Clear();
        if (_stack.Count > 0) _stack[^1] = _stack[^1] with { Pumped = true };
        _stack.Add(new Frame(key, nowMs, false));
    }

    /// <summary>
    /// Terminó (o se abortó) la tarea <paramref name="key"/>. Devuelve los milisegundos que tardó si llegó al umbral sin bombear; null si
    /// no, o si no estaba empezada (una tarea abortada antes de correr). Las que quedaron abiertas encima de ella se descartan.
    /// </summary>
    public long? End(object key, long nowMs)
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(_stack[i].Key, key)) continue;
            Frame frame = _stack[i];
            _stack.RemoveRange(i, _stack.Count - i);
            long elapsed = nowMs - frame.StartMs;
            return !frame.Pumped && elapsed >= thresholdMs ? elapsed : null;
        }
        return null;
    }

    private readonly record struct Frame(object Key, long StartMs, bool Pumped);
}
