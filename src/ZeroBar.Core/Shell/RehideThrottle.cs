namespace ZeroBar.Core.Shell;

/// <summary>Qué hacer con un aviso de que la barra nativa se mostró.</summary>
public enum RehideKind
{
    /// <summary>Volver a ocultarla ahora.</summary>
    Rehide,
    /// <summary>No tocarla: hay una pausa en curso (se vuelve a ocultar al terminar).</summary>
    Ignore,
    /// <summary>Demasiados re-ocultados seguidos: pausar <see cref="RehideDecision.PauseMs"/> y llamar a <see cref="RehideThrottle.Resume"/> al terminar.</summary>
    Pause,
}

/// <summary>Resultado de <see cref="RehideThrottle.OnShow"/>. <see cref="PauseMs"/> solo vale con <see cref="RehideKind.Pause"/>.</summary>
public readonly record struct RehideDecision(RehideKind Kind, long PauseMs = 0);

/// <summary>
/// Cadencia del re-ocultado de la barra nativa: nunca se rinde, solo respira. Hasta 10 re-ocultados en 5 s; el siguiente aviso
/// abre una pausa (2 s, 5 s, 15 s y 30 s como tope si se repiten; vuelve a 2 s tras 60 s de calma) y al terminarla quien llama
/// vuelve a ocultar una vez. Tras <see cref="Attached"/> hay 5 s de gracia en los que se re-oculta sin contar: el Explorador
/// recién arrancado muestra su barra decenas de veces mientras se inicializa y eso no es otra herramienta peleando.
/// No es thread-safe (un solo hilo, el de UI); los tiempos son milisegundos monótonos que pasa quien llama.
/// </summary>
public sealed class RehideThrottle
{
    private readonly RateLimiter _limiter;
    private readonly long _graceMs;
    private readonly long[] _ladderMs;
    private readonly long _calmResetMs;

    private long _graceUntil = long.MinValue;
    private bool _paused;
    private long _pauseUntil;
    private bool _hasPauseEnd;
    private long _lastPauseEnd;
    private int _level = -1;

    public RehideThrottle(
        int maxRehides = 10,
        TimeSpan? window = null,
        TimeSpan? grace = null,
        IReadOnlyList<TimeSpan>? ladder = null,
        TimeSpan? calmReset = null)
    {
        _limiter = new RateLimiter(maxRehides, window ?? TimeSpan.FromSeconds(5));
        _graceMs = (long)(grace ?? TimeSpan.FromSeconds(5)).TotalMilliseconds;
        _ladderMs = (ladder ?? [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)])
            .Select(t => (long)t.TotalMilliseconds).ToArray();
        _calmResetMs = (long)(calmReset ?? TimeSpan.FromSeconds(60)).TotalMilliseconds;
        if (_ladderMs.Length == 0) throw new ArgumentException("La escalera de pausas no puede estar vacía.", nameof(ladder));
    }

    /// <summary>Hay una pausa vigente en <paramref name="nowMs"/>.</summary>
    public bool IsPaused(long nowMs) => _paused && nowMs < _pauseUntil;

    /// <summary>Engancho nuevo: olvida todo (límite, pausa, escalera) y abre 5 s de gracia.</summary>
    public void Attached(long nowMs)
    {
        _limiter.Reset();
        _paused = false;
        _hasPauseEnd = false;
        _level = -1;
        _graceUntil = nowMs + _graceMs;
    }

    /// <summary>La barra nativa se mostró en <paramref name="nowMs"/>: qué hacer.</summary>
    public RehideDecision OnShow(long nowMs)
    {
        if (_paused)
        {
            if (nowMs < _pauseUntil) return new RehideDecision(RehideKind.Ignore);
            EndPause(_pauseUntil); // la pausa ya venció aunque su aviso aún no llegó: el aviso solo volverá a ocultar
        }

        if (nowMs < _graceUntil) return new RehideDecision(RehideKind.Rehide); // la gracia no cuenta contra el límite
        if (_limiter.TryAcquire(nowMs)) return new RehideDecision(RehideKind.Rehide);

        _level = !_hasPauseEnd || nowMs - _lastPauseEnd > _calmResetMs || _level < 0
            ? 0
            : Math.Min(_level + 1, _ladderMs.Length - 1);
        long pauseMs = _ladderMs[_level];
        _paused = true;
        _pauseUntil = nowMs + pauseMs;
        return new RehideDecision(RehideKind.Pause, pauseMs);
    }

    /// <summary>Terminó la pausa: se vuelve a contar desde cero. Quien llama vuelve a ocultar la barra una vez.</summary>
    public void Resume(long nowMs) => EndPause(nowMs);

    private void EndPause(long endMs)
    {
        _paused = false;
        _hasPauseEnd = true;
        _lastPauseEnd = endMs;
        _limiter.Reset();
    }
}
