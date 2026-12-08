using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ZeroBar.App.Shell;
using ZeroBar.App.Tasks;
using ZeroBar.App.Theming;
using ZeroBar.App.Tray;
using ZeroBar.App.Widgets;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;
using ZeroBar.Platform.Composition;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Bar;

/// <summary>
/// Arma lo que se ve en <see cref="BarWindow"/> a partir de los ajustes, el tema y el ancho medido de las zonas: superficies,
/// contenido, región y animación de ancho (SPEC §Bordes dinámicos, docs/SPIKE-render.md). Toda la geometría sale de
/// <see cref="BarGeometry"/>; las decisiones puras (qué superficie se anima, qué región aplicar) son de Core
/// (<see cref="SurfaceTransitions"/>, <see cref="RegionPlan"/>). No mueve la ventana: eso es de <see cref="ShellHost"/>, que avisa
/// con <see cref="ShellHost.LayoutApplied"/>. Hilo de UI. Recalcula a lo sumo una vez por tanda (flag + prioridad Background).
/// </summary>
public sealed class BarController
{
    private readonly BarWindow _window;
    private readonly ShellHost _host;
    private readonly SettingsStore _settings;
    private readonly ThemeService _theme;
    private readonly IPrimaryMonitor _monitor;
    private readonly BarContextMenu _menu;
    private readonly TasksModel _tasks;
    private readonly WidgetServices _services;
    private int _holds;
    private readonly Dictionary<int, SurfaceView> _views = [];
    private readonly Dictionary<BarZone, ZonePanel> _panels = [];

    private BarLayout? _layout;
    private AppearanceSettings? _appearance;
    private int _builtHeight = -1;
    private Lang? _builtLang;
    private readonly AutoHideController _autoHide;
    private IReadOnlyList<HitRegion> _desired = []; // la región que pide el layout (antes del auto-ocultar)
    private IReadOnlyList<HitRegion> _region = [];  // la aplicada de verdad
    private bool _regionSet;
    private IReadOnlyList<HitRegion>? _endRegion;
    private bool _queued;
    private int _token, _pending;
    private (double Monitor, double Window)? _loggedScales;

    // Acrílico/Mica: la ventana de composición de atrás existe solo mientras el fondo efectivo es Acrílico o Mica (no con Sólido ni Transparente).
    private BackdropWindow? _backdrop;
    private bool _micaAvailable = BackdropCompositor.IsMicaSupported;
    private bool _compositionBroken, _shutdown;
    private (Backdrop Requested, Backdrop Effective, string? Reason)? _loggedBackdrop;

    public BarController(BarWindow window, ShellHost host, SettingsStore settings, ThemeService theme, IPrimaryMonitor monitor,
        TasksModel tasks, TrayModel tray, AudioEndpointWatcher audio, AudioEndpointWatcher mic, BrightnessService brightness, BluetoothWatcher bluetooth, PowerPlanWatcher powerPlan, InputLanguageWatcher language, ForegroundWindowWatcher foreground, RecycleBinWatcher recycleBin, VirtualDesktopWatcher desktops, WeatherService weather, PomodoroService pomodoro, NotesStore notes, DoNotDisturbWatcher doNotDisturb, NotificationCountWatcher notifications, UpdateService updates, WallpaperService wallpaper, NetworkStatusWatcher network, PowerStatusWatcher power, WifiService wifi,
        MediaWatcher media, Action openSettings, Action<string> openWidgetSettings, Action restoreTaskbar)
    {
        _window = window;
        _host = host;
        _settings = settings;
        _theme = theme;
        _monitor = monitor;
        _tasks = tasks;
        _menu = new BarContextMenu(openSettings, restoreTaskbar);
        _autoHide = new AutoHideController(window, () => ApplyRegion(_desired));
        // Todo menú o popup (el del área vacía y los de los widgets) retiene el auto-ocultar con la misma cuenta.
        _menu.OpenChanged += Hold;
        _services = new WidgetServices
        {
            Tasks = tasks,
            Tray = tray,
            Audio = audio,
            Mic = mic,
            Brightness = brightness,
            Bluetooth = bluetooth,
            PowerPlan = powerPlan,
            Language = language,
            Foreground = foreground,
            RecycleBin = recycleBin,
            Desktops = desktops,
            Weather = weather,
            Pomodoro = pomodoro,
            Notes = notes,
            DoNotDisturb = doNotDisturb,
            Notifications = notifications,
            Updates = updates,
            Wallpaper = wallpaper,
            OpenWidgetSettings = openWidgetSettings,
            SetWidgetSettings = (id, pairs) => _settings.Update(s => s with { Zones = pairs.Aggregate(s.Zones, (z, kv) => ZoneLayout.SetWidgetSetting(z, id, kv.Key, kv.Value)) }),
            Network = network,
            Power = power,
            Wifi = wifi,
            Media = media,
            IsBarHidden = () => _autoHide.IsHidden,
            HoldBar = Hold,
            BringBarToForeground = () => NativeWindow.BringToForeground(_window.Handle),
            BarHandle = () => _window.Handle,
            RequestRender = RequestRender,
            Edge = () => _settings.Current.Appearance.Normalized().Position,
            WhenZeroStartClosed = () => _settings.Current.General.WhenZeroStartClosed,
            Animations = () => SurfaceTransitions.DurationMs(_settings.Current.Appearance.Normalized().Animations, SystemParameters.ClientAreaAnimation) > 0,
        };
        Motion.Animations = _services.Animations; // las piezas estáticas (celdas, botones de los paneles) leen lo mismo
        _autoHide.HiddenChanged += _services.RaiseBarHiddenChanged; // el visualizer se detiene con la barra oculta

        foreach (BarZone zone in new[] { BarZone.Left, BarZone.Center, BarZone.Right })
        {
            var panel = new ZonePanel(zone) { Visibility = Visibility.Hidden };
            panel.SizeChanged += (_, _) => RequestRender();
            _panels[zone] = panel;
            _window.ContentCanvas.Children.Add(panel);
        }

        _window.Loaded += (_, _) => RequestRender();
        _window.DpiChanged += (_, _) =>
        {
            RequestRender();
            _tasks.ReloadPins(); // los íconos de las fijadas se piden a 24 × escala
        };
        _window.InputRoot.MouseRightButtonUp += OnRightClick;
        _window.InputRoot.MouseEnter += (_, _) => BusyChanged?.Invoke(true);
        _window.InputRoot.MouseLeave += (_, _) => { if (_holds == 0) BusyChanged?.Invoke(false); };
        _host.LayoutApplied += RequestRender;
        _theme.Changed += RequestRender;
    }

    /// <summary>Pide recalcular y redibujar (una sola vez por tanda de cambios).</summary>
    public void RequestRender()
    {
        if (_queued) return;
        _queued = true;
        _window.Dispatcher.BeginInvoke(new Action(() =>
        {
            _queued = false;
            try { Render(); }
            catch (Exception ex) { Log.Error("no se pudo dibujar la barra", ex); }
        }), DispatcherPriority.Background);
    }

    // ---- Menú del área vacía ----

    /// <summary>
    /// Un menú o popup se abrió (true) o se cerró (false). Lleva la cuenta de los abiertos: el auto-ocultar solo vuelve a poder esconder
    /// la barra cuando no queda ninguno. Cada fuente manda sus transiciones una vez; la cuenta no baja de cero.
    /// </summary>
    private void Hold(bool open)
    {
        bool wasHeld = _holds > 0;
        _holds = Math.Max(0, _holds + (open ? 1 : -1));
        _autoHide.SetHeld(_holds > 0);
        if (wasHeld != _holds > 0) BusyChanged?.Invoke(_holds > 0);
    }

    /// <summary>
    /// La barra empieza (true) o termina (false) una interacción: puntero encima, o un popup/menú suyo abierto. Para el recorte de
    /// memoria (SPEC §Presupuesto). Con un popup abierto, salir con el puntero no cuenta como fin.
    /// </summary>
    public event Action<bool>? BusyChanged;

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled) return; // un widget con su propio menú lo marcó
        e.Handled = true;
        // La barra es WS_EX_NOACTIVATE y nunca queda en primer plano: sin esto el menú no recibe Esc ni se entera de un clic afuera
        // (la captura del mouse solo ve clics en otras ventanas si su hilo es el del primer plano). Como con TrackPopupMenu en la bandeja.
        NativeWindow.BringToForeground(_window.Handle);
        _menu.Show(_window.InputRoot);
    }

    // ---- Dibujo ----

    private void Render()
    {
        if (!_window.IsLoaded || _window.Handle == 0) return;

        AppearanceSettings a = _settings.Current.Appearance.Normalized();
        MonitorInfo monitor = _monitor.Get();
        double scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        LogScales(monitor.Scale, scale);

        Backdrop backdrop = ResolveBackdrop(_theme.Palette(a), a, scale, out bool freshBackdrop);
        BarPalette palette = _theme.Palette(a, backdrop); // el relleno depende del fondo que se dibuja de verdad
        BarResources.ApplyFlyout(palette, backdrop, a); // fondo y sombra de los paneles (se leen al abrirlos)
        EnsureWidgets(_settings.Current.Zones, a.Height);
        ApplyLegibilityShadow(backdrop); // después de armar los widgets: las vistas nuevas también la reciben
        SyncTasks();
        SyncTray();
        ZoneWidths widths = MeasureZones();
        BarGeometryInput input = FitTasks(new BarGeometryInput(monitor.Rect, monitor.Scale, a, widths));
        BarLayout layout = BarGeometry.Compute(input);

        int duration = SurfaceTransitions.DurationMs(a.Animations, SystemParameters.ClientAreaAnimation);
        bool continuous = _layout is not null && _appearance?.Mode == a.Mode && _layout.Window == layout.Window;
        var changes = SurfaceTransitions.Diff(_layout?.Surfaces ?? [], layout.Surfaces, animate: duration > 0 && continuous);
        bool animated = changes.Any(c => c.Kind is SurfaceChangeKind.Resize or SurfaceChangeKind.Appear or SurfaceChangeKind.Disappear);

        bool wasAnimating = _pending > 0; // llegó un cambio con otra animación a mitad
        int token = ++_token;
        _pending = 0;
        // Sólido y Transparente: WPF dibuja relleno y contorno (Transparente con el relleno a baja opacidad, incluso alfa 0: el pincel sigue
        // recibiendo clics). Acrílico/Mica: WPF no dibuja nada (el transparente sí recibe clics) y todo va en composición.
        var paint = backdrop is Backdrop.Solid or Backdrop.Transparent
            ? new Paint(BarResources.ToBrush(palette.Background), BarResources.ToBrush(palette.Outline), a.OutlineWidth)
            : new Paint(Brushes.Transparent, Brushes.Transparent, 0);
        // La composición recibe los mismos cambios, en el mismo momento que las animaciones de WPF. Una ventana de fondo recién creada
        // arranca con las superficies finales (sin animar) y recién desde el próximo cambio se anima.
        BackdropCompositor? composition = _backdrop is null ? null : _backdrop.Compositor;
        if (freshBackdrop && composition is not null)
        {
            foreach (var s in layout.Surfaces) composition.Place(SurfaceKeys.Of(s.Zone), s.Rect, s.Radius, 0, animate: false, fadeIn: false);
            composition = null;
        }
        foreach (var change in changes) ApplyChange(change, paint, scale, duration, token, composition);
        PlaceContent(layout, scale);
        SyncStartAnchor();

        // Auto-ocultar: la composición vigente arranca en la posición actual; después, modo, borde y zona nuevos (puede deslizar).
        _autoHide.SetComposition(_backdrop?.Compositor);
        _autoHide.Update(layout, a, scale);

        var plan = RegionPlan.Create(_desired, layout.HitRegions, animated || wasAnimating);
        ApplyRegion(plan.Start);
        _endRegion = plan.End;

        _layout = layout;
        _appearance = a;
        if (_pending == 0) Finish(token); // sin animaciones en curso: nada que esperar
    }

    private void LogScales(double monitor, double window)
    {
        if (_loggedScales == (monitor, window) || Math.Abs(monitor - window) < 0.001) return;
        _loggedScales = (monitor, window);
        Log.Warn($"la escala de la ventana ({window:0.###}) difiere de la del monitor principal ({monitor:0.###}); las coordenadas WPF usan la de la ventana");
    }

    // ---- Widgets y medidas ----

    // Las vistas se recrean solo si algo que las afecta cambió: el alto, el idioma (los textos se resuelven al construirlas) o, en una
    // zona, el orden, el tipo, el id o los ajustes propios de algún widget (ZoneLayout.SameWidgets). Lo demás (sliders de apariencia,
    // tema) no las toca.
    private void EnsureWidgets(ZoneSettings zones, int barHeight)
    {
        var context = new WidgetContext(barHeight, _services);
        bool all = barHeight != _builtHeight || _builtLang != L.Current;
        foreach (var (zone, panel) in _panels)
        {
            if (!all && ZoneLayout.SameWidgets(panel.Built, zones[zone])) continue;
            panel.Rebuild(zones[zone], context);
        }
        _builtHeight = barHeight;
        _builtLang = L.Current;
    }

    /// <summary>Ancho natural de cada zona en DIPs (= píxeles lógicos). Los paneles del Canvas se miden sin límite.</summary>
    private ZoneWidths MeasureZones()
    {
        foreach (var panel in _panels.Values) panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new ZoneWidths(
            _panels[BarZone.Left].DesiredSize.Width,
            _panels[BarZone.Center].DesiredSize.Width,
            _panels[BarZone.Right].DesiredSize.Width);
    }

    /// <summary>El widget de tareas toma la lista de botones vigente antes de medir (los cambios de estructura se aplican acá, no antes).</summary>
    private void SyncTasks()
    {
        foreach (var panel in _panels.Values)
            foreach (TasksView view in panel.Children.OfType<TasksView>()) view.Sync();
    }

    /// <summary>El widget de bandeja pone el chevron del desplegable según el borde actual (puede cambiar sin recrear las vistas).</summary>
    private void SyncTray()
    {
        foreach (var panel in _panels.Values)
            foreach (TrayView view in panel.AllViews().OfType<TrayView>()) view.Sync();
    }

    /// <summary>
    /// Los widgets ya están en su slot: el botón Zero vuelve a publicar su anclaje (<see cref="StartAnchorCache"/>) para que ZeroStart
    /// se abra en el mismo lugar con la tecla Windows. Es lo único que mueve el botón en pantalla (ranuras, borde, DPI y monitor pasan
    /// siempre por un render), y cada render ya es una tanda; la animación de las superficies no lo mueve.
    /// </summary>
    private void SyncStartAnchor()
    {
        foreach (var panel in _panels.Values)
            foreach (StartView view in panel.AllViews().OfType<StartView>()) view.RefreshAnchor();
    }

    /// <summary>
    /// Comprime las tareas (único widget que se comprime) al espacio que deja la geometría: sus botones primero a íconos solos y después
    /// con desborde. Con el ancho de las demás zonas ya medido, <see cref="ZoneLayout.FitTasks(BarGeometryInput, BarZone, double, TasksMeasure)"/>
    /// da el ajuste y el input con el ancho final de la zona; la vista se ajusta y su panel se vuelve a medir. El resto de la zona
    /// (<c>rest</c>) es el ancho del panel sin las tareas, así que no depende del ajuste anterior.
    /// </summary>
    private BarGeometryInput FitTasks(BarGeometryInput input)
    {
        foreach (var (zone, panel) in _panels)
        {
            TasksView? view = panel.Children.OfType<TasksView>().FirstOrDefault();
            if (view is null) continue;
            double rest = Math.Max(0, panel.DesiredSize.Width - view.DesiredSize.Width);
            var (fit, fitted) = ZoneLayout.FitTasks(input, zone, rest, view.MeasureInfo);
            view.ApplyFit(fit);
            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); // no hace nada si el ajuste no cambió nada
            input = fitted;
        }
        return input;
    }

    /// <summary>Cada panel en su slot: Left a la izquierda, Center centrado, Right a la derecha; centrado vertical. No se anima.</summary>
    private void PlaceContent(BarLayout layout, double scale)
    {
        foreach (var (zone, panel) in _panels)
        {
            var slot = layout.Slots.FirstOrDefault(s => s.Zone == zone);
            if (slot is null)
            {
                panel.Visibility = Visibility.Hidden; // Hidden, no Collapsed: sigue midiendo su ancho natural
                continue;
            }
            double x = slot.Rect.X / scale, w = slot.Rect.Width / scale, natural = panel.DesiredSize.Width;
            double left = zone switch
            {
                BarZone.Left => x,
                BarZone.Right => x + w - natural,
                _ => x + (w - natural) / 2,
            };
            panel.Height = slot.Rect.Height / scale;
            Canvas.SetLeft(panel, left);
            Canvas.SetTop(panel, slot.Rect.Y / scale);
            panel.Visibility = Visibility.Visible;
        }
    }

    // ---- Superficies y animación ----

    private readonly record struct Paint(Brush Background, Brush Outline, double OutlineWidth);

    private void ApplyChange(SurfaceChange change, Paint paint, double scale, int duration, int token, BackdropCompositor? composition)
    {
        int key = SurfaceKeys.Of(change.Zone);
        _views.TryGetValue(key, out SurfaceView? view);

        if (change.To is null)
        {
            if (view is null) return;
            if (change.Kind == SurfaceChangeKind.Disappear)
            {
                view.Target = null;
                composition?.Fade(key, duration);
                Animate(view, UIElement.OpacityProperty, 0, duration, token);
            }
            else
            {
                Remove(view);
                composition?.Remove(key);
                _views.Remove(key); // si no, una superficie que vuelve con la misma clave reusaría una vista fuera del Canvas
            }
            return;
        }

        bool isNew = view is null;
        if (view is null)
        {
            view = new SurfaceView(key);
            _window.SurfaceCanvas.Children.Add(view);
            _views[key] = view;
        }
        view.Target = change.To;
        view.Paint(paint.Background, paint.Outline, paint.OutlineWidth);

        switch (change.Kind)
        {
            case SurfaceChangeKind.Resize when !isNew:
                AnimateRect(view, change.To, scale, duration, token);
                composition?.Place(key, change.To.Rect, change.To.Radius, duration, animate: true, fadeIn: false);
                break;
            case SurfaceChangeKind.Appear when isNew:
                SnapRect(view, change.To, scale);
                view.Opacity = 0;
                Animate(view, UIElement.OpacityProperty, 1, duration, token);
                composition?.Place(key, change.To.Rect, change.To.Radius, duration, animate: false, fadeIn: true);
                break;
            case SurfaceChangeKind.Appear:
                // Reaparece una isla que se estaba desvaneciendo: vuelve desde donde está.
                AnimateRect(view, change.To, scale, duration, token);
                Animate(view, UIElement.OpacityProperty, 1, duration, token);
                composition?.Place(key, change.To.Rect, change.To.Radius, duration, animate: true, fadeIn: true);
                break;
            case SurfaceChangeKind.None when duration > 0 && view.HasAnimatedProperties:
                // Había una animación a mitad hacia este mismo destino: se retoma desde donde está bajo la tanda nueva.
                AnimateRect(view, change.To, scale, duration, token);
                Animate(view, UIElement.OpacityProperty, 1, duration, token);
                composition?.Place(key, change.To.Rect, change.To.Radius, duration, animate: true, fadeIn: true);
                break;
            default:
                SnapRect(view, change.To, scale);
                // Sin cambio (None) no se toca la composición: un Snap cortaría una animación suya que todavía corre.
                if (change.Kind != SurfaceChangeKind.None) composition?.Place(key, change.To.Rect, change.To.Radius, 0, animate: false, fadeIn: false);
                break;
        }
    }

    private static void SnapRect(SurfaceView view, BarSurface s, double scale)
    {
        ClearAnimations(view);
        SetRect(view, s, scale);
        view.Opacity = 1;
    }

    private static void SetRect(SurfaceView view, BarSurface s, double scale)
    {
        Canvas.SetLeft(view, s.Rect.X / scale);
        view.Width = s.Rect.Width / scale;
        SetBand(view, s, scale);
    }

    // Lo que no se anima: arriba, alto y radio.
    private static void SetBand(SurfaceView view, BarSurface s, double scale)
    {
        Canvas.SetTop(view, s.Rect.Y / scale);
        view.Height = s.Rect.Height / scale;
        view.CornerRadius = new CornerRadius(s.Radius / scale);
    }

    private void AnimateRect(SurfaceView view, BarSurface s, double scale, int duration, int token)
    {
        SetBand(view, s, scale);
        Animate(view, FrameworkElement.WidthProperty, s.Rect.Width / scale, duration, token);
        Animate(view, Canvas.LeftProperty, s.Rect.X / scale, duration, token);
    }

    /// <summary>
    /// Anima <paramref name="property"/> hasta <paramref name="to"/> (150 ms, CubicEase EaseOut) desde su valor actual:
    /// <see cref="HandoffBehavior.SnapshotAndReplace"/> toma lo que se ve ahora aunque haya otra animación en curso.
    /// </summary>
    private void Animate(SurfaceView view, DependencyProperty property, double to, int duration, int token)
    {
        var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(duration))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        _pending++;
        animation.Completed += (_, _) =>
        {
            if (token != _token) return; // otra tanda tomó el control
            if (--_pending == 0) Finish(token);
        };
        view.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private static void ClearAnimations(SurfaceView view)
    {
        view.BeginAnimation(FrameworkElement.WidthProperty, null);
        view.BeginAnimation(Canvas.LeftProperty, null);
        view.BeginAnimation(UIElement.OpacityProperty, null);
    }

    private static void Remove(SurfaceView view)
    {
        ClearAnimations(view);
        if (view.Parent is Panel parent) parent.Children.Remove(view);
    }

    /// <summary>Terminó la tanda: valores finales sin animación, se quitan las islas desvanecidas y se aplica la región final.</summary>
    private void Finish(int token)
    {
        if (token != _token) return;
        double scale = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        foreach (var view in _views.Values.ToArray())
        {
            if (view.Target is null)
            {
                Remove(view);
                _views.Remove(view.Key);
                continue;
            }
            // Primero el valor final local y después se suelta la animación: sin parpadeo.
            Canvas.SetLeft(view, view.Target.Rect.X / scale);
            view.Width = view.Target.Rect.Width / scale;
            view.Opacity = 1;
            ClearAnimations(view);
        }
        _backdrop?.Compositor.Prune(_views.Keys); // las islas que terminaron de desvanecerse
        if (_endRegion is { } end)
        {
            _endRegion = null;
            ApplyRegion(end);
        }
    }

    // ---- Región ----

    /// <summary>
    /// Pide la región <paramref name="desired"/> del layout; lo que se aplica (a la barra y a la ventana de fondo) es lo que diga el
    /// auto-ocultar (<see cref="AutoHideController.Region"/>): la misma, la ventana entera o la franja del borde.
    /// </summary>
    private void ApplyRegion(IReadOnlyList<HitRegion> desired)
    {
        _desired = desired;
        IReadOnlyList<HitRegion> regions = _autoHide.Region(desired);
        if (_regionSet && _region.SequenceEqual(regions)) return;
        try
        {
            WindowRegion.Apply(_window.Handle, regions);
            _region = regions;
            _regionSet = true;
            _backdrop?.ApplyRegion(regions); // la ventana de fondo lleva la misma región (su propia HRGN)
        }
        catch (Exception ex)
        {
            Log.Error("no se pudo aplicar la región de la ventana", ex);
        }
    }

    // ---- Fondo: Sólido y Transparente (WPF) o Acrílico/Mica (ventana de composición de atrás) ----

    /// <summary>
    /// Decide el fondo efectivo (función pura <see cref="BackdropResolver"/> + lo que se descubre al crear la composición) y deja la
    /// ventana de fondo en consecuencia: la crea al pasar a Acrílico/Mica (<paramref name="fresh"/> = true), cambia de tipo y de estilo si
    /// ya existe, y la libera al volver a Sólido. Si no se puede, cae a Sólido y lo loguea.
    /// </summary>
    private Backdrop ResolveBackdrop(BarPalette palette, AppearanceSettings a, double scale, out bool fresh)
    {
        fresh = false;
        Backdrop requested = _theme.Backdrop;
        BackdropDecision decision = BackdropResolver.Resolve(requested, _theme.TransparencyEnabled, _micaAvailable);
        Backdrop effective = decision.Effective;
        string? reason = decision.FallbackReason;

        // Solo Acrílico y Mica usan la ventana de composición; Transparente se dibuja con WPF como Sólido (otra opacidad).
        if (effective is Backdrop.Acrylic or Backdrop.Mica && _shutdown) (effective, reason) = (Backdrop.Solid, "la barra se está cerrando");
        if (effective is Backdrop.Acrylic or Backdrop.Mica && _compositionBroken) (effective, reason) = (Backdrop.Solid, "la composición falló antes en esta sesión");

        if (effective is Backdrop.Solid or Backdrop.Transparent)
        {
            ReleaseBackdrop();
        }
        else
        {
            BackdropKind kind = effective == Backdrop.Mica ? BackdropKind.Mica : BackdropKind.Acrylic;
            // El trazo se ve en píxeles enteros (como el borde de WPF con UseLayoutRounding).
            var style = new BackdropStyle(palette.Tint, palette.Outline, (int)Math.Round(a.OutlineWidth * scale));
            if (_backdrop is null)
            {
                _backdrop = BackdropWindow.TryOpen(_window, kind, style, out BackdropFailure failure, out string? detail);
                if (_backdrop is null)
                {
                    if (failure == BackdropFailure.MicaUnavailable) _micaAvailable = false;
                    else _compositionBroken = true;
                    (effective, reason) = (Backdrop.Solid, failure == BackdropFailure.MicaUnavailable
                        ? $"Mica no disponible: {detail}" : $"no se pudo crear la composición: {detail}");
                }
                else
                {
                    fresh = true;
                    if (_regionSet) _backdrop.ApplyRegion(_region);
                }
            }
            else if (!_backdrop.Compositor.SetKind(kind))
            {
                _micaAvailable = false;
                ReleaseBackdrop();
                (effective, reason) = (Backdrop.Solid, "Mica no disponible: el compositor no dio el pincel");
            }
            else
            {
                _backdrop.Compositor.SetStyle(style);
            }
        }

        if (_loggedBackdrop != (requested, effective, reason))
        {
            _loggedBackdrop = (requested, effective, reason);
            Log.Info(reason is null
                ? $"fondo: {effective}"
                : $"fondo: {requested} pedido, se dibuja {effective} porque {reason}");
        }
        return effective;
    }

    /// <summary>
    /// Sombra de legibilidad solo con el fondo Transparente: un efecto congelado, la misma instancia en cada vista de widget
    /// (<see cref="WidgetView.SetLegibilityShadow"/>; los <see cref="SurfaceView"/> que pintan fondo y contorno no la llevan). Por vista y
    /// no por zona: un efecto sobre toda la zona la volvía a renderizar entera con cada cuadro del visualizer. Se quita en cualquier otro
    /// fondo y se cambia al pasar de oscuro a claro. Asignar la misma instancia no hace nada, así que repetirlo en cada render no cuesta.
    /// </summary>
    private void ApplyLegibilityShadow(Backdrop effective)
    {
        var shadow = effective == Backdrop.Transparent ? BarResources.LegibilityShadowFor(_theme.IsDark) : null;
        foreach (ZonePanel panel in _panels.Values)
            foreach (WidgetView view in panel.Children.OfType<WidgetView>())
                view.SetLegibilityShadow(shadow);
    }

    private void ReleaseBackdrop()
    {
        BackdropWindow? backdrop = _backdrop;
        _backdrop = null;
        backdrop?.Release();
    }

    /// <summary>
    /// Apagado limpio: suelta y cierra la ventana de fondo (si hay) antes de cerrar la barra, y no la vuelve a crear. Idempotente.
    /// </summary>
    public void CloseBackdrop()
    {
        _shutdown = true;
        _autoHide.SetComposition(null);
        ReleaseBackdrop();
    }

    /// <summary>Apagado limpio: suelta los hooks del auto-ocultar (<c>WhenTouched</c>) y su gracia. Idempotente.</summary>
    public void StopAutoHide() => _autoHide.Stop();
}
