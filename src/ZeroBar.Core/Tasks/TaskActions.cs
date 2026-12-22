namespace ZeroBar.Core.Tasks;

/// <summary>Qué clic recibió un botón.</summary>
public enum TaskClick { Primary, Middle, ShiftPrimary }

public enum TaskActionKind { None, Launch, Activate, Minimize, Preview }

/// <summary>Acción a ejecutar: lanzar <see cref="App"/> o activar/minimizar la ventana <see cref="Handle"/>.</summary>
public readonly record struct TaskAction(TaskActionKind Kind, long Handle = 0, PinnedApp? App = null)
{
    public static readonly TaskAction None = new(TaskActionKind.None);
}

/// <summary>Ítems del menú de clic derecho de un botón (SPEC §Diseño → Tareas).</summary>
public enum TaskMenuItem { OpenApp, Pin, Unpin, EndTask, CloseWindow, CloseAll }

/// <summary>
/// Mapeo de clics y del menú a acciones (SPEC §Diseño → Tareas), como Windows 11:
/// <list type="bullet">
/// <item>Clic: sin ventanas lanza la fijada; con una ventana la activa, o la minimiza si ya está en primer plano; con varias, si una
/// está en primer plano pasa a la siguiente del grupo (en ciclo, como Ctrl+clic: el MVP no tiene vistas previas), si no activa la
/// usada más recientemente.</item>
/// <item>Clic del medio o Mayús+clic: abre otra instancia.</item>
/// </list>
/// </summary>
public static class TaskActions
{
    /// <summary>
    /// La ventana está al frente: ManagedShell la marca activa, o es la ventana de primer plano leída al hacer clic
    /// (<paramref name="foreground"/>, 0 = no se sabe). El estado de ManagedShell llega por el shell hook y puede no coincidir con el
    /// HWND de la lista, por eso se mira también el primer plano real.
    /// </summary>
    public static bool IsFront(TaskWindow window, long foreground = 0)
    {
        ArgumentNullException.ThrowIfNull(window);
        return !window.IsMinimized && (window.IsActive || (foreground != 0 && window.Handle == foreground));
    }

    public static TaskAction OnClick(TaskButton button, TaskClick click, long foreground = 0)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (click is TaskClick.Middle or TaskClick.ShiftPrimary)
            return LaunchTarget(button) is { } app ? new TaskAction(TaskActionKind.Launch, App: app) : TaskAction.None;

        if (button.Windows.Count == 0)
            return button.Pin is { } pin ? new TaskAction(TaskActionKind.Launch, App: pin.App) : TaskAction.None;

        List<TaskWindow> candidates = Candidates(button.Windows);

        for (int i = 0; i < candidates.Count; i++)
            if (IsFront(candidates[i], foreground))
                return candidates.Count == 1
                    ? new TaskAction(TaskActionKind.Minimize, candidates[i].Handle)
                    : new TaskAction(TaskActionKind.Activate, candidates[(i + 1) % candidates.Count].Handle);

        return new TaskAction(TaskActionKind.Activate, MostRecent(candidates).Handle);
    }

    /// <summary>
    /// Un arrastre (un archivo, un texto) se quedó sobre el botón: trae la ventana al frente para soltar adentro, como la barra de Windows.
    /// Con varias ventanas muestra la vista previa para elegir cuál (<see cref="TaskActionKind.Preview"/>); sin vista previa, la usada más
    /// recientemente. Nunca minimiza ni lanza la app.
    /// </summary>
    public static TaskAction OnDragHover(TaskButton button, bool canPreview, long foreground = 0)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (button.Windows.Count == 0) return TaskAction.None;
        if (button.Windows.Count > 1 && canPreview) return new TaskAction(TaskActionKind.Preview);
        TaskWindow target = MostRecent(Candidates(button.Windows));
        return IsFront(target, foreground) ? TaskAction.None : new TaskAction(TaskActionKind.Activate, target.Handle);
    }

    // Solo deciden las ventanas "normales" (con botón de minimizar); si no hay ninguna, todas. Las otras (p. ej. el "Voice call" de
    // WhatsApp) siguen en el grupo pero el clic primario las ignora: si una de ellas está al frente, se activa la normal más reciente.
    private static List<TaskWindow> Candidates(IReadOnlyList<TaskWindow> windows)
    {
        var candidates = windows.Where(w => w.CanMinimize).ToList();
        return candidates.Count > 0 ? candidates : [.. windows];
    }

    private static TaskWindow MostRecent(IReadOnlyList<TaskWindow> windows)
    {
        TaskWindow recent = windows[0];
        foreach (var w in windows)
            if (w.LastActivated > recent.LastActivated) recent = w;
        return recent;
    }

    /// <summary>Con qué se abre otra instancia: la fijada, o lo que se sabe de su primera ventana lanzable. Null si no hay cómo.</summary>
    public static PinnedApp? LaunchTarget(TaskButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (button.Pin is { } pin) return pin.App;
        foreach (var w in button.Windows)
            if (PinFor(w, button.Name) is { } app) return app;
        return null;
    }

    /// <summary>
    /// La fijada que corresponde a una ventana abierta: una app de la Store se lanza por su AUMID; una de escritorio por su exe (y guarda el
    /// AUMID explícito, si tiene, para seguir emparejando sus ventanas). Null si no hay ni exe ni AUMID.
    /// </summary>
    public static PinnedApp? PinFor(TaskWindow window, string name)
    {
        ArgumentNullException.ThrowIfNull(window);
        string aumid = window.AppUserModelId?.Trim() ?? "";
        string exe = window.ExePath?.Trim() ?? "";
        if (window.IsUwp && aumid.Length > 0) return new PinnedApp { Name = name ?? "", AppUserModelId = aumid };
        if (exe.Length == 0) return null;
        return new PinnedApp { Name = name ?? "", Path = exe, AppUserModelId = aumid };
    }

    /// <summary>
    /// "Finalizar tarea" se ofrece solo con ventanas abiertas y ninguna del Explorador (matarlo se llevaría la barra nativa y el escritorio).
    /// Sin ruta de exe conocida se ofrece igual: Platform vuelve a revisar el proceso antes de matarlo.
    /// </summary>
    public static bool CanEndTask(TaskButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (button.Windows.Count == 0) return false;
        foreach (var w in button.Windows)
            if (IsExplorerExe(w.ExePath)) return false;
        return true;
    }

    private static bool IsExplorerExe(string? exePath)
    {
        string path = exePath?.Trim().Trim('"') ?? "";
        int cut = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
        return string.Equals(cut >= 0 ? path[(cut + 1)..] : path, "explorer.exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ítems del menú de clic derecho, en orden: el nombre de la app (abre otra instancia), fijar o desfijar, finalizar tarea,
    /// cerrar la ventana o todas. La vista pone un separador tras <see cref="TaskMenuItem.OpenApp"/>.
    /// </summary>
    public static IReadOnlyList<TaskMenuItem> MenuFor(TaskButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        var items = new List<TaskMenuItem>(4);
        bool launchable = LaunchTarget(button) is not null;
        if (launchable) items.Add(TaskMenuItem.OpenApp);
        if (button.IsPinned) items.Add(TaskMenuItem.Unpin);
        else if (launchable) items.Add(TaskMenuItem.Pin);
        if (CanEndTask(button)) items.Add(TaskMenuItem.EndTask);
        if (button.Windows.Count == 1) items.Add(TaskMenuItem.CloseWindow);
        else if (button.Windows.Count > 1) items.Add(TaskMenuItem.CloseAll);
        return items;
    }
}
