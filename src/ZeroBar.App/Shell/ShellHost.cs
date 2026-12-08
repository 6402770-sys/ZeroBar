using System.Collections.Specialized;
using System.Windows;
using System.Windows.Threading;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Enums;
using ManagedShell.Common.Logging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Shell;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Shell;

/// <summary>
/// El anfitrión del shell: oculta la barra nativa, registra el AppBar, mantiene ManagedShell y garantiza que la nativa vuelva
/// (SPEC §Invariante de seguridad). Recibe el hwnd de la ventana de la barra y no depende de su XAML. Todo, salvo
/// <see cref="RestoreNativeOnly"/>, se usa desde el hilo de UI.
/// </summary>
public sealed class ShellHost
{
    private const int NoState = -1;

    private readonly Dispatcher _dispatcher;
    private readonly SettingsStore _settings;
    private readonly IPrimaryMonitor _monitor;
    private readonly TaskbarStateFile _stateFile;
    private readonly AppBarRegistration _appBar = new();
    private readonly TaskbarShowWatcher _watcher;
    // Diagnóstico: más de 20 cambios de orden Z de la barra en 2 s es una pelea con otra ventana (se avisa una vez por ráfaga).
    private readonly BurstDetector _zOrderBurst = new(20, TimeSpan.FromSeconds(2));
    // Detecta la barra nueva sin esperar a TaskbarCreated (llega 6 a 11 s tarde): espera la muerte del Explorador vigilado y, solo
    // desde entonces y hasta 30 s, engancha un hook global temporal de EVENT_OBJECT_SHOW. Sus avisos llegan por el hilo de UI.
    private readonly ExplorerRestartWatcher _restartWatcher;

    private ShellManager? _shell;
    private nint _hwnd, _tray;
    private uint _explorerPid;
    private bool _adoptedEarly; // la barra actual se tomó por el hook, antes de TaskbarCreated: ese mensaje la reafirma una vez
    private volatile int _savedState = NoState; // estado original de la nativa; lo leen también los handlers de otros hilos
    private bool _layoutQueued, _forceLayout, _fullScreenActive;
    private (PixelRect Window, PixelRect Reserved, BarEdge Edge, nint Tray) _lastApplied;
    private volatile bool _restored;

    public ShellHost(Dispatcher dispatcher, SettingsStore settings, IPrimaryMonitor monitor, TaskbarStateFile stateFile)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _monitor = monitor;
        _stateFile = stateFile;
        _restartWatcher = new ExplorerRestartWatcher(action => _dispatcher.BeginInvoke(action));
        _watcher = new TaskbarShowWatcher(NativeTaskbar.Hide, ScheduleOnce);
        _settings.Changed += OnSettingsChanged;
    }

    /// <summary>
    /// Aviso de un solo disparo en el hilo de UI (fin de una pausa del re-ocultado): un <see cref="DispatcherTimer"/> que se detiene
    /// al disparar, no sondeo. Liberar lo devuelto lo detiene; desde otro hilo (<see cref="RestoreAll"/>) lo hace por el dispatcher.
    /// </summary>
    private IDisposable ScheduleOnce(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
        return new OneShot(timer, _dispatcher);
    }

    private sealed class OneShot(DispatcherTimer timer, Dispatcher dispatcher) : IDisposable
    {
        public void Dispose()
        {
            if (dispatcher.CheckAccess()) timer.Stop();
            else dispatcher.BeginInvoke(new Action(timer.Stop)); // no bloquea: RestoreAll puede correr con la UI ocupada o ya cerrada
        }
    }

    /// <summary>
    /// La ventana y el rect reservado ya se reaplicaron (tras cada <see cref="RequestLayout"/>): la barra redibuja sus superficies. Hilo de UI.
    /// </summary>
    public event Action? LayoutApplied;

    /// <summary>
    /// ManagedShell arrancó (hilo de UI, dentro de <see cref="Start"/>): el widget de tareas toma de ahí las ventanas abiertas. Quien se
    /// suscribe suelta lo que tomó antes del apagado, que destruye el <see cref="ShellManager"/> en <see cref="RestoreAll"/>.
    /// </summary>
    public event Action<ShellManager>? ShellStarted;

    /// <summary>Posiciona la ventana según la geometría actual, sin tocar la barra nativa (antes de mostrarla).</summary>
    public void PlaceWindow(nint hwnd) => NativeWindow.SetBounds(hwnd, ComputeLayout().Window);

    /// <summary>Pide recalcular y reaplicar la posición (una sola vez por tanda de mensajes, sin timers).</summary>
    public void RequestLayout() => RequestLayout(force: true);

    // force = false (cambio de ajustes): si la ventana, el rect reservado y el borde no cambiaron, no se vuelve a pedir nada al sistema
    // (un slider de opacidad no debe disparar ABM_SETPOS por cada paso); igual se avisa con LayoutApplied para que la barra se redibuje.
    private void RequestLayout(bool force)
    {
        if (force) _forceLayout = true;
        if (_layoutQueued || _restored) return;
        _layoutQueued = true;
        _dispatcher.BeginInvoke(new Action(() =>
        {
            _layoutQueued = false;
            bool forced = _forceLayout;
            _forceLayout = false;
            if (_restored) return;
            try { ApplyLayout(forced); }
            catch (Exception ex) { Log.Error("no se pudo reaplicar la geometría", ex); }
        }), DispatcherPriority.Background);
    }

    /// <summary>Secuencia de arranque; llamar tras el primer render (<c>Loaded</c> + <c>ContextIdle</c>).</summary>
    public void Start(nint hwnd)
    {
        if (_restored) return;
        _hwnd = hwnd;

        nint tray = NativeTaskbar.FindExplorerTray();
        bool canHide = false;
        if (tray == 0) Log.Warn("start: no hay Explorador (Shell_TrayWnd); no se oculta nada hasta que llegue TaskbarCreated");
        else canHide = CaptureState(tray);

        try { SelfProcess.Start($"{LaunchMode.WatchdogLaunchArg} {Environment.ProcessId}"); Log.Info("start: watchdog pedido"); }
        catch (Exception ex) { Log.Error("start: no se pudo lanzar el watchdog", ex); }

        if (canHide) TakeOver(tray);
        else ApplyLayout();

        StartShellManager();
        DetectConflictingTools();
    }

    /// <summary>Hook de mensajes de la ventana (<c>HwndSource.AddHook</c>).</summary>
    public nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (_restored) return 0;
        try
        {
            switch (ShellMessages.Classify((uint)msg, wParam))
            {
                case ShellMessage.Activate: _appBar.Activate(); break;
                case ShellMessage.WindowPosChanged:
                    _appBar.WindowPosChanged();
                    if (ShellMessages.IsWindowPosChanged((uint)msg, lParam, out bool zOrderChanged) && zOrderChanged) OnZOrderChanged(hwnd);
                    break;
                case ShellMessage.AppBarPosChanged:
                case ShellMessage.DisplayChanged:
                case ShellMessage.DpiChanged: RequestLayout(); break;
                case ShellMessage.MinimizeRequested: handled = true; break;
                case ShellMessage.TaskbarCreated: OnTaskbarCreated(); break;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"error en el hook de mensajes (0x{msg:X})", ex);
        }
        return 0;
    }

    /// <summary>
    /// Restaura todo en el hilo de UI: re-ocultado, barra nativa, AppBar y ManagedShell. Idempotente. Con
    /// <paramref name="deleteState"/> borra el archivo de estado si la restauración salió bien (los caminos de emergencia no lo borran:
    /// lo hace el watchdog).
    /// </summary>
    public void RestoreAll(bool deleteState, string reason)
    {
        if (_restored) return;
        _restored = true;
        Log.Info($"restaurando la barra nativa ({reason})");

        bool restored = false, shellDisposed = false;
        // Primero la espera del Explorador y el hook temporal, antes de devolver la nativa: nada debe volver a ocultarla después.
        var failed = SafeSteps.Run(
        [
            ("restartWatcher.Dispose", _restartWatcher.Dispose),
            ("watcher.Detach", _watcher.Detach),
            ("restaurar la barra nativa", () =>
            {
                if (_savedState != NoState) restored = NativeTaskbar.Restore(_savedState);
            }),
            ("appBar.Remove", _appBar.Remove),
            ("ShellManager.Dispose", () =>
            {
                ShellManager? shell = _shell;
                _shell = null;
                shell?.Dispose(); // destruye su Shell_TrayWnd falso y difunde TaskbarCreated
                shellDisposed = shell is not null;
            }),
            ("difundir TaskbarCreated", () =>
            {
                if (!shellDisposed) NativeTaskbar.BroadcastTaskbarCreated();
            }),
            ("borrar el estado guardado", () =>
            {
                if (deleteState && restored) _stateFile.Delete();
            }),
        ], f => Log.Error($"restaurar: falló el paso '{f.Name}'", f.Error));

        Log.Info($"restauración terminada (barra restaurada={restored}, pasos fallidos={failed.Count})");
    }

    /// <summary>Solo Win32 puro, seguro desde cualquier hilo: para el handler de excepciones de un hilo que no es el de UI.</summary>
    public void RestoreNativeOnly()
    {
        Log.Info("restaurando la barra nativa (solo Win32)");
        SafeSteps.Run(
        [
            ("restaurar la barra nativa", () =>
            {
                if (_savedState != NoState) NativeTaskbar.Restore(_savedState);
            }),
            ("difundir TaskbarCreated", NativeTaskbar.BroadcastTaskbarCreated),
        ], f => Log.Error($"restaurar: falló el paso '{f.Name}'", f.Error));
    }

    private BarLayout ComputeLayout()
    {
        MonitorInfo monitor = _monitor.Get();
        return BarGeometry.Compute(new BarGeometryInput(monitor.Rect, monitor.Scale, _settings.Current.Appearance, new ZoneWidths(0, 0, 0)));
    }

    private void ApplyLayout(bool force = true)
    {
        if (_hwnd == 0) return;
        try
        {
            BarLayout layout = ComputeLayout();
            var edge = _settings.Current.Appearance.Position;
            var applied = (layout.Window, layout.Reserved, edge, _tray);
            if (!force && applied == _lastApplied && (_tray == 0 || _appBar.IsRegistered)) return;
            _lastApplied = applied;
            NativeWindow.SetBounds(_hwnd, layout.Window);
            if (_tray == 0) return; // sin Explorador no hay a quién registrarle el AppBar
            // El borde sale de los ajustes en cada llamada: cambiar de Top a Bottom es un SetPos con el edge nuevo.
            PixelRect granted = _appBar.SetPos(_hwnd, edge, layout.Reserved);
            if (granted != layout.Reserved) Log.Info($"appbar: se pidió {layout.Reserved} y el sistema concedió {granted}");
        }
        finally
        {
            LayoutApplied?.Invoke();
        }
    }

    /// <summary>Cambió alguna opción de apariencia: alto, margen, modo o posición mueven la ventana y el rect reservado.</summary>
    private void OnSettingsChanged(BarSettings _)
    {
        if (_dispatcher.CheckAccess()) RequestLayout(force: false);
        else _dispatcher.BeginInvoke(new Action(() => RequestLayout(force: false)));
    }

    /// <summary>Guarda el estado original en disco (si no hay uno) y lo toma como el estado a restaurar. False si no se pudo guardar: entonces no se oculta nada.</summary>
    private bool CaptureState(nint tray)
    {
        try
        {
            int live = NativeTaskbar.GetState(tray);
            bool wrote = _stateFile.WriteIfAbsent(live);
            int? stored = _stateFile.TryRead();
            _savedState = TaskbarPolicy.ResolveState(stored, live);
            Log.Info(wrote
                ? $"estado original de la barra nativa guardado: {live}"
                : $"ya había un estado guardado ({(stored is null ? "ilegible" : stored)}): un arranque anterior no restauró; en vivo {live}, se restaurará {_savedState}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("no se pudo guardar el estado de la barra nativa; no se la oculta", ex);
            return false;
        }
    }

    private void TakeOver(nint tray)
    {
        _tray = tray;
        _explorerPid = NativeTaskbar.ProcessIdOf(tray);
        NativeTaskbar.Hide(tray);
        ApplyLayout();
        _watcher.Attach(tray, _explorerPid);
        WatchExplorer(_explorerPid);
        Log.Info($"barra nativa oculta (Explorador {_explorerPid})");
    }

    private void OnTaskbarCreated()
    {
        nint tray = NativeTaskbar.FindExplorerTray();
        uint pid = NativeTaskbar.ProcessIdOf(tray);
        Log.Info($"TaskbarCreated recibido (barra del Explorador {tray}, pid {pid})");
        if (!TaskbarPolicy.IsExplorerRestart(_tray, _explorerPid, tray, pid))
        {
            if (_adoptedEarly && tray == _tray && pid == _explorerPid) ReassertEarlyAdoption();
            return;
        }
        AdoptNewTray(tray, pid, early: false);
    }

    /// <summary>
    /// Toma la barra de un Explorador nuevo: la oculta, rehace el AppBar y la layout, y vuelve a vigilarla. Lo comparten
    /// <c>TaskbarCreated</c> y la detección temprana por el hook; la segunda en llegar ya no ve un reinicio (misma barra y pid)
    /// y no hace nada.
    /// </summary>
    private void AdoptNewTray(nint tray, uint pid, bool early)
    {
        if (_restored || !TaskbarPolicy.IsExplorerRestart(_tray, _explorerPid, tray, pid)) return;

        Log.Info($"el Explorador se reinició (barra {_tray} -> {tray}, pid {_explorerPid} -> {pid})");
        if (_savedState == NoState && !CaptureState(tray)) return; // no había Explorador al arrancar
        _restartWatcher.StopTrayHook(); // ya hay barra nueva: el hook temporal no hace falta
        _tray = tray;
        _explorerPid = pid;
        _adoptedEarly = early;
        NativeTaskbar.Hide(tray);
        _appBar.Remove();
        ApplyLayout();
        _watcher.Attach(tray, pid);
        WatchExplorer(pid);
    }

    /// <summary>
    /// <c>TaskbarCreated</c> llegó después de haber tomado la barra por el hook: el Explorador recién la anuncia como lista, así que se
    /// repite una vez el ocultado y el AppBar por si lo hecho cuando todavía se inicializaba no quedó (ambos son idempotentes).
    /// </summary>
    private void ReassertEarlyAdoption()
    {
        _adoptedEarly = false;
        if (_restored) return;
        Log.Info("TaskbarCreated tras la detección temprana: se reafirma el ocultado y el AppBar");
        NativeTaskbar.Hide(_tray);
        _appBar.Remove();
        ApplyLayout();
    }

    private void WatchExplorer(uint pid) => _restartWatcher.Watch(pid, () => OnExplorerExited(pid));

    /// <summary>El Explorador vigilado murió (hilo de UI): desde ahora y hasta 30 s se busca su barra nueva con el hook temporal.</summary>
    private void OnExplorerExited(uint pid)
    {
        try
        {
            if (!TaskbarPolicy.ShouldWatchForNewTray(_restored, pid, _explorerPid)) return;
            Log.Info($"el Explorador terminó (pid {pid}); vigilando la barra nueva");
            _restartWatcher.StartTrayHook(OnNewTrayShown, OnTrayHookTimeout);

            // Por si el Explorador nuevo ya mostró su barra antes de que el hook estuviera enganchado.
            nint tray = NativeTaskbar.FindExplorerTray();
            if (tray != 0) AdoptNewTray(tray, NativeTaskbar.ProcessIdOf(tray), early: true);
        }
        catch (Exception ex)
        {
            Log.Error("no se pudo vigilar la barra nueva tras terminar el Explorador", ex);
        }
    }

    /// <summary>El hook vio un <c>Shell_TrayWnd</c> ajeno mostrarse (hilo de UI, el hook ya se soltó): se lo toma sin esperar a <c>TaskbarCreated</c>.</summary>
    private void OnNewTrayShown(nint tray)
    {
        try
        {
            if (_restored) return;
            uint pid = NativeTaskbar.ProcessIdOf(tray);
            Log.Info($"barra nueva detectada antes de TaskbarCreated (barra {tray}, pid {pid})");
            if (pid == 0) return; // ya no existe; queda TaskbarCreated
            AdoptNewTray(tray, pid, early: true);
        }
        catch (Exception ex)
        {
            Log.Error("no se pudo tomar la barra nueva detectada por el hook", ex);
        }
    }

    private void OnTrayHookTimeout()
        => Log.Info($"sin barra nueva en {ExplorerRestartWatcher.TrayHookCap.TotalSeconds:0} s; se espera TaskbarCreated");

    private void StartShellManager()
    {
        try
        {
            ShellLogger.Severity = LogSeverity.Warning;
            ShellLogger.Log += OnShellLog;
            // No se toca ExplorerHelper.HideExplorerTaskbar: ocultar la nativa es responsabilidad de este host.
            ShellConfig config = ShellManager.DefaultShellConfig;
            config.TaskIconSize = IconSize.Large; // íconos grandes para los botones de tareas (ManagedShell los pide a esa resolución)
            _shell = new ShellManager(config);
            _shell.FullScreenHelper.FullScreenApps.CollectionChanged += OnFullScreenAppsChanged;
        }
        catch (Exception ex)
        {
            Log.Error("no se pudo iniciar ManagedShell; se sigue sin él", ex);
        }

        // Aparte: un oyente que falla no debe contarse como un ManagedShell que no arrancó.
        if (_shell is { } started)
        {
            try { ShellStarted?.Invoke(started); }
            catch (Exception ex) { Log.Error("falló un oyente de ShellStarted", ex); }
        }
    }

    private static void OnShellLog(object? sender, LogEventArgs e)
        => Log.Warn($"[ManagedShell {e.Severity}] {e.Message}", e.Exception);

    /// <summary>Diagnóstico sin costo en reposo: solo deja en el log una ráfaga de cambios de orden Z y quién quedó encima de la barra.</summary>
    private void OnZOrderChanged(nint hwnd)
    {
        if (!_zOrderBurst.Record(Environment.TickCount64)) return;
        Log.Warn($"orden Z: la barra cambió de lugar más de 20 veces en 2 s (¿pelea con otra ventana topmost?); " +
                 $"encima ahora: {NativeWindow.Describe(NativeWindow.WindowAbove(hwnd))}; pantalla completa activa={_fullScreenActive}");
    }

    private void OnFullScreenAppsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        LogFullScreenChange(e);
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(UpdateFullScreen));
            return;
        }
        UpdateFullScreen();
    }

    /// <summary>
    /// Diagnóstico: qué ventana entró o salió de pantalla completa (las ve ManagedShell por el aviso del sistema o por
    /// <c>MarkFullscreenWindow</c>, que llegan al hilo de UI). Solo en cambios; no le manda mensajes a la ventana.
    /// </summary>
    private static void LogFullScreenChange(NotifyCollectionChangedEventArgs e)
    {
        try
        {
            static string Items(System.Collections.IList? items) => items is null ? "" : string.Join("; ", items.OfType<FullScreenApp>()
                .Select(a => $"{NativeWindow.Describe(a.hWnd)} '{a.title}' ({(a.fromTasksService ? "aviso del sistema" : "detectada")})"));
            string added = Items(e.NewItems), removed = Items(e.OldItems);
            Log.Info($"pantalla completa ({e.Action}):{(added.Length > 0 ? " entra " + added : "")}{(removed.Length > 0 ? " sale " + removed : "")}");
        }
        catch (Exception ex)
        {
            Log.Warn("no se pudo describir el cambio de pantalla completa", ex);
        }
    }

    /// <summary>La barra baja al fondo mientras haya una app en pantalla completa en el monitor principal y vuelve a topmost al salir.</summary>
    private void UpdateFullScreen()
    {
        if (_restored || _shell is null) return;
        try
        {
            PixelRect primary = _monitor.Get().Rect;
            bool any = _shell.FullScreenHelper.FullScreenApps.ToArray().Any(app => app.screen is { } s
                && (s.IsVirtualScreen || (s.Bounds.X == primary.X && s.Bounds.Y == primary.Y
                    && s.Bounds.Width == primary.Width && s.Bounds.Height == primary.Height)));
            if (any == _fullScreenActive) return;
            _fullScreenActive = any;
            long started = Environment.TickCount64;
            // Con Acrílico/Mica la barra tiene dueña (BackdropWindow, topmost en WPF): se mueven las dos, la dueña primero. Si bajaba solo la
            // barra, la de fondo quedaba arriba como una isla vacía (visto con Recortes, Win+Shift+S, 2026-12-07).
            nint owner = NativeWindow.OwnerOf(_hwnd);
            if (any)
            {
                if (owner != 0) NativeWindow.SendToBottom(owner);
                NativeWindow.SendToBottom(_hwnd);
            }
            else
            {
                if (owner != 0) NativeWindow.SetTopmost(owner);
                NativeWindow.SetTopmost(_hwnd);
            }
            long elapsed = Environment.TickCount64 - started;
            Log.Info((any ? "pantalla completa: la barra queda debajo" : "pantalla completa terminó: la barra vuelve arriba") + $" ({elapsed} ms)");
        }
        catch (Exception ex)
        {
            Log.Error("no se pudo actualizar el estado de pantalla completa", ex);
        }
    }

    /// <summary>Avisa una sola vez por arranque si hay otras herramientas que tocan la barra nativa. No las cierra.</summary>
    private void DetectConflictingTools()
    {
        IReadOnlyList<string> tools;
        try { tools = ConflictingTools.DetectRunning(); }
        catch (Exception ex)
        {
            Log.Warn("no se pudieron detectar herramientas en conflicto", ex);
            return;
        }
        if (tools.Count == 0) return;

        string names = string.Join(", ", tools);
        Log.Warn($"herramientas que tocan la barra nativa y chocan con ZeroBar: {names}");
        _dispatcher.BeginInvoke(new Action(() =>
        {
            if (_restored) return;
            MessageBox.Show(
                L.T($"ZeroBar detectó que {names} está en ejecución. Esas herramientas también modifican la barra de tareas nativa y chocan con ZeroBar. Conviene cerrarlas.",
                    $"ZeroBar detected that {names} is running. Those tools also modify the native taskbar and conflict with ZeroBar. You should close them."),
                "ZeroBar", MessageBoxButton.OK, MessageBoxImage.Warning);
        }), DispatcherPriority.Background);
    }
}
