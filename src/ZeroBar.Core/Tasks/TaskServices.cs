using ZeroBar.Core.Layout;

namespace ZeroBar.Core.Tasks;

/// <summary>
/// Ventanas abiertas que van en la barra (Platform la implementa sobre <c>ManagedShell.WindowsTasks.Tasks</c>). Por eventos, sin
/// polling. Se usa desde el hilo de UI.
/// </summary>
public interface ITaskWindows
{
    /// <summary>Las ventanas, en orden de aparición.</summary>
    IReadOnlyList<TaskWindow> Snapshot();

    /// <summary>Cambió algo (ventanas, títulos, íconos o estados). Puede llegar en ráfagas: quien escucha agrupa.</summary>
    event Action? Changed;

    /// <summary>La ventana de primer plano ahora (su raíz dueña), leída en el momento; 0 si no hay.</summary>
    long ForegroundWindow();

    void Activate(long handle);
    void Minimize(long handle);
    void Close(long handle);

    /// <summary>
    /// Finalizar tarea: mata los procesos dueños de esas ventanas (una app de la Store: el de su <c>CoreWindow</c>, no ApplicationFrameHost).
    /// Nunca mata al Explorador, a ApplicationFrameHost ni al propio proceso.
    /// </summary>
    void EndTask(IReadOnlyList<long> handles);
}

/// <summary>Lo que el widget de tareas le pide al shell (Platform): fijadas de Windows, resolver accesos directos, íconos y lanzar apps.</summary>
public interface IAppShell
{
    /// <summary>Las fijadas de la barra de Windows (accesos directos de <c>User Pinned\TaskBar</c>), para la primera vez.</summary>
    Task<IReadOnlyList<PinnedApp>> ReadSystemPinsAsync();

    /// <summary>AUMID y ejecutable reales de una fijada (de un .lnk los lee del acceso directo). Nunca falla: en el peor caso, sin resolver.</summary>
    Task<ResolvedPin> ResolveAsync(PinnedApp app);

    /// <summary>Ícono de la app, en píxeles, cerca de <paramref name="sizePx"/> de lado; null si no hay.</summary>
    Task<IconPixels?> LoadIconAsync(PinnedApp app, int sizePx);

    /// <summary>Lanza la app (sin esperar). No lanza excepciones: los errores se loguean.</summary>
    void Launch(PinnedApp app);

    /// <summary>Abre <paramref name="files"/> con la app (sin esperar), como soltarlos sobre su ícono. No lanza excepciones: los errores se loguean.</summary>
    void OpenFiles(PinnedApp app, IReadOnlyList<string> files);

    /// <summary>Nombre visible de la app con ese AUMID (el del Inicio); null si el shell no la conoce.</summary>
    Task<string?> ResolveAppNameAsync(string appUserModelId);
}

/// <summary>Medidas fijas de los botones de tareas (SPEC §Diseño: celdas de 40×40, ícono de 24) y el reparto con desborde.</summary>
public static class TaskMetrics
{
    public const double Cell = 40, Overflow = 32, Icon = 24;

    private static readonly int[] StandardIconSizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];

    /// <summary>
    /// Lado (px físicos) a pedirle al shell para el ícono de una fijada: el tamaño estándar de ícono que cubre el doble del que se muestra
    /// (24 px a 100 % → 48, reducción 2:1 limpia). Pedir justo 24 hace que el shell achique el de 32 con mala calidad en los .ico sin imagen de 24 (Discord y
    /// muchos más); el más grande lo achica WPF en alta calidad, igual que el ícono de una ventana.
    /// </summary>
    public static int IconRequestPx(double scale)
    {
        double shown = Icon * (double.IsFinite(scale) && scale > 1 ? scale : 1);
        double wanted = shown * 2;
        foreach (int s in StandardIconSizes)
            if (s >= wanted - 0.01) return s;
        return StandardIconSizes[^1];
    }

    /// <summary>Medida para <see cref="ZoneLayout.FitTasks(TasksMeasure, double)"/>. Sin etiquetas: "normal" = íconos solos.</summary>
    public static TasksMeasure Measure(int count) => new(count, Math.Max(0, count) * Cell, Cell, Overflow);

    /// <summary>
    /// Qué botones se ven y cuáles van al desborde. Se conserva el orden; si el botón activo quedaría escondido, ocupa el último lugar
    /// visible (como hace Windows para que la app en primer plano siempre se vea).
    /// </summary>
    public static (IReadOnlyList<TaskButton> Visible, IReadOnlyList<TaskButton> Hidden) Split(IReadOnlyList<TaskButton> buttons, TasksFit fit)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        if (fit.Display != TasksDisplay.Overflow || fit.VisibleCount >= buttons.Count) return (buttons, []);
        int n = Math.Max(0, fit.VisibleCount);
        var visible = buttons.Take(n).ToList();
        var hidden = buttons.Skip(n).ToList();
        int active = hidden.FindIndex(b => b.IsActive);
        if (n > 0 && active >= 0)
        {
            var promoted = hidden[active];
            hidden.RemoveAt(active);
            hidden.Insert(0, visible[^1]);
            visible[^1] = promoted;
        }
        return (visible, hidden);
    }
}
