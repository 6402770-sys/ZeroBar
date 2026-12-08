using System.Globalization;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>De dónde sale una actualización pendiente (T17f).</summary>
public enum UpdateSourceKind { Windows, Winget, Scoop }

/// <summary>Cómo salió la comprobación de una fuente: bien, no está instalada (se omite sin avisar) o falló (se omite con una línea en el log).</summary>
public enum UpdateSourceState { Ok, NotInstalled, Failed }

/// <summary>
/// Una actualización pendiente. <paramref name="Id"/> identifica al paquete (id de winget, nombre en Scoop, título en Windows Update);
/// <paramref name="CurrentVersion"/>/<paramref name="NewVersion"/> las pone winget y Scoop; <paramref name="Kb"/> (sin "KB") y
/// <paramref name="SizeBytes"/> las pone Windows Update. <paramref name="Optional"/> = opcional (drivers de Windows Update): se lista aparte y no cuenta.
/// </summary>
public sealed record UpdateEntry(UpdateSourceKind Source, string Id, string Name, string? CurrentVersion = null, string? NewVersion = null, string? Kb = null, long? SizeBytes = null, bool Optional = false);

/// <summary>Lo que dio una fuente al comprobar.</summary>
public sealed record UpdateSourceResult(UpdateSourceKind Source, UpdateSourceState State, IReadOnlyList<UpdateEntry> Items)
{
    public static UpdateSourceResult Ok(UpdateSourceKind source, IReadOnlyList<UpdateEntry> items) => new(source, UpdateSourceState.Ok, items);

    public static UpdateSourceResult NotInstalled(UpdateSourceKind source) => new(source, UpdateSourceState.NotInstalled, []);

    public static UpdateSourceResult Failed(UpdateSourceKind source) => new(source, UpdateSourceState.Failed, []);
}

/// <summary>Lo que muestran el widget y el panel: el resultado de cada fuente, cuándo se comprobó y si hay una comprobación en curso. Solo en memoria.</summary>
public sealed record UpdatesSnapshot(IReadOnlyList<UpdateSourceResult> Sources, DateTimeOffset? CheckedAt, bool Checking)
{
    /// <summary>Antes de la primera comprobación.</summary>
    public static UpdatesSnapshot Empty { get; } = new([], null, false);

    /// <summary>Actualizaciones de software pendientes (Windows + winget + Scoop). Las opcionales no cuentan.</summary>
    public int Count => Sources.Sum(s => s.Items.Count(i => !i.Optional));

    /// <summary>Las de una fuente, sin contar las opcionales.</summary>
    public int CountOf(UpdateSourceKind source) => Sources.Where(s => s.Source == source).Sum(s => s.Items.Count(i => !i.Optional));

    /// <summary>Las opcionales (drivers de Windows Update): se listan aparte.</summary>
    public IReadOnlyList<UpdateEntry> OptionalItems => [.. Sources.SelectMany(s => s.Items).Where(i => i.Optional)];

    /// <summary>Las de software de una fuente (el orden en que las dio la fuente).</summary>
    public IReadOnlyList<UpdateEntry> SoftwareOf(UpdateSourceKind source) => [.. Sources.Where(s => s.Source == source).SelectMany(s => s.Items).Where(i => !i.Optional)];

    /// <summary>Hay al menos una fuente que respondió.</summary>
    public bool AnyOk => Sources.Any(s => s.State == UpdateSourceState.Ok);

    /// <summary>Se comprobó y ninguna fuente respondió (todas fallaron o no están): el glifo va atenuado.</summary>
    public bool ErrorOnly => CheckedAt is not null && !AnyOk;

    public bool AnyFailed => Sources.Any(s => s.State == UpdateSourceState.Failed);
}

/// <summary>Cuándo comprobar (T17f). Puro.</summary>
public static class UpdatesRefreshPolicy
{
    /// <summary>Cada cuánto se vuelve a comprobar (sin red: Windows Update con <c>Online=false</c>, winget y Scoop locales).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    /// <summary>La primera comprobación, desde que arrancó el servicio.</summary>
    public static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(2);

    /// <summary>Plazos por fuente (SPEC §Presupuesto): Windows Update 10 s sin red y 60 s en línea; winget 30 s; Scoop 10 s (solo lee archivos).</summary>
    public static readonly TimeSpan WindowsOffline = TimeSpan.FromSeconds(10), WindowsOnline = TimeSpan.FromSeconds(60), Winget = TimeSpan.FromSeconds(30), Scoop = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Espera hasta la próxima comprobación con una vista activa: sin ninguna previa, <see cref="FirstDelay"/> después de <paramref name="startedAt"/>;
    /// con una, <see cref="Interval"/> después de ella. Ya vencida = cero (se comprueba al activarse la vista). Nunca más que <see cref="Interval"/>
    /// (un reloj atrasado no deja la comprobación en el futuro).
    /// </summary>
    public static TimeSpan NextDelay(DateTimeOffset now, DateTimeOffset startedAt, DateTimeOffset? lastCheck)
    {
        DateTimeOffset due = lastCheck is { } last ? last + Interval : startedAt + FirstDelay;
        TimeSpan delay = due - now;
        if (delay < TimeSpan.Zero) return TimeSpan.Zero;
        return delay > Interval ? Interval : delay;
    }

    /// <summary>Plazo de Windows Update según si busca en línea.</summary>
    public static TimeSpan WindowsTimeout(bool online) => online ? WindowsOnline : WindowsOffline;
}

/// <summary>Qué terminal abrir y con qué argumentos (la acción "Actualizar todo" y la de cada fila de winget).</summary>
public sealed record TerminalLaunch(string FileName, string Arguments);

/// <summary>Comandos de actualización que se muestran en una terminal visible, y su armado para Windows Terminal, conhost o PowerShell (T17f). Puro.</summary>
public static class UpdateCommands
{
    public const string WindowsUpdateUri = "ms-settings:windowsupdate";

    public const string WingetUpgradeAll = "winget upgrade --all --include-unknown";

    public const string ScoopUpgradeAll = "scoop update; scoop update *";

    /// <summary>Título de la pestaña de Windows Terminal.</summary>
    public const string TabTitle = "ZeroBar";

    /// <summary>Ids de paquetes que, si se actualizan dentro de Windows Terminal, lo cierran a mitad (el terminal mismo) o cortan a winget (App Installer).</summary>
    private static readonly string[] OwnConsoleIds = ["Microsoft.WindowsTerminal", "Microsoft.WindowsTerminal.Preview", "Microsoft.AppInstaller"];

    /// <summary>
    /// ¿Se puede pasar el id a una línea de comandos? Solo letras, dígitos, espacios y <c>. _ - + \ / ( ) [ ] { } , # @ : =</c>
    /// (los ids de winget y los de Programas y características, como <c>ARP\Machine\X64\Steam App 431960</c>). Cualquier otra cosa
    /// (comillas, <c>&amp; | &lt; &gt; ^ %</c>, controles) la rechaza: el id sale de la salida de winget y no se confía en él para armar un comando.
    /// </summary>
    public static bool IsSafeWingetId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 200 || id != id.Trim()) return false;
        foreach (char c in id)
        {
            if (char.IsLetterOrDigit(c) || c is ' ' or '.' or '_' or '-' or '+' or '\\' or '/' or '(' or ')' or '[' or ']' or '{' or '}' or ',' or '#' or '@' or ':' or '=') continue;
            return false;
        }
        return true;
    }

    /// <summary>El comando de una fila de winget, o null si el id no es seguro.</summary>
    public static string? WingetUpgradeOne(string id) => IsSafeWingetId(id) ? $"winget upgrade --id \"{id}\" --exact" : null;

    /// <summary>¿Alguno de los ids obliga a una consola propia (conhost) en vez de una pestaña de Windows Terminal?</summary>
    public static bool NeedsOwnConsole(IEnumerable<string> ids) => ids.Any(id => OwnConsoleIds.Contains(id, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Arma el lanzamiento de un comando de <c>cmd</c> (winget) en una terminal visible que queda abierta: con Windows Terminal una pestaña
    /// (<c>wt.exe new-tab</c>); sin él <c>cmd.exe /k</c>; con <paramref name="ownConsole"/> <c>conhost.exe cmd.exe /k</c> (consola clásica).
    /// </summary>
    public static TerminalLaunch Cmd(string command, bool windowsTerminal, bool ownConsole = false)
    {
        if (ownConsole) return new TerminalLaunch("conhost.exe", $"cmd.exe /k {command}");
        return windowsTerminal
            ? new TerminalLaunch("wt.exe", $"new-tab --title {TabTitle} cmd /k {command}")
            : new TerminalLaunch("cmd.exe", $"/k {command}");
    }

    /// <summary>
    /// Igual para PowerShell 5.1 (<c>-NoExit -Command</c>), que es lo que usa Scoop. Windows Terminal separa sus propios comandos con <c>;</c>,
    /// así que los de <paramref name="command"/> se escapan como <c>\;</c> cuando va en una pestaña.
    /// </summary>
    public static TerminalLaunch PowerShell(string command, bool windowsTerminal) => windowsTerminal
        ? new TerminalLaunch("wt.exe", $"new-tab --title {TabTitle} powershell -NoExit -Command \"{command.Replace(";", "\\;")}\"")
        : new TerminalLaunch("powershell.exe", $"-NoExit -Command \"{command}\"");
}

/// <summary>Textos y formatos del widget y el panel "Actualizaciones" (T17f). Todo puro.</summary>
public static class UpdatesText
{
    /// <summary>Segoe Fluent Icons: E895 Sync (catálogo y celda).</summary>
    public const string CatalogGlyph = "\uE895";

    /// <summary>Tope del número de la celda ("99+").</summary>
    public const int MaxShown = 99;

    /// <summary>Número de la celda: vacío en 0 o sin datos.</summary>
    public static string CountText(UpdatesSnapshot snapshot)
    {
        int count = snapshot.Count;
        if (count <= 0) return "";
        return count > MaxShown ? MaxShown + "+" : count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Solo error (ninguna fuente respondió): el glifo va a media opacidad.</summary>
    public static bool IsDimmed(UpdatesSnapshot snapshot) => snapshot.ErrorOnly;

    /// <summary>Nombre corto de la fuente para el tooltip: "Windows", "winget", "Scoop".</summary>
    public static string ShortName(UpdateSourceKind source) => source switch
    {
        UpdateSourceKind.Windows => "Windows",
        UpdateSourceKind.Winget => "winget",
        _ => "Scoop",
    };

    /// <summary>Título de la sección del panel: "Windows Update", "winget", "Scoop".</summary>
    public static string SectionTitle(UpdateSourceKind source) => source == UpdateSourceKind.Windows ? "Windows Update" : ShortName(source);

    /// <summary>"5 actualizaciones: Windows 1 · winget 4"; "Todo al día" (con "· 1 opcional" si las hay); sin datos, el motivo.</summary>
    public static string Tooltip(UpdatesSnapshot snapshot, Lang lang)
    {
        bool en = lang == Lang.En;
        if (snapshot.CheckedAt is null) return snapshot.Checking ? (en ? "Checking for updates…" : "Buscando actualizaciones…") : Title(lang);
        if (!snapshot.AnyOk)
            return snapshot.AnyFailed
                ? (en ? "Couldn't check for updates" : "No se pudieron comprobar las actualizaciones")
                : (en ? "No update sources available" : "No hay fuentes de actualizaciones disponibles");
        int count = snapshot.Count;
        int optional = snapshot.OptionalItems.Count;
        if (count == 0)
        {
            string ok = en ? "Everything is up to date" : "Todo al día";
            if (optional == 0) return ok;
            return en ? $"{ok} · {optional} optional" : $"{ok} · {optional} {(optional == 1 ? "opcional" : "opcionales")}";
        }
        string parts = string.Join(" · ", new[] { UpdateSourceKind.Windows, UpdateSourceKind.Winget, UpdateSourceKind.Scoop }
            .Select(k => (Kind: k, N: snapshot.CountOf(k))).Where(p => p.N > 0).Select(p => $"{ShortName(p.Kind)} {p.N}"));
        string head = en ? (count == 1 ? "1 update" : $"{count} updates") : (count == 1 ? "1 actualización" : $"{count} actualizaciones");
        return $"{head}: {parts}";
    }

    public static string Title(Lang lang) => lang == Lang.En ? "Updates" : "Actualizaciones";

    /// <summary>"Comprobado 14:05" / "Checked 2:05 PM"; sin comprobar, "Sin comprobar".</summary>
    public static string CheckedText(DateTimeOffset? at, Lang lang)
    {
        if (at is not { } time) return lang == Lang.En ? "Not checked yet" : "Sin comprobar";
        return lang == Lang.En
            ? "Checked " + time.ToString("h:mm tt", CultureInfo.GetCultureInfo("en-US"))
            : "Comprobado " + time.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public static string UpToDate(Lang lang) => lang == Lang.En ? "Everything is up to date" : "Todo al día";

    public static string OptionalTitle(Lang lang) => lang == Lang.En ? "Optional" : "Opcionales";

    public static string CheckNow(Lang lang) => lang == Lang.En ? "Check now" : "Buscar ahora";

    public static string CheckingNow(Lang lang) => lang == Lang.En ? "Checking…" : "Buscando…";

    /// <summary>El texto del botón de la acción de una fuente: "Abrir Windows Update" / "Actualizar todo".</summary>
    public static string ActionLabel(UpdateSourceKind source, Lang lang) => source == UpdateSourceKind.Windows
        ? (lang == Lang.En ? "Open Windows Update" : "Abrir Windows Update")
        : (lang == Lang.En ? "Update all" : "Actualizar todo");

    /// <summary>
    /// La línea gris de una fila: "1.2 → 1.3" (winget, Scoop) o "KB5001 · 120 MB" (Windows Update). Con solo la versión nueva, "→ 1.3".
    /// Vacía si no hay nada que decir.
    /// </summary>
    public static string ItemDetail(UpdateEntry entry, Lang lang)
    {
        if (!string.IsNullOrWhiteSpace(entry.NewVersion))
            return string.IsNullOrWhiteSpace(entry.CurrentVersion) ? "→ " + entry.NewVersion : $"{entry.CurrentVersion} → {entry.NewVersion}";
        var parts = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(entry.Kb)) parts.Add("KB" + entry.Kb.Trim());
        if (entry.SizeBytes is > 0 and { } size) parts.Add(ByteFormat.Size((ulong)size, lang));
        return string.Join(" · ", parts);
    }
}
