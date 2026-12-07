using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Un destino del monitor de servidores: una URL (se pide por HTTP) o un nombre de host o IP (se hace ping).</summary>
/// <param name="Input">La línea normalizada tal como se guarda.</param>
/// <param name="Name">Cómo se muestra: host (con puerto no estándar y ruta) sin el esquema.</param>
/// <param name="Url">La dirección absoluta si es una URL http o https; null si es un host.</param>
public sealed record ServerTarget(string Input, string Name, Uri? Url)
{
    public bool IsUrl => Url is not null;

    public bool IsHttps => Url?.Scheme == Uri.UriSchemeHttps;

    /// <summary>El nombre de host o la IP que se consulta.</summary>
    public string Host => Url?.Host ?? Input;
}

/// <summary>Resultado de leer la lista de destinos: los válidos, las líneas descartadas y cuántos válidos sobraron del máximo.</summary>
public sealed record ServerParseResult(IReadOnlyList<ServerTarget> Targets, IReadOnlyList<string> Skipped, int Overflow)
{
    /// <summary>La lista normalizada para guardar (una línea por destino).</summary>
    public string Normalized => string.Join('\n', Targets.Select(t => t.Input));
}

/// <summary>Estado de un destino tras comprobarlo.</summary>
public enum ServerState { Unknown, Up, Down }

/// <summary>Por qué un destino está caído.</summary>
public enum ServerFailure { None, NoResponse, Http, Certificate }

/// <summary>Resultado de comprobar un destino. <paramref name="CertExpires"/> solo para https cuando se pudo ver el certificado.</summary>
public sealed record ServerCheck(ServerState State, int? LatencyMs = null, ServerFailure Failure = ServerFailure.None, int HttpStatus = 0, DateTimeOffset? CertExpires = null)
{
    public static ServerCheck Unchecked { get; } = new(ServerState.Unknown);
}

/// <summary>Lo que muestran el widget y el panel: destinos, su último resultado, cuándo y si hay una comprobación en curso.</summary>
public sealed record ServerSnapshot(IReadOnlyList<ServerTarget> Targets, IReadOnlyList<ServerCheck> Checks, DateTimeOffset? CheckedAt, bool Checking)
{
    public static ServerSnapshot For(IReadOnlyList<ServerTarget> targets) => new(targets, [.. targets.Select(_ => ServerCheck.Unchecked)], null, false);

    public int Total => Targets.Count;

    public int Up => Checks.Count(c => c.State == ServerState.Up);

    public int Down => Checks.Count(c => c.State == ServerState.Down);
}

/// <summary>Lectura de la lista de destinos y textos del widget "Monitor de servidores" (T17e). Todo puro.</summary>
public static partial class ServerMonitorText
{
    /// <summary>Segoe Fluent Icons: E968 NetworkTower (catálogo y celda sin destinos).</summary>
    public const string CatalogGlyph = "";

    public const string HostsKey = "hosts", IntervalKey = "interval";

    public const int MaxTargets = 10, MaxHosts = 2048;

    /// <summary>Espera máxima por destino.</summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Intervalos elegibles, en segundos: 30 s, 1 min, 5 min, 15 min.</summary>
    public static IReadOnlyList<int> Intervals { get; } = [30, 60, 300, 900];

    public const int DefaultInterval = 60;

    /// <summary>Días de margen: con 14 o menos para vencer el certificado se pinta como crítico.</summary>
    public const int CertWarnDays = 14;

    public static int ParseInterval(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int s) && Intervals.Contains(s) ? s : DefaultInterval;

    public static string IntervalLabel(int seconds) => seconds < 3600 && seconds >= 60 ? $"{seconds / 60} min" : $"{seconds} s";

    public static string EmptyTip(Lang lang) =>
        lang == Lang.En ? "Add servers in Settings → Widgets" : "Agregá servidores en Configuración → Widgets";

    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9_.-]{0,251}[A-Za-z0-9])?$")]
    private static partial Regex HostName();

    // ---- Lista de destinos ----

    /// <summary>
    /// Lee un destino por línea: URL <c>http://</c> o <c>https://</c>, o un nombre de host o IP. Las líneas vacías se ignoran, las inválidas van a
    /// <see cref="ServerParseResult.Skipped"/>, los repetidos se juntan y pasados <see cref="MaxTargets"/> válidos el resto se cuenta en <see cref="ServerParseResult.Overflow"/>.
    /// </summary>
    public static ServerParseResult Parse(string? text)
    {
        var targets = new List<ServerTarget>();
        var skipped = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int overflow = 0;
        foreach (string raw in (text ?? "").Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (ParseLine(line) is not { } target)
            {
                skipped.Add(line);
                continue;
            }
            string key = target.Url?.AbsoluteUri.TrimEnd('/') ?? target.Host;
            if (!seen.Add(key)) continue;
            if (targets.Count >= MaxTargets) overflow++;
            else targets.Add(target);
        }
        return new ServerParseResult(targets, skipped, overflow);
    }

    private static ServerTarget? ParseLine(string line)
    {
        if (line.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || line.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(line, UriKind.Absolute, out Uri? uri) || uri.Host.Length == 0 || line.Any(char.IsWhiteSpace)) return null;
            string name = uri.Authority + (uri.PathAndQuery == "/" ? "" : uri.PathAndQuery.TrimEnd('/'));
            return new ServerTarget(line, name, uri);
        }
        if (line.Any(char.IsWhiteSpace)) return null;
        if (IPAddress.TryParse(line, out _) || HostName().IsMatch(line)) return new ServerTarget(line, line, null);
        return null;
    }

    // ---- Textos ----

    /// <summary>"3/3" (arriba/total); sin comprobar todavía "–/3".</summary>
    public static string CountText(ServerSnapshot s) => s.CheckedAt is null ? $"–/{s.Total}" : $"{s.Up}/{s.Total}";

    /// <summary>"3 de 3 en línea" / "3 of 3 up", y con caídos "Caídos: a, b" / "Down: a, b" en otra línea.</summary>
    public static string Tooltip(ServerSnapshot s, Lang lang)
    {
        if (s.CheckedAt is null) return lang == Lang.En ? "Checking…" : "Comprobando…";
        string head = lang == Lang.En ? $"{s.Up} of {s.Total} up" : $"{s.Up} de {s.Total} en línea";
        string[] down = [.. s.Targets.Where((_, i) => s.Checks[i].State == ServerState.Down).Select(t => t.Name)];
        return down.Length == 0 ? head : head + "\n" + (lang == Lang.En ? "Down: " : "Caídos: ") + string.Join(", ", down);
    }

    /// <summary>A la derecha de la fila: "42 ms" si está arriba, el motivo si está caído, vacío si no se comprobó.</summary>
    public static string Detail(ServerCheck check, Lang lang) => check.State switch
    {
        ServerState.Up => check.LatencyMs is { } ms ? $"{ms} ms" : "",
        ServerState.Down => check.Failure switch
        {
            ServerFailure.Http => $"HTTP {check.HttpStatus}",
            ServerFailure.Certificate => lang == Lang.En ? "Invalid certificate" : "Certificado inválido",
            _ => lang == Lang.En ? "No response" : "Sin respuesta",
        },
        _ => "",
    };

    /// <summary>"Certificado: vence en 23 días" / "…vence hoy" / "…venció"; null si no hay fecha.</summary>
    public static string? CertLine(DateTimeOffset? expires, DateTimeOffset now, Lang lang)
    {
        if (expires is not { } end) return null;
        if (end <= now) return lang == Lang.En ? "Certificate: expired" : "Certificado: venció";
        int days = (int)Math.Floor((end - now).TotalDays);
        if (days == 0) return lang == Lang.En ? "Certificate: expires today" : "Certificado: vence hoy";
        return lang == Lang.En
            ? $"Certificate: expires in {days} {(days == 1 ? "day" : "days")}"
            : $"Certificado: vence en {days} {(days == 1 ? "día" : "días")}";
    }

    /// <summary>¿El certificado venció o vence en <see cref="CertWarnDays"/> días o menos?</summary>
    public static bool CertCritical(DateTimeOffset? expires, DateTimeOffset now) =>
        expires is { } end && end - now <= TimeSpan.FromDays(CertWarnDays);

    /// <summary>"Comprobado 14:05" / "Checked 2:05 PM"; sin comprobar, "Comprobando…" / "Checking…".</summary>
    public static string CheckedText(DateTimeOffset? at, Lang lang)
    {
        if (at is not { } time) return lang == Lang.En ? "Checking…" : "Comprobando…";
        return lang == Lang.En
            ? "Checked " + time.ToString("h:mm tt", CultureInfo.GetCultureInfo("en-US"))
            : "Comprobado " + time.ToString("HH:mm", CultureInfo.InvariantCulture);
    }
}
