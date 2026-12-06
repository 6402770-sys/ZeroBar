namespace ZeroBar.Core.Tasks;

/// <summary>
/// App fijada a la barra (se guarda en <c>settings.json</c>, <see cref="Settings.BarSettings.Pinned"/>). También sirve de "cómo
/// lanzar" una app. <see cref="Path"/> es un acceso directo (.lnk), un ejecutable o vacío (entonces se lanza por
/// <see cref="AppUserModelId"/> con <c>shell:AppsFolder</c>). Strings nunca null.
/// </summary>
public sealed record PinnedApp
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string AppUserModelId { get; set; } = "";
}

/// <summary>
/// Fijada con lo que dice el sistema de su destino: el AUMID y el ejecutable reales (de un .lnk los lee Platform). Se usa para
/// emparejarla con las ventanas abiertas.
/// </summary>
public sealed record ResolvedPin(PinnedApp App, string AppUserModelId, string TargetPath)
{
    /// <summary>Sin nada que resolver: el AUMID y el destino son los de la fijada (un .exe o solo AUMID).</summary>
    public static ResolvedPin Unresolved(PinnedApp app) =>
        new(app, app.AppUserModelId, AppIdentity.IsShortcut(app.Path) ? "" : app.Path);
}

/// <summary>Ventana abierta que va en la barra (la arma Platform desde ManagedShell). <see cref="Handle"/> es el HWND.</summary>
public sealed record TaskWindow(long Handle, string Title, string AppUserModelId, string ExePath, bool IsUwp)
{
    /// <summary>Es la ventana en primer plano.</summary>
    public bool IsActive { get; init; }

    public bool IsMinimized { get; init; }

    /// <summary>Tiene WS_MINIMIZEBOX: ventana "normal". Las que no (p. ej. el "Voice call" de WhatsApp) el clic primario las ignora.</summary>
    public bool CanMinimize { get; init; } = true;

    /// <summary>Pide atención (parpadea).</summary>
    public bool IsFlashing { get; init; }

    /// <summary>Orden de la última activación vista (mayor = más reciente; 0 = nunca se la vio activa).</summary>
    public long LastActivated { get; init; }

    /// <summary>Nombre de la app para el menú y el tooltip si no hay fijada (descripción del exe); puede estar vacío.</summary>
    public string AppName { get; init; } = "";
}

/// <summary>Un botón de la barra: una fijada (con o sin ventanas) o una app abierta sin fijar, con sus ventanas en orden de apertura.</summary>
/// <param name="Key">Identidad estable del botón (para reusar su vista entre cambios).</param>
/// <param name="PinIndex">Posición en la lista de fijadas, o -1 si no está fijada.</param>
public sealed record TaskButton(string Key, int PinIndex, ResolvedPin? Pin, IReadOnlyList<TaskWindow> Windows)
{
    public bool IsPinned => PinIndex >= 0;
    public bool IsRunning => Windows.Count > 0;
    public bool IsActive => Windows.Any(w => w.IsActive && !w.IsMinimized);

    /// <summary>Alguna ventana pide atención y la app no está en primer plano.</summary>
    public bool IsFlashing => !IsActive && Windows.Any(w => w.IsFlashing);

    /// <summary>Nombre de la app: el de la fijada, el del exe o el título de la primera ventana.</summary>
    public string Name =>
        Pin is { App.Name.Length: > 0 } p ? p.App.Name
        : Windows.FirstOrDefault(w => w.AppName.Length > 0)?.AppName
        ?? Windows.FirstOrDefault()?.Title
        ?? "";

    /// <summary>Tooltip: el título de la ventana si hay una sola; si no, el nombre de la app.</summary>
    public string ToolTip => Windows.Count == 1 && Windows[0].Title.Length > 0 ? Windows[0].Title : Name;
}

/// <summary>Píxeles de un ícono: BGRA premultiplicado de 32 bits, de arriba hacia abajo (Platform lo saca del shell; App lo dibuja).</summary>
public sealed record IconPixels(int Width, int Height, byte[] Bgra);
