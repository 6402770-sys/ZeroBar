using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Bar;
using ZeroBar.App.Live;
using ZeroBar.App.Onboarding;
using ZeroBar.App.Settings;
using ZeroBar.App.Shell;
using ZeroBar.App.Tasks;
using ZeroBar.App.Theming;
using ZeroBar.App.Tray;
using ZeroBar.App.Widgets;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Ipc;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Shell;
using ZeroBar.Platform.Apps;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App;

public partial class App : Application
{
    private const int CrashExitCode = 3;

    private SettingsStore? _settings;
    private ShellHost? _host;
    private BarWindow? _window;
    private BarController? _bar;
    private ThemeService? _theme;
    private AppShell? _appShell;
    private JumpListReader? _jumpLists;
    private TasksModel? _tasks;
    private TrayModel? _tray;
    private AudioEndpointWatcher? _audio;
    private AudioEndpointWatcher? _mic;
    private BrightnessService? _brightness;
    private BluetoothWatcher? _bluetooth;
    private PowerPlanWatcher? _powerPlan;
    private InputLanguageWatcher? _language;
    private ForegroundWindowWatcher? _foreground;
    private RecycleBinWatcher? _recycleBin;
    private VirtualDesktopWatcher? _desktops;
    private WeatherService? _weather;
    private PomodoroService? _pomodoro;
    private NotesStore? _notes;
    private DoNotDisturbWatcher? _dnd;
    private ZeroBar.App.Settings.SettingsContext? _settingsCtx; // el de la ventana de Configuración abierta
    private NotificationCountWatcher? _notifications;
    private UpdateService? _updates;
    private WallpaperService? _wallpaper;
    private NetworkStatusWatcher? _network;
    private WifiService? _wifi;
    private PowerStatusWatcher? _power;
    private MediaWatcher? _media;
    private ConfigWatcher? _live;
    private MemoryTrimmer? _trimmer;
    private UiStallMonitor? _stalls;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboardingWindow;
    private CancellationTokenSource? _pipeCts;
    private int _quitting, _crashing;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        StartupTrace.Mark("OnStartup");
        Log.Info("ZeroBar arrancando");
        InstallExitPaths();
        // Diagnóstico de cuelgues de otras apps que esperan al hilo de UI (bandeja, AppBar, ITaskbarList): tareas lentas al log.
        _stalls = new UiStallMonitor(Dispatcher);
        _stalls.Start();

        _settings = new SettingsStore();
        BarSettings settings = _settings.Load();
        L.Set(L.Resolve(settings.General.Language, CultureInfo.CurrentUICulture));
        StartupSync.Sync(settings.General.LaunchAtStartup);
        StartupTrace.Mark("ajustes");

        _theme = new ThemeService();
        _theme.Reload();
        StartupTrace.Mark("tema");

        var monitor = new PrimaryMonitor();
        _host = new ShellHost(Dispatcher, _settings, monitor, new TaskbarStateFile());
        _window = new BarWindow(_host);
        StartupTrace.Mark("ventana");
        // Sin MainWindow: Wpf.Ui (ApplicationThemeManager.Apply, en cada cambio de tema) le pone a la ventana principal su fondo de
        // aplicación opaco (#202020 / #FAFAFA) y le toca el backdrop de DWM, lo que tapaba el Acrílico. La barra no lo necesita
        // (ShutdownMode es explícito).
        MainWindow = null;
        _window.SystemColorsChanged += () => Dispatcher.BeginInvoke(new Action(_theme.OnSystemColorsChanged));
        // Widget de tareas: las ventanas abiertas llegan cuando ManagedShell arranca (dentro de ShellHost.Start); las fijadas, tras el primer render.
        _appShell = new AppShell();
        _jumpLists = new JumpListReader(); // jump lists del menú de tareas: se leen al abrir el menú (sin vigilancia de archivos)
        _tasks = new TasksModel(Dispatcher, _settings, _appShell, () => _window is { } w ? VisualTreeHelper.GetDpi(w).DpiScaleX : 1.0, _jumpLists, () => _theme?.IsDark ?? true);
        // Widget de bandeja: los íconos llegan cuando ManagedShell arranca (NotificationArea); el reparto, de lo que el usuario arrastró
        // (settings.json) y, para lo que nunca arrastró, de lo promovido en el registro de Windows.
        _tray = new TrayModel(Dispatcher, _settings);
        // Volumen, red y batería: cada vigilante se suscribe al sistema solo mientras algún widget lo escucha (los eventos llegan en hilos ajenos y se pasan al de UI).
        Action<Action> post = action => Dispatcher.BeginInvoke(action);
        _audio = new AudioEndpointWatcher(post);
        _mic = new AudioEndpointWatcher(post, AudioFlow.Capture); // micrófono (T15b): como el volumen, escucha solo con el widget o su panel
        _brightness = new BrightnessService(post); // brillo (T15b): sin vigilancia; lee al cargar el widget y al abrir su panel
        _bluetooth = new BluetoothWatcher(post); // Bluetooth, plan de energía e idioma (T15b): por eventos, solo con el widget o su panel escuchando
        _powerPlan = new PowerPlanWatcher(post);
        _language = new InputLanguageWatcher(post);
        _foreground = new ForegroundWindowWatcher(post); // Título y Controles de ventana (T15c): ganchos WinEvent solo con algún widget cargado
        _recycleBin = new RecycleBinWatcher(post); // Papelera (T15c): aviso del shell solo con el widget o su panel escuchando
        _desktops = new VirtualDesktopWatcher(post); // Escritorios virtuales (T15c): registro vigilado y API interna solo con el widget cargado
        _weather = new WeatherService(post); // Clima (T15d): pide a Open-Meteo cada 30 min solo con la vista cargada y la barra visible
        _pomodoro = new PomodoroService(); // Pomodoro (T15d2): un DispatcherTimer solo mientras corre; el estado sobrevive a reconstruir las vistas
        _notes = new NotesStore(); // Notas (T15d2b): notes.json se lee al primer uso y se guarda en segundo plano; sin timers
        _dnd = new DoNotDisturbWatcher(post); // No molestar (T15d3): evento público de WinRT solo con el widget cargado; la API interna solo al leer el perfil o alternar
        _notifications = new NotificationCountWatcher(post); // Notificaciones (T17d): suscripción WNF solo con el widget cargado
        _updates = new UpdateService(post); // Actualizaciones (T17f): comprueba cada 6 h solo con la vista cargada y la barra visible; en línea solo a pedido
        _wallpaper = new WallpaperService(); // Fondos de pantalla (T17g): hilo COM propio solo al primer uso; sin timers
        _network = new NetworkStatusWatcher(post);
        _power = new PowerStatusWatcher(post);
        _wifi = new WifiService();
        _media = new MediaWatcher(post, _appShell); // multimedia (T10a): escucha al sistema solo mientras el widget o su panel lo escuchan
        StartupTrace.Mark("servicios");
        _host.ShellStarted += shell =>
        {
            if (shell.Tasks is { } tasks) _tasks?.AttachWindows(tasks);
            else Log.Warn("tareas: ManagedShell no trae el servicio de ventanas; el widget solo muestra las fijadas");
            if (shell.NotificationArea is { } area) _tray?.Attach(area);
            else Log.Warn("bandeja: ManagedShell no trae el área de notificación; el widget queda vacío");
        };
        _bar = new BarController(_window, _host, _settings, _theme, monitor, _tasks, _tray, _audio, _mic, _brightness, _bluetooth, _powerPlan, _language, _foreground, _recycleBin, _desktops, _weather, _pomodoro, _notes, _dnd, _notifications, _updates, _wallpaper, _network, _power, _wifi, _media,
            openSettings: () => OpenSettings(SettingsPage.General),
            openWidgetSettings: id => OpenSettings(SettingsPage.Widgets, id),
            restoreTaskbar: () => Dispatcher.BeginInvoke(new Action(() => BeginShutdown("menú: restaurar la barra de Windows"))));
        StartupTrace.Mark("controlador");
        // Recorte de memoria 30 s después de la última interacción (SPEC §Presupuesto); también tras el arranque y al cerrar ventanas propias.
        _trimmer = new MemoryTrimmer(Dispatcher);
        _bar.BusyChanged += busy => { if (busy) _trimmer.Busy(); else if (_settingsWindow is null && _onboardingWindow is null) _trimmer.Idle(); };

        // Cambios en vivo: settings.json y theme.json (el pipe reload-theme llega por OnPipeCommand).
        _live = new ConfigWatcher(Dispatcher, _settings, reloadTheme: _theme.Reload, settingsReloaded: ApplyReloadedSettings);
        _live.Start();
        // Tras el primer render: Loaded + ContextIdle (ContentRendered no se dispara en una ventana sin contenido).
        _window.Loaded += (_, _) =>
        {
            StartupTrace.Mark("Loaded");
            Dispatcher.BeginInvoke(new Action(OnFirstRender), DispatcherPriority.ContextIdle);
        };

        _pipeCts = new CancellationTokenSource();
        _ = ControlPipe.RunServerAsync(OnPipeCommand, _pipeCts.Token);

        StartupTrace.Mark("Show");
        _window.Show();
        StartupTrace.Mark("Show listo");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Red final: cualquier camino que llegue acá sin haber pasado por el apagado limpio también restaura.
        StopPipe();
        _host?.RestoreAll(deleteState: true, "Application.Exit");
        Log.Info("ZeroBar terminó");
        base.OnExit(e);
    }

    /// <summary>settings.json cambió desde afuera: <c>SettingsStore.Load</c> no avisa, así que se reaplica ventana/AppBar y se redibuja.</summary>
    private void ApplyReloadedSettings()
    {
        if (_quitting != 0) return;
        _host?.RequestLayout();
        _bar?.RequestRender();
        _tasks?.ReloadPins();
        _tray?.ReloadSettings();
    }

    /// <summary>
    /// Abre la ventana de Configuración: una sola instancia (si ya existe se trae al frente, restaurada si estaba minimizada). Se crea al
    /// abrirla y se suelta al cerrarla. Hilo de UI.
    /// </summary>
    /// <param name="focusWidget">Widget a dejar elegido en la página Widgets (lo pide un widget sin configurar al hacerle clic).</param>
    private void OpenSettings(SettingsPage page, string? focusWidget = null)
    {
        if (_quitting != 0 || _settings is null) return;
        EnsureControlStyles();
        if (_settingsWindow is { } open)
        {
            open.BringToFront();
            if (focusWidget is not null) _settingsCtx?.RequestFocusWidget(focusWidget); // antes de navegar: si la página se crea ahora, lo toma al crearse
            if (page != SettingsPage.General) open.NavigateTo(page);
            return;
        }
        SettingsWindow? window = null;
        var ctx = new SettingsContext(_settings, Dispatcher, ApplyLiveSettings,
            reopen: p => Dispatcher.BeginInvoke(new Action(() =>
            {
                // Cerrar guarda lo pendiente (Closed); recién entonces se abre la nueva, ya con el idioma nuevo.
                window?.Close();
                OpenSettings(p);
            })),
            restoreAndExit: () => Dispatcher.BeginInvoke(new Action(() => BeginShutdown("configuración: restaurar la barra de Windows"))),
            theme: _theme!, monitor: new PrimaryMonitor(),
            fileIcon: (path, size) => _tasks is { } tasks ? tasks.LoadFileIconAsync(path, size) : Task.FromResult<System.Windows.Media.ImageSource?>(null));
        if (focusWidget is not null) ctx.RequestFocusWidget(focusWidget); // la página Widgets lo toma al crearse
        _settingsCtx = ctx;
        window = new SettingsWindow(ctx, page);
        _settingsWindow = window;
        _trimmer?.Busy();
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_settingsWindow, window))
            {
                _settingsWindow = null;
                _settingsCtx = null;
            }
            TrimIfNoWindows();
        };
        window.Show();
        window.Activate();
    }

    /// <summary>
    /// Un cambio hecho desde la Configuración (ya en memoria; <c>ShellHost</c> reposiciona por <c>SettingsStore.Changed</c>): redibuja.
    /// Más liviano que <see cref="ApplyReloadedSettings"/>: no recarga fijadas ni bandeja, que la Configuración no toca.
    /// </summary>
    private void ApplyLiveSettings()
    {
        if (_quitting != 0) return;
        _bar?.RequestRender();
    }

    private bool _controlStyles;

    /// <summary>
    /// Tema y estilos de controles de Wpf.Ui (menús contextuales, Configuración, bienvenida). Cargarlos en App.xaml y aplicarles el tema
    /// costaba ~150 ms antes del primer render (medido 2026-12-07) y la barra no los usa: se agregan en reposo tras el primer render, o antes si algo los pide.
    /// </summary>
    internal void EnsureControlStyles()
    {
        if (_controlStyles) return;
        _controlStyles = true;
        try
        {
            var clock = Stopwatch.StartNew();
            Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Dark });
            Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
            _theme?.EnableWpfUi();
            Log.Info($"estilos de Wpf.Ui cargados ({clock.ElapsedMilliseconds} ms)");
        }
        catch (Exception ex)
        {
            Log.Error("no se pudieron cargar los estilos de Wpf.Ui", ex);
        }
    }

    private void OnFirstRender()
    {
        if (_quitting != 0) return;
        Log.Info($"primer render ({(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms desde el inicio del proceso)");
        StartupTrace.Mark("primer render");
        try
        {
            _host!.Start(_window!.Handle);
            StartupTrace.Mark("shell");
            _tasks?.ReloadPins();
            StartupTrace.Mark("fijadas");
            StartupTrace.Flush();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(EnsureControlStyles));
            _trimmer?.Idle(); // primer recorte 30 s después del arranque
            if (!_settings!.Current.General.OnboardingShown)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ShowOnboarding));
#if DEBUG
            CrashSimulator.ArmFromEnvironment(Dispatcher);
#endif
        }
        catch (Exception ex)
        {
            // Falló el arranque del shell: salir limpio (restaura lo que se hubiera alcanzado a hacer).
            Log.Error("falló el arranque del shell host", ex);
            BeginShutdown("fallo de arranque");
        }
    }

    /// <summary>Bienvenida del primer arranque: no modal, centrada en la pantalla principal; se programa en ApplicationIdle para no demorar la toma de control.</summary>
    private void ShowOnboarding()
    {
        if (_quitting != 0 || _settings is null || _onboardingWindow is not null) return;
        EnsureControlStyles();
        var window = new OnboardingWindow(_settings, () => OpenSettings(SettingsPage.General));
        _onboardingWindow = window;
        _trimmer?.Busy();
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_onboardingWindow, window)) _onboardingWindow = null;
            TrimIfNoWindows();
        };
        Log.Info("bienvenida: mostrada");
        window.Show();
        window.Activate();
    }

    /// <summary>Cerrada una ventana propia: programa el recorte de memoria si no queda ninguna abierta.</summary>
    private void TrimIfNoWindows()
    {
        if (_settingsWindow is null && _onboardingWindow is null) _trimmer?.Idle();
    }

    private void OnPipeCommand(PipeCommand command)
    {
        switch (command)
        {
            case QuitCommand:
                Dispatcher.BeginInvoke(new Action(() => BeginShutdown("comando quit")));
                break;
            case ShowSettingsCommand:
                Log.Info("pipe: show-settings recibido");
                Dispatcher.BeginInvoke(new Action(() => OpenSettings(SettingsPage.General)));
                break;
            case ReloadThemeCommand:
                Log.Info("pipe: reload-theme recibido");
                Dispatcher.BeginInvoke(new Action(() => _theme?.Reload()));
                break;
        }
    }

    // ---- Caminos de salida (SPEC §Invariante de seguridad) ----

    private void InstallExitPaths()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Error("DispatcherUnhandledException", e.Exception);
            e.Handled = true;
            CrashExit(onUiThread: true);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error($"AppDomain.UnhandledException (terminating={e.IsTerminating})", e.ExceptionObject as Exception);
            CrashExit(onUiThread: Dispatcher.CheckAccess());
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Warn("TaskScheduler.UnobservedTaskException (no mata el proceso)", e.Exception);
            e.SetObserved();
        };
        SessionEnding += (_, e) => BeginShutdown($"fin de sesión ({e.ReasonSessionEnding})");
    }

    /// <summary>Apagado limpio, en el hilo de UI. Idempotente.</summary>
    private void BeginShutdown(string reason)
    {
        if (Interlocked.Exchange(ref _quitting, 1) == 1) return;
        Log.Info($"apagado limpio: {reason}");
        SafeSteps.Run(
        [
            ("detener el pipe", StopPipe),
            ("detener los watchers", () => _live?.Dispose()),
            ("detener el recorte de memoria", () => _trimmer?.Stop()),
            ("detener el diagnóstico del hilo de UI", () => _stalls?.Stop()),
            ("cerrar la Configuración", () => _settingsWindow?.Close()), // guarda lo pendiente antes de restaurar
            ("cerrar la bienvenida", () => _onboardingWindow?.CloseWithoutSaving()),
            ("detener el auto-ocultar", () => _bar?.StopAutoHide()),
            // Antes de restaurar: sin más eventos de ManagedShell sobre la fuente de ventanas cuando RestoreAll destruye el ShellManager.
            ("soltar las tareas", () => _tasks?.Dispose()),
            // Antes de restaurar, por lo mismo: sin más eventos de la bandeja de ManagedShell ni del registro (espera y evento liberados).
            ("soltar la bandeja", () => _tray?.Dispose()),
            ("soltar el audio", () => _audio?.Dispose()),
            ("soltar el micrófono", () => _mic?.Dispose()),
            ("soltar el brillo", () => _brightness?.Dispose()),
            ("soltar Bluetooth", () => _bluetooth?.Dispose()),
            ("soltar el plan de energía", () => _powerPlan?.Dispose()),
            ("soltar el idioma", () => _language?.Dispose()),
            ("soltar la ventana activa", () => _foreground?.Dispose()),
            ("soltar la Papelera", () => _recycleBin?.Dispose()),
            ("soltar los escritorios virtuales", () => _desktops?.Dispose()),
            ("soltar el clima", () => _weather?.Dispose()),
            ("soltar el Pomodoro", () => _pomodoro?.Dispose()),
            ("guardar las notas", () => _notes?.Dispose()),
            ("soltar No molestar", () => _dnd?.Dispose()),
            ("soltar las notificaciones", () => _notifications?.Dispose()),
            ("soltar las actualizaciones", () => _updates?.Dispose()),
            ("soltar los fondos de pantalla", () => _wallpaper?.Dispose()),
            ("soltar la red", () => _network?.Dispose()),
            ("soltar el Wi-Fi", () => _wifi?.Dispose()),
            ("soltar la batería", () => _power?.Dispose()),
            ("soltar la multimedia", () => _media?.Dispose()), // antes del shell de apps: puede estar resolviendo un nombre
            ("soltar el shell de apps", () => _appShell?.Dispose()),
            ("soltar las jump lists", () => _jumpLists?.Dispose()),
            ("restaurar", () => _host?.RestoreAll(deleteState: true, reason)),
            ("cerrar la ventana de fondo", () => _bar?.CloseBackdrop()), // antes que la barra: es su dueña
            ("cerrar la ventana", () => _window?.CloseForShutdown()),
            ("Shutdown", Shutdown),
        ], f => Log.Error($"apagado: falló el paso '{f.Name}'", f.Error));
    }

    /// <summary>
    /// Crash: restaurar paso por paso (sin borrar el archivo de estado: lo hace el watchdog) y salir con <see cref="Environment.Exit"/>;
    /// si no, el proceso queda vivo y su Shell_TrayWnd falso cuelga las llamadas SHAppBarMessage de otras apps.
    /// </summary>
    private void CrashExit(bool onUiThread)
    {
        if (Interlocked.Exchange(ref _crashing, 1) == 1) Thread.Sleep(Timeout.Infinite); // otro hilo ya está saliendo
        try
        {
            if (onUiThread) _host?.RestoreAll(deleteState: false, "excepción no manejada");
            else _host?.RestoreNativeOnly();
        }
        catch (Exception ex)
        {
            Log.Error("falló la restauración de emergencia", ex);
        }
        Log.Error($"saliendo con código {CrashExitCode}");
        Environment.Exit(CrashExitCode);
    }

    private void StopPipe()
    {
        try { _pipeCts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }
}
