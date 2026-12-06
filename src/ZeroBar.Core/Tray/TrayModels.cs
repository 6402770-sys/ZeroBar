namespace ZeroBar.Core.Tray;

/// <summary>
/// Una entrada de <c>HKCU\Control Panel\NotifyIconSettings\&lt;subclave&gt;</c> (Windows 11): lo que Configuración → Barra de tareas →
/// "Otros íconos de la bandeja" guarda por ícono. <see cref="ExecutablePath"/> viene tal cual (puede empezar con un GUID de carpeta
/// conocida, p. ej. <c>{6D809377-6AF0-444B-8957-A3773F02200E}\app\app.exe</c>); <see cref="IconGuid"/> es <see cref="Guid.Empty"/> si
/// la app registró el ícono por <c>uID</c> y no por GUID.
/// </summary>
public sealed record NotifyIconSetting(Guid IconGuid, string ExecutablePath, bool IsPromoted);

/// <summary>Medidas del widget de bandeja (SPEC §Diseño → Bandeja). Alto de las celdas de la barra: <c>WidgetContext.CellHeight</c>.</summary>
public static class TrayMetrics
{
    /// <summary>Ancho de la celda de un ícono en la barra.</summary>
    public const double Cell = 32;

    /// <summary>Ancho del botón chevron del desplegable.</summary>
    public const double Chevron = 24;

    /// <summary>Lado de la celda de un ícono dentro del desplegable.</summary>
    public const double PopupCell = 40;

    /// <summary>Columnas máximas del desplegable.</summary>
    public const int PopupColumns = 5;

    /// <summary>Lado del ícono dibujado.</summary>
    public const double Icon = 16;

    /// <summary>Relleno (4 + 4) y borde (1 + 1) del marco del desplegable.</summary>
    public const double PopupFrame = 10;

    /// <summary>Ancho natural del widget: el chevron (si hay desplegable) y una celda por ícono promovido.</summary>
    public static double ViewWidth(int promoted, bool hasOverflow) =>
        (hasOverflow ? Chevron : 0) + Math.Max(0, promoted) * Cell;

    /// <summary>Columnas que ocupa el desplegable con <paramref name="count"/> íconos.</summary>
    public static int PopupColumnsFor(int count) => Math.Clamp(count, 0, PopupColumns);

    /// <summary>Ancho del desplegable con <paramref name="count"/> íconos (celdas + marco).</summary>
    public static double PopupWidth(int count) => PopupColumnsFor(count) * PopupCell + PopupFrame;
}

/// <summary>Qué íconos de bandeja no muestra ZeroBar: los de volumen, red y energía (los reemplazan sus widgets) y los ocultos.</summary>
public static class TrayFilter
{
    // Fuente: ManagedShell.WindowsTray.NotificationArea.VOLUME_GUID / NETWORK_GUID / POWER_GUID (ManagedShell 0.0.379), los GUID de los
    // íconos del sistema de Windows 11.
    public static readonly Guid Volume = new("7820ae73-23e3-4229-82c1-e41cb67d5b9c");
    public static readonly Guid Network = new("7820ae74-23e3-4229-82c1-e41cb67d5b9c");
    public static readonly Guid Power = new("7820ae75-23e3-4229-82c1-e41cb67d5b9c");

    public static bool IsReplacedBySystemWidget(Guid iconGuid) => iconGuid == Volume || iconGuid == Network || iconGuid == Power;

    /// <summary>true si el ícono se muestra en ZeroBar (en la barra o en el desplegable).</summary>
    public static bool ShouldShow(bool isHidden, Guid iconGuid) => !isHidden && !IsReplacedBySystemWidget(iconGuid);
}

/// <summary>Normalización de rutas de ejecutables para emparejar los íconos de la bandeja con el registro.</summary>
public static class TrayPaths
{
    /// <summary>
    /// Ruta absoluta y normalizada: resuelve un prefijo <c>{GUID de carpeta conocida}</c> con <paramref name="knownFolder"/> (devuelve la
    /// carpeta o null si no la conoce; en ese caso la ruta queda tal cual), quita comillas y el prefijo <c>\\?\</c>, unifica separadores
    /// y resuelve <c>.</c>/<c>..</c>, y saca la barra final. Conserva las mayúsculas: compararlas con <see cref="Same"/>. "" si no hay ruta.
    /// </summary>
    public static string Normalize(string? path, Func<Guid, string?> knownFolder)
    {
        ArgumentNullException.ThrowIfNull(knownFolder);
        string text = (path ?? "").Trim().Trim('"').Trim();
        if (text.Length == 0) return "";

        if (text[0] == '{')
        {
            int close = text.IndexOf('}');
            if (close > 1 && Guid.TryParse(text.AsSpan(0, close + 1), out Guid folderId) && knownFolder(folderId) is { Length: > 0 } folder)
                text = folder.TrimEnd('\\', '/') + text[(close + 1)..];
        }

        if (text.StartsWith(@"\\?\", StringComparison.Ordinal)) text = text[4..];
        text = text.Replace('/', '\\');
        try { if (Path.IsPathRooted(text)) text = Path.GetFullPath(text); }
        catch (ArgumentException) { }
        catch (NotSupportedException) { }
        catch (PathTooLongException) { }

        string root = Path.GetPathRoot(text) ?? "";
        return text.Length > root.Length ? text.TrimEnd('\\') : text;
    }

    /// <summary>Mismas rutas ya normalizadas, sin distinguir mayúsculas. Una ruta vacía no es igual a nada.</summary>
    public static bool Same(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Los íconos que Windows tiene "promovidos" a la barra (los que se ven sin abrir el desplegable). Se arma con las entradas del
/// registro y empareja cada ícono vivo: por GUID si el ícono y la entrada traen uno, y si no por la ruta de su ejecutable.
/// </summary>
public sealed class PromotedIcons
{
    public static readonly PromotedIcons None = new([]);

    private readonly (Guid Guid, string Path)[] _entries;

    private PromotedIcons((Guid, string)[] entries) => _entries = entries;

    /// <summary>Las entradas promovidas, con la ruta normalizada con <paramref name="knownFolder"/> (ver <see cref="TrayPaths.Normalize"/>).</summary>
    public static PromotedIcons From(IEnumerable<NotifyIconSetting> settings, Func<Guid, string?> knownFolder)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(knownFolder);
        var entries = new List<(Guid, string)>();
        foreach (NotifyIconSetting s in settings)
        {
            if (!s.IsPromoted) continue;
            string path = TrayPaths.Normalize(s.ExecutablePath, knownFolder);
            if (s.IconGuid == Guid.Empty && path.Length == 0) continue; // sin con qué emparejar
            entries.Add((s.IconGuid, path));
        }
        return new PromotedIcons([.. entries]);
    }

    public int Count => _entries.Length;

    /// <summary>
    /// ¿Está promovido el ícono? Con una entrada: si el ícono y la entrada traen GUID, mandan los GUID (la ruta se ignora); si alguno no
    /// lo trae, manda la ruta del ejecutable (<paramref name="iconPath"/> es la del proceso, sin carpetas conocidas; sin distinguir
    /// mayúsculas). Sin ninguna entrada que empareje, no está promovido.
    /// </summary>
    public bool IsPromoted(Guid iconGuid, string? iconPath)
    {
        string path = TrayPaths.Normalize(iconPath, static _ => null);
        foreach (var (guid, entryPath) in _entries)
        {
            bool matches = iconGuid != Guid.Empty && guid != Guid.Empty ? iconGuid == guid : TrayPaths.Same(path, entryPath);
            if (matches) return true;
        }
        return false;
    }

    /// <summary>Mismas entradas (para no avisar de un cambio del registro que no cambió nada).</summary>
    public bool SameAs(PromotedIcons other) =>
        _entries.Length == other._entries.Length
        && _entries.Zip(other._entries).All(p => p.First.Guid == p.Second.Guid && string.Equals(p.First.Path, p.Second.Path, StringComparison.OrdinalIgnoreCase));
}
