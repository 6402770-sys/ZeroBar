using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Fase del ciclo Pomodoro.</summary>
public enum PomodoroPhase { Focus, ShortBreak, LongBreak }

/// <summary>Estado del reloj: quieto al inicio de la fase, corriendo o en pausa.</summary>
public enum PomodoroRun { Idle, Running, Paused }

/// <summary>Duraciones del ciclo en minutos y cuántos enfoques hay antes del descanso largo. Los defaults son los clásicos 25/5/15/4.</summary>
public sealed record PomodoroDurations(int FocusMin = 25, int ShortMin = 5, int LongMin = 15, int SessionsBeforeLong = 4)
{
    /// <summary>Largo de la fase.</summary>
    public TimeSpan Length(PomodoroPhase phase) => TimeSpan.FromMinutes(phase switch
    {
        PomodoroPhase.Focus => FocusMin,
        PomodoroPhase.ShortBreak => ShortMin,
        _ => LongMin,
    });
}

/// <summary>Resultado de <see cref="PomodoroState.Tick"/>: el estado nuevo y si en este tick terminó una fase (<see cref="FinishedPhase"/>).</summary>
public readonly record struct PomodoroTickResult(PomodoroState State, bool Finished, PomodoroPhase FinishedPhase);

/// <summary>
/// Estado inmutable del Pomodoro y sus transiciones puras (el reloj entra siempre como <c>now</c>; nada lee la hora). Corriendo guarda
/// <see cref="EndsAt"/>; quieto o en pausa guarda en <see cref="Stored"/> lo que queda (quieto: la fase completa). Al terminar una fase pasa a
/// la siguiente quieta, sin arrancarla sola. Orden: Enfoque, Descanso corto, ... y tras el enfoque N un Descanso largo, que vuelve al enfoque 1.
/// </summary>
public sealed record PomodoroState
{
    /// <summary>Margen sobre el próximo segundo entero para que el timer no despierte un pelo antes (ms).</summary>
    public const int TickMarginMs = 15;

    private PomodoroState() { }

    public PomodoroPhase Phase { get; private init; }

    /// <summary>Número del enfoque dentro del ciclo (1..N); los descansos llevan el del enfoque que los precede.</summary>
    public int Session { get; private init; } = 1;

    public PomodoroRun Run { get; private init; }

    public PomodoroDurations Durations { get; private init; } = new();

    /// <summary>Corriendo: cuándo termina la fase. Si no, null.</summary>
    public DateTimeOffset? EndsAt { get; private init; }

    /// <summary>Quieto: la fase completa. En pausa: lo que quedaba. Corriendo: sin uso.</summary>
    public TimeSpan Stored { get; private init; }

    /// <summary>Estado inicial: enfoque 1, quieto.</summary>
    public static PomodoroState Initial(PomodoroDurations? durations = null)
    {
        durations = Clean(durations);
        return new PomodoroState { Durations = durations, Stored = durations.Length(PomodoroPhase.Focus) };
    }

    /// <summary>Largo de la fase actual.</summary>
    public TimeSpan PhaseLength => Durations.Length(Phase);

    /// <summary>Lo que queda de la fase (nunca negativo).</summary>
    public TimeSpan Remaining(DateTimeOffset now)
    {
        TimeSpan r = Run == PomodoroRun.Running && EndsAt is { } end ? end - now : Stored;
        return r < TimeSpan.Zero ? TimeSpan.Zero : r;
    }

    /// <summary>Avance de la fase, 0 a 1.</summary>
    public double Progress(DateTimeOffset now)
    {
        double total = PhaseLength.TotalSeconds;
        return total <= 0 ? 0 : Math.Clamp(1 - Remaining(now).TotalSeconds / total, 0, 1);
    }

    /// <summary>Idle: la fase está completa y sin empezar (no hay nada que reiniciar).</summary>
    public bool IsAtFullLength => Run == PomodoroRun.Idle;

    /// <summary>Arranca la fase quieta. Con otro estado no hace nada.</summary>
    public PomodoroState Start(DateTimeOffset now) =>
        Run == PomodoroRun.Idle ? this with { Run = PomodoroRun.Running, EndsAt = now + Stored } : this;

    /// <summary>Pausa y guarda lo que queda.</summary>
    public PomodoroState Pause(DateTimeOffset now) =>
        Run == PomodoroRun.Running ? this with { Run = PomodoroRun.Paused, Stored = Remaining(now), EndsAt = null } : this;

    /// <summary>Reanuda desde lo que quedaba.</summary>
    public PomodoroState Resume(DateTimeOffset now) =>
        Run == PomodoroRun.Paused ? this with { Run = PomodoroRun.Running, EndsAt = now + Stored } : this;

    /// <summary>La fase actual vuelve a estar completa y quieta.</summary>
    public PomodoroState Reset() => this with { Run = PomodoroRun.Idle, EndsAt = null, Stored = PhaseLength };

    /// <summary>Salta a la fase siguiente, quieta.</summary>
    public PomodoroState Skip() => Advance();

    /// <summary>Si corre y ya pasó el final, pasa a la fase siguiente quieta (sin arrancarla) e informa que terminó una.</summary>
    public PomodoroTickResult Tick(DateTimeOffset now) =>
        Run == PomodoroRun.Running && EndsAt is { } end && now >= end
            ? new PomodoroTickResult(Advance(), true, Phase)
            : new PomodoroTickResult(this, false, Phase);

    /// <summary>Cambia las duraciones: de inmediato solo si está quieto (la fase se refresca a su largo nuevo); si no, rigen desde la fase siguiente.</summary>
    public PomodoroState WithDurations(PomodoroDurations? durations)
    {
        durations = Clean(durations);
        if (durations == Durations) return this;
        PomodoroState next = this with { Durations = durations, Session = Math.Min(Session, durations.SessionsBeforeLong) };
        return Run == PomodoroRun.Idle ? next with { Stored = durations.Length(Phase) } : next;
    }

    /// <summary>
    /// Cuánto falta para que cambie el texto del reloj (el próximo segundo entero de lo que queda) o, si es antes, para el final; solo corriendo.
    /// Sin alinear (<paramref name="aligned"/> false): directo hasta el final. Siempre positivo.
    /// </summary>
    public TimeSpan NextTickDelay(DateTimeOffset now, bool aligned)
    {
        TimeSpan remaining = Remaining(now);
        TimeSpan delay = remaining;
        if (aligned)
        {
            double seconds = remaining.TotalSeconds;
            double toNext = seconds - (Math.Ceiling(seconds) - 1); // el texto muestra ceil(restante): cambia al bajar de cada entero
            if (toNext <= 0) toNext = 1;
            delay = TimeSpan.FromSeconds(Math.Min(toNext, seconds));
        }
        return delay + TimeSpan.FromMilliseconds(TickMarginMs);
    }

    private PomodoroState Advance()
    {
        (PomodoroPhase phase, int session) = Phase switch
        {
            PomodoroPhase.Focus => (Session >= Durations.SessionsBeforeLong ? PomodoroPhase.LongBreak : PomodoroPhase.ShortBreak, Session),
            PomodoroPhase.ShortBreak => (PomodoroPhase.Focus, Session + 1),
            _ => (PomodoroPhase.Focus, 1),
        };
        return this with { Phase = phase, Session = session, Run = PomodoroRun.Idle, EndsAt = null, Stored = Durations.Length(phase) };
    }

    private static PomodoroDurations Clean(PomodoroDurations? d) => d is null
        ? new PomodoroDurations()
        : new PomodoroDurations(Math.Max(1, d.FocusMin), Math.Max(1, d.ShortMin), Math.Max(1, d.LongMin), Math.Max(1, d.SessionsBeforeLong));
}

/// <summary>Opciones elegibles del Pomodoro (minutos y cantidad de sesiones) y sus defaults.</summary>
public static class PomodoroOptions
{
    public static IReadOnlyList<int> FocusChoices { get; } = [15, 20, 25, 30, 45, 50, 60];

    public static IReadOnlyList<int> ShortChoices { get; } = [3, 5, 10];

    public static IReadOnlyList<int> LongChoices { get; } = [10, 15, 20, 30];

    public static IReadOnlyList<int> SessionChoices { get; } = [2, 3, 4, 5, 6];

    /// <summary>El número del texto si es una de las opciones; si no, el default.</summary>
    public static int Parse(string? text, IReadOnlyList<int> choices, int fallback) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) && choices.Contains(n) ? n : fallback;

    public static string Value(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Textos del Pomodoro (puros).</summary>
public static class PomodoroText
{
    /// <summary>Segoe Fluent Icons: E916 Stopwatch (el glifo de la celda).</summary>
    public const string Glyph = "";

    /// <summary>Glifo del catálogo y del selector: E823 (Recent). E916 ya es el del Reloj y el catálogo exige glifos únicos.</summary>
    public const string CatalogGlyph = "";

    /// <summary>"mm:ss" redondeando hacia arriba a segundos enteros (24:59.4 se ve "25:00" hasta que baja de 24:59).</summary>
    public static string Clock(TimeSpan remaining)
    {
        long total = (long)Math.Ceiling(Math.Max(0, remaining.TotalSeconds));
        return $"{total / 60:00}:{total % 60:00}";
    }

    public static string PhaseName(PomodoroPhase phase, Lang lang) => phase switch
    {
        PomodoroPhase.Focus => lang == Lang.En ? "Focus" : "Enfoque",
        PomodoroPhase.ShortBreak => lang == Lang.En ? "Short break" : "Descanso corto",
        _ => lang == Lang.En ? "Long break" : "Descanso largo",
    };

    public static string SessionLabel(int session, int total, Lang lang) =>
        lang == Lang.En ? $"Session {session} of {total}" : $"Sesión {session} de {total}";

    /// <summary>"Pomodoro · Enfoque · quedan 24:59", "... · en pausa (24:59)" o "... · listo".</summary>
    public static string Tooltip(PomodoroState state, DateTimeOffset now, Lang lang)
    {
        bool en = lang == Lang.En;
        string head = $"Pomodoro · {PhaseName(state.Phase, lang)} · ";
        string clock = Clock(state.Remaining(now));
        return state.Run switch
        {
            PomodoroRun.Running => head + (en ? $"{clock} left" : $"quedan {clock}"),
            PomodoroRun.Paused => head + (en ? $"paused ({clock})" : $"en pausa ({clock})"),
            _ => head + (en ? "ready" : "listo"),
        };
    }

    public static string StartLabel(PomodoroRun run, Lang lang) => run switch
    {
        PomodoroRun.Running => lang == Lang.En ? "Pause" : "Pausar",
        PomodoroRun.Paused => lang == Lang.En ? "Resume" : "Reanudar",
        _ => lang == Lang.En ? "Start" : "Iniciar",
    };
}
