namespace ZeroBar.Core.Tasks;

/// <summary>Qué clic recibió un botón.</summary>
public enum TaskClick { Primary, Middle, ShiftPrimary }

public enum TaskActionKind { None, Launch, Activate, Minimize }

/// <summary>Acción a ejecutar: lanzar <see cref="App"/> o activar/minimizar la ventana <see cref="Handle"/>.</summary>
public readonly record struct TaskAction(TaskActionKind Kind, long Handle = 0, PinnedApp? App = null)
{
    public static readonly TaskAction None = new(TaskActionKind.None);
}

/// <summary>Ítems del menú de clic derecho de un botón (SPEC §Diseño → Tareas).</summary>
public enum TaskMenuItem { Open, NewWindow, Pin, Unpin, CloseWindow, CloseAll }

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
    public static TaskAction OnClick(TaskButton button, TaskClick click)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (click is TaskClick.Middle or TaskClick.ShiftPrimary)
            return LaunchTarget(button) is { } app ? new TaskAction(TaskActionKind.Launch, App: app) : TaskAction.None;

        var windows = button.Windows;
        if (windows.Count == 0)
            return button.Pin is { } pin ? new TaskAction(TaskActionKind.Launch, App: pin.App) : TaskAction.None;

        if (windows.Count == 1)
        {
            var w = windows[0];
            return w.IsActive && !w.IsMinimized
                ? new TaskAction(TaskActionKind.Minimize, w.Handle)
                : new TaskAction(TaskActionKind.Activate, w.Handle);
        }

        for (int i = 0; i < windows.Count; i++)
            if (windows[i].IsActive && !windows[i].IsMinimized)
                return new TaskAction(TaskActionKind.Activate, windows[(i + 1) % windows.Count].Handle);

        TaskWindow recent = windows[0];
        foreach (var w in windows)
            if (w.LastActivated > recent.LastActivated) recent = w;
        return new TaskAction(TaskActionKind.Activate, recent.Handle);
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

    /// <summary>Ítems del menú de clic derecho, en orden: abrir (u otra ventana), fijar o desfijar, cerrar la ventana o todas.</summary>
    public static IReadOnlyList<TaskMenuItem> MenuFor(TaskButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        var items = new List<TaskMenuItem>(3);
        bool launchable = LaunchTarget(button) is not null;
        if (launchable) items.Add(button.IsRunning ? TaskMenuItem.NewWindow : TaskMenuItem.Open);
        if (button.IsPinned) items.Add(TaskMenuItem.Unpin);
        else if (launchable) items.Add(TaskMenuItem.Pin);
        if (button.Windows.Count == 1) items.Add(TaskMenuItem.CloseWindow);
        else if (button.Windows.Count > 1) items.Add(TaskMenuItem.CloseAll);
        return items;
    }
}
