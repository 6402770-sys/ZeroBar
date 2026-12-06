using System.Diagnostics;
using System.Reflection;
using System.Windows.Threading;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.App.Shell;

/// <summary>
/// Diagnóstico de cuelgues ajenos: el <c>Shell_TrayWnd</c> falso de ManagedShell, su ventana de <c>ITaskbarList</c> y el aviso de pantalla
/// completa viven en el hilo de UI, así que otras apps (<c>SHAppBarMessage</c>, <c>Shell_NotifyIcon</c>, <c>MarkFullscreenWindow</c>) esperan
/// a que ese hilo responda (docs/SPIKE-managedshell.md §3). Deja en el log cada tarea del dispatcher que tuvo el hilo ocupado
/// <see cref="ThresholdMs"/> o más sin bombear mensajes, con su nombre y prioridad. Sin timers: solo <see cref="Dispatcher.Hooks"/>
/// (dos lecturas del reloj por tarea; el nombre se arma solo al reportar). No ve el trabajo que corre fuera de una tarea del dispatcher
/// (el procedimiento de ventana de un mensaje), pero el de ZeroBar que reacciona a ManagedShell se encola con <c>BeginInvoke</c>. Hilo de UI.
/// </summary>
public sealed class UiStallMonitor
{
    public const long ThresholdMs = 200;

    // DispatcherOperation.Name y _method son internos (WindowsBase); si una versión de WPF los cambia, el log dice "?".
    private static readonly PropertyInfo? NameProperty =
        typeof(DispatcherOperation).GetProperty("Name", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? MethodField =
        typeof(DispatcherOperation).GetField("_method", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly Dispatcher _dispatcher;
    private readonly StallTracker _tracker = new(ThresholdMs);
    private bool _modulesLogged, _attached;

    public UiStallMonitor(Dispatcher dispatcher) => _dispatcher = dispatcher;

    public void Start()
    {
        if (_attached) return;
        _attached = true;
        DispatcherHooks hooks = _dispatcher.Hooks;
        hooks.OperationStarted += OnStarted;
        hooks.OperationCompleted += OnEnded;
        hooks.OperationAborted += OnEnded;
    }

    public void Stop()
    {
        if (!_attached) return;
        _attached = false;
        DispatcherHooks hooks = _dispatcher.Hooks;
        hooks.OperationStarted -= OnStarted;
        hooks.OperationCompleted -= OnEnded;
        hooks.OperationAborted -= OnEnded;
    }

    private static long NowMs => Environment.TickCount64;

    private void OnStarted(object? sender, DispatcherHookEventArgs e)
    {
        if (e.Operation is { } op) _tracker.Begin(op, NowMs);
    }

    private void OnEnded(object? sender, DispatcherHookEventArgs e)
    {
        // OperationAborted puede llegar desde otro hilo (Abort de una tarea pendiente, que nunca empezó): el tracker es del hilo de UI.
        if (!_dispatcher.CheckAccess()) return;
        if (e.Operation is not { } op || _tracker.End(op, NowMs) is not { } elapsed) return;
        try
        {
            Log.Warn($"hilo de UI ocupado {elapsed} ms sin atender mensajes: {Describe(op)} (prioridad {op.Priority}); " +
                     "mientras tanto las apps que le mandan mensajes a la barra (bandeja, AppBar, ITaskbarList) esperan");
            LogForeignModulesOnce();
        }
        catch
        {
            // El diagnóstico nunca rompe la barra.
        }
    }

    private static string Describe(DispatcherOperation op)
    {
        string name = NameProperty?.GetValue(op) as string ?? "?";
        // Los ticks de los DispatcherTimer se ven todos como DispatcherTimer.FireTick: el intervalo dice cuál fue.
        if (MethodField?.GetValue(op) is Delegate { Target: DispatcherTimer timer })
            name += $" (timer de {timer.Interval.TotalMilliseconds:0} ms)";
        return name;
    }

    /// <summary>
    /// Una vez por proceso, junto al primer cuelgue: los módulos cargados fuera de Windows, .NET y la carpeta de ZeroBar. Un DLL ajeno
    /// (p. ej. un hook inyectado por otra herramienta que confunde el <c>Shell_TrayWnd</c> falso con la barra del Explorador) corre en
    /// este mismo hilo.
    /// </summary>
    private void LogForeignModulesOnce()
    {
        if (_modulesLogged) return;
        _modulesLogged = true;
        string[] known =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            // Runtime de .NET (con el exe dependiente del framework; en single-file Assembly.Location es "": IL3000) y carpeta de ZeroBar.
            System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),
            AppContext.BaseDirectory,
        ];
        using Process self = Process.GetCurrentProcess();
        var foreign = self.Modules.Cast<ProcessModule>()
            .Select(m => m.FileName)
            .Where(f => !string.IsNullOrEmpty(f) && !known.Any(k => k.Length > 0 && f.StartsWith(k, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        Log.Info(foreign.Count == 0
            ? "módulos ajenos cargados en ZeroBar: ninguno"
            : $"módulos ajenos cargados en ZeroBar: {string.Join(", ", foreign)}");
    }
}
