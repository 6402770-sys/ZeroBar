using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Una sesión de multimedia disponible: id de la app (AUMID) y su nombre para mostrar.</summary>
public sealed record MediaSource(string AppId, string AppName);

/// <summary>
/// Lo que suena ahora (T10a): la sesión elegida de las de multimedia del sistema. <see cref="HasSession"/> false = no hay nada (el
/// widget se colapsa). La línea de tiempo es la última que reportó la app (<see cref="Position"/> a la hora <see cref="LastUpdated"/>):
/// la posición de ahora sale de <see cref="MediaTimeline.CurrentPosition"/>. <see cref="ArtVersion"/> sube cuando pudo cambiar la
/// miniatura (otra sesión o nuevas propiedades): la imagen no viaja acá, se pide aparte. La igualdad compara también la lista de
/// <see cref="Sources"/> (los registros comparan las listas por referencia).
/// </summary>
public sealed record MediaSnapshot(
    bool HasSession,
    string Title,
    string Artist,
    string Album,
    string AppName,
    string AppId,
    bool IsPlaying,
    bool CanPlayPause,
    bool CanNext,
    bool CanPrevious,
    bool CanSeek,
    TimeSpan Start,
    TimeSpan End,
    TimeSpan Position,
    DateTimeOffset LastUpdated,
    double PlaybackRate,
    int ArtVersion,
    IReadOnlyList<MediaSource> Sources)
{
    /// <summary>Sin sesión.</summary>
    public static readonly MediaSnapshot None = new(false, "", "", "", "", "", false, false, false, false, false,
        TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, default, 1, 0, []);

    /// <summary>Hay una línea de tiempo que mostrar (la duración es mayor que cero).</summary>
    public bool HasTimeline => HasSession && End > Start;

    public bool Equals(MediaSnapshot? other) =>
        other is not null
        && HasSession == other.HasSession && IsPlaying == other.IsPlaying
        && CanPlayPause == other.CanPlayPause && CanNext == other.CanNext && CanPrevious == other.CanPrevious && CanSeek == other.CanSeek
        && Title == other.Title && Artist == other.Artist && Album == other.Album && AppName == other.AppName && AppId == other.AppId
        && Start == other.Start && End == other.End && Position == other.Position && LastUpdated == other.LastUpdated
        && PlaybackRate.Equals(other.PlaybackRate) && ArtVersion == other.ArtVersion
        && Sources.SequenceEqual(other.Sources);

    public override int GetHashCode() => HashCode.Combine(HasSession, IsPlaying, Title, Artist, AppId, Position, ArtVersion, Sources.Count);
}

/// <summary>Posición de reproducción y su texto (puro).</summary>
public static class MediaTimeline
{
    /// <summary>Fechas anteriores a esta no son una hora real (las apps que no reportan dejan el valor por defecto): no se extrapola.</summary>
    private static readonly DateTimeOffset MinRealUpdate = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// La posición ahora: la reportada más lo que pasó desde <see cref="MediaSnapshot.LastUpdated"/> por la velocidad, solo si está
    /// reproduciendo; acotada a [Start, End] (sin tope superior si la duración es cero).
    /// </summary>
    public static TimeSpan CurrentPosition(MediaSnapshot snapshot, DateTimeOffset now)
    {
        TimeSpan position = snapshot.Position;
        if (snapshot.IsPlaying && snapshot.LastUpdated >= MinRealUpdate)
        {
            TimeSpan elapsed = now - snapshot.LastUpdated;
            double rate = double.IsFinite(snapshot.PlaybackRate) && snapshot.PlaybackRate > 0 ? snapshot.PlaybackRate : 1;
            if (elapsed > TimeSpan.Zero) position += TimeSpan.FromTicks((long)(elapsed.Ticks * rate));
        }
        if (position < snapshot.Start) position = snapshot.Start;
        if (snapshot.End > snapshot.Start && position > snapshot.End) position = snapshot.End;
        return position;
    }

    /// <summary>"m:ss" o, con horas, "h:mm:ss" (segundos truncados; negativo = 0:00).</summary>
    public static string Format(TimeSpan time)
    {
        long total = time <= TimeSpan.Zero ? 0 : (long)time.TotalSeconds;
        long h = total / 3600, m = total % 3600 / 60, s = total % 60;
        return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
    }
}

/// <summary>
/// Alturas de las barras del visualizer de la barra (puro). Una barra por índice; cada una sigue una onda propia (frecuencia y fase
/// distintas) que modula el pico de audio, y se suaviza con ataque rápido y caída lenta. El estado son las alturas anteriores, que
/// pasa quien llama (testeable sin reloj).
/// </summary>
public static class Visualizer
{
    public const int Bars = 4;

    /// <summary>Altura mínima (0-1): en silencio las barras quedan quietas y bajas.</summary>
    public const double MinHeight = 0.15;

    /// <summary>Constantes de tiempo del suavizado (segundos): sube rápido, baja lento.</summary>
    public const double AttackSeconds = 0.04, ReleaseSeconds = 0.25;

    /// <summary>Por debajo de este pico (0-1) se considera silencio.</summary>
    public const float Silence = 0.01f;

    private static readonly double[] Hz = [2.3, 3.1, 1.7, 2.7];
    private static readonly double[] Phase = [0.0, 1.9, 3.7, 5.3];

    /// <summary>
    /// La altura a la que apunta la barra <paramref name="bar"/> con el pico <paramref name="peak"/> (0-1) en el instante
    /// <paramref name="seconds"/>: silencio = <see cref="MinHeight"/>; si no, entre el mínimo y el pico según su onda (0,35-1 del pico).
    /// </summary>
    public static double Target(float peak, double seconds, int bar)
    {
        if (float.IsNaN(peak) || peak <= Silence) return MinHeight;
        double level = Math.Pow(Math.Min(peak, 1f), 0.6); // el audio normal es bajo: se realza para que se note
        int i = Math.Clamp(bar, 0, Bars - 1);
        double wave = 0.5 + 0.5 * Math.Sin(2 * Math.PI * Hz[i] * seconds + Phase[i]);
        return MinHeight + (1 - MinHeight) * level * (0.35 + 0.65 * wave);
    }

    /// <summary>Un paso del suavizado: lleva <paramref name="current"/> hacia <paramref name="target"/> en <paramref name="deltaSeconds"/> (exponencial; ataque rápido, caída lenta).</summary>
    public static double Smooth(double current, double target, double deltaSeconds)
    {
        if (deltaSeconds <= 0) return current;
        double tau = target > current ? AttackSeconds : ReleaseSeconds;
        double next = current + (target - current) * (1 - Math.Exp(-deltaSeconds / tau));
        return Math.Clamp(next, MinHeight, 1);
    }

    /// <summary>Actualiza <paramref name="heights"/> (el estado anterior, <see cref="Bars"/> valores) con el pico y el instante de ahora.</summary>
    public static void Step(Span<double> heights, float peak, double seconds, double deltaSeconds)
    {
        for (int i = 0; i < heights.Length && i < Bars; i++)
            heights[i] = Smooth(heights[i], Target(peak, seconds, i), deltaSeconds);
    }
}

/// <summary>Textos del widget de multimedia y su panel (puros; el idioma se pasa explícito para poder probarlos).</summary>
public static class MediaText
{
    public static string Previous(Lang lang) => Pick(lang, "Anterior", "Previous");

    public static string Play(Lang lang) => Pick(lang, "Reproducir", "Play");

    public static string Pause(Lang lang) => Pick(lang, "Pausar", "Pause");

    public static string Next(Lang lang) => Pick(lang, "Siguiente", "Next");

    public static string Sources(Lang lang) => Pick(lang, "Fuentes", "Sources");

    public static string SourceCount(int count, Lang lang) => count + " " + (lang == Lang.En ? "sources" : "fuentes");

    public static string PlayingOn(string app, Lang lang) => Pick(lang, "Reproduciendo en ", "Playing on ") + app;

    /// <summary>El título, o el nombre de la app si la sesión no trae título.</summary>
    public static string DisplayTitle(MediaSnapshot snapshot) =>
        !string.IsNullOrWhiteSpace(snapshot.Title) ? snapshot.Title.Trim() : snapshot.AppName;

    /// <summary>"Artista · Álbum", omitiendo lo que falte; vacío si no hay ninguno.</summary>
    public static string ArtistAlbum(MediaSnapshot snapshot)
    {
        bool artist = !string.IsNullOrWhiteSpace(snapshot.Artist), album = !string.IsNullOrWhiteSpace(snapshot.Album);
        if (artist && album) return snapshot.Artist.Trim() + " · " + snapshot.Album.Trim();
        return artist ? snapshot.Artist.Trim() : album ? snapshot.Album.Trim() : "";
    }

    /// <summary>Tooltip del bloque de información: "Título — Artista" completo y, debajo, "Reproduciendo en {app}".</summary>
    public static string InfoTooltip(MediaSnapshot snapshot, Lang lang)
    {
        string text = DisplayTitle(snapshot);
        if (!string.IsNullOrWhiteSpace(snapshot.Artist)) text += " — " + snapshot.Artist.Trim();
        return string.IsNullOrWhiteSpace(snapshot.AppName) ? text : text + "\n" + PlayingOn(snapshot.AppName, lang);
    }

    /// <summary>
    /// Nombre legible a partir de un AUMID cuando el shell no lo resuelve: se queda con la app de "Paquete!App", quita "_hash" de
    /// familia, ".exe" y el prefijo de editor ("SpotifyAB.SpotifyMusic" → "SpotifyMusic"). Vacío si no hay nada.
    /// </summary>
    public static string CleanAppName(string? appUserModelId)
    {
        string text = (appUserModelId ?? "").Trim();
        if (text.Length == 0) return "";
        int bang = text.IndexOf('!');
        if (bang > 0) text = text[..bang];
        int slash = text.LastIndexOfAny(['\\', '/']);
        if (slash >= 0) text = text[(slash + 1)..];
        if (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) text = text[..^4];
        int underscore = text.IndexOf('_');
        if (underscore > 0) text = text[..underscore];
        int dot = text.LastIndexOf('.');
        if (dot >= 0 && dot < text.Length - 1) text = text[(dot + 1)..];
        return text;
    }

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
