namespace ZeroBar.Core.Tasks;

/// <summary>
/// Identidad de una app para agrupar ventanas y emparejarlas con las fijadas, como la barra de Windows: por AUMID (AppUserModelID)
/// si las dos partes lo tienen; si no, por ruta del ejecutable. Puro: las rutas se comparan normalizadas, sin tocar el disco.
/// </summary>
public static class AppIdentity
{
    /// <summary>AUMID del Explorador de archivos: lo trae su acceso directo, pero sus ventanas no lo exponen.</summary>
    public const string ExplorerAumid = "Microsoft.Windows.Explorer";

    public static bool IsShortcut(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.Trim().Trim('"').EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ruta comparable: sin comillas ni espacios, variables de entorno expandidas, barras de Windows y minúsculas.</summary>
    public static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        string p = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')).Replace('/', '\\');
        return p.ToLowerInvariant();
    }

    /// <summary>Ruta que identifica a la app: la normalizada, sin la carpeta de la versión (<see cref="VersionedExe"/>).</summary>
    public static string ExeKey(string? path) => VersionedExe.LauncherOf(NormalizePath(path));

    /// <summary>
    /// AUMID efectivo: el explícito o, para el Explorador (<c>…\windows\explorer.exe</c>), el suyo conocido. Vacío si no tiene.
    /// </summary>
    public static string EffectiveAumid(string? aumid, string? exePath)
    {
        if (!string.IsNullOrWhiteSpace(aumid)) return aumid.Trim();
        string exe = NormalizePath(exePath);
        return exe.EndsWith(@"\windows\explorer.exe", StringComparison.Ordinal) ? ExplorerAumid : "";
    }

    /// <summary>Clave de agrupado de una ventana: AUMID efectivo, si no el exe, si no la ventana sola.</summary>
    public static string KeyOf(TaskWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        string aumid = EffectiveAumid(window.AppUserModelId, window.ExePath);
        if (aumid.Length > 0) return "aumid:" + aumid.ToLowerInvariant();
        string exe = ExeKey(window.ExePath);
        return exe.Length > 0 ? "exe:" + exe : "hwnd:" + window.Handle;
    }

    /// <summary>Clave del botón de una fijada (misma forma que la de una ventana de esa app).</summary>
    public static string KeyOf(ResolvedPin pin)
    {
        ArgumentNullException.ThrowIfNull(pin);
        string aumid = EffectiveAumid(pin.AppUserModelId, pin.TargetPath);
        if (aumid.Length > 0) return "aumid:" + aumid.ToLowerInvariant();
        string target = ExeKey(pin.TargetPath);
        if (target.Length > 0) return "exe:" + target;
        return "pin:" + NormalizePath(pin.App.Path) + "|" + pin.App.Name.ToLowerInvariant();
    }

    /// <summary>
    /// La ventana es de la app fijada: si las dos tienen AUMID efectivo, solo cuenta el AUMID (dos perfiles de un mismo exe son apps
    /// distintas); si no, el exe de la ventana tiene que ser el destino de la fijada.
    /// </summary>
    public static bool Matches(ResolvedPin pin, TaskWindow window)
    {
        ArgumentNullException.ThrowIfNull(pin);
        ArgumentNullException.ThrowIfNull(window);
        string pa = EffectiveAumid(pin.AppUserModelId, pin.TargetPath), wa = EffectiveAumid(window.AppUserModelId, window.ExePath);
        if (pa.Length > 0 && wa.Length > 0) return string.Equals(pa, wa, StringComparison.OrdinalIgnoreCase);
        return SameExe(pin, window);
    }

    /// <summary>
    /// La ventana es de otro perfil del navegador fijado (o de su selector de perfiles) y la fijada es el ejecutable sin argumentos: esa
    /// fijada abre el navegador, no un perfil, así que también le tocan las ventanas que ninguna fijada reclamó por
    /// <see cref="Matches"/>. Un acceso directo no cuenta: puede ser de un perfil puntual.
    /// </summary>
    public static bool MatchesOtherProfile(ResolvedPin pin, TaskWindow window)
    {
        ArgumentNullException.ThrowIfNull(pin);
        ArgumentNullException.ThrowIfNull(window);
        return !IsShortcut(pin.App.Path) && string.IsNullOrWhiteSpace(pin.App.Arguments) && SameExe(pin, window)
            && BrowserProfile.SameApp(pin.AppUserModelId, window.AppUserModelId);
    }

    private static bool SameExe(ResolvedPin pin, TaskWindow window)
    {
        string target = ExeKey(pin.TargetPath);
        return target.Length > 0 && target == ExeKey(window.ExePath);
    }
}
