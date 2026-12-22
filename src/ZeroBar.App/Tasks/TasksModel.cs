using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Tasks;
using ZeroBar.Platform.Apps;
using ZeroBar.Platform.Shell;
using ShellTasks = ManagedShell.WindowsTasks.Tasks;

namespace ZeroBar.App.Tasks;

/// <summary>
/// Estado del widget de tareas, compartido por todas sus vistas: las fijadas (de <c>settings.json</c>, o las de Windows si todavía no
/// se tocó nada), su resolución e ícono, las ventanas abiertas (<see cref="TaskWindowSource"/>) y la lista de botones que arma
/// <see cref="TaskList"/>. Todo por eventos: los cambios se agrupan en una sola recomputación por tanda
/// (<see cref="DispatcherPriority.Background"/> + un flag). Las cargas asíncronas (resolver, íconos) vuelven al hilo de UI antes de
/// tocar el estado y se descartan si <see cref="ReloadPins"/> volvió a llamarse (contador de generación). Hilo de UI.
/// </summary>
public sealed class TasksModel : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsStore _settings;
    private readonly IAppShell _shell;
    private readonly IJumpLists? _jumpLists;
    private readonly Func<bool> _isDark;
    private readonly Func<double> _dpiScale;
    private readonly Dictionary<string, ResolvedPin> _resolvedCache = [];
    private readonly Dictionary<string, ImageSource> _icons = [];

    private List<string> _openOrder = []; // orden de las abiertas sin fijar que armó el usuario; solo en memoria
    private IReadOnlyList<PinnedApp> _pins = [];
    private IReadOnlyList<ResolvedPin> _resolved = [];
    private TaskWindowSource? _source;
    private int _generation, _recomputeQueued;
    private bool _disposed;

    /// <param name="dpiScale">Escala de la ventana de la barra (los íconos de las fijadas se piden a 24 × escala).</param>
    /// <param name="jumpLists">Jump lists para el menú de los botones; sin ella el menú no las muestra.</param>
    /// <param name="isDark">Si el tema es oscuro (elige las variantes de tema de las imágenes de la jump list).</param>
    public TasksModel(Dispatcher dispatcher, SettingsStore settings, IAppShell shell, Func<double> dpiScale, IJumpLists? jumpLists = null,
        Func<bool>? isDark = null)
    {
        _jumpLists = jumpLists;
        _isDark = isDark ?? (() => true);
        _dispatcher = dispatcher;
        _settings = settings;
        _shell = shell;
        _dpiScale = dpiScale;
    }

    /// <summary>Los botones vigentes, fijadas primero. Cambia junto con <see cref="Changed"/>.</summary>
    public IReadOnlyList<TaskButton> Buttons { get; private set; } = [];

    /// <summary>Cambió la lista de botones o algo de ellos (ventanas, títulos, estados, íconos). Ya viene agrupado.</summary>
    public event Action? Changed;

    /// <summary>
    /// Rect en píxeles físicos de pantalla del botón de una ventana (para la animación de minimizar de Windows). Lo pone la vista que
    /// está en pantalla; null si no hay.
    /// </summary>
    public Func<long, PixelRect?>? RectProvider { get; set; }

    /// <summary>Conecta las ventanas abiertas del shell (ManagedShell). Si ya había una fuente, la suelta.</summary>
    public void AttachWindows(ShellTasks tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (_disposed) return;
        TaskWindowSource? old = _source;
        _source = null;
        old?.Dispose();

        var source = new TaskWindowSource(tasks) { ButtonRect = handle => RectProvider?.Invoke(handle), ResolveAppName = _shell.ResolveAppNameAsync };
        source.Changed += ScheduleRecompute;
        _source = source;
        ScheduleRecompute();
    }

    /// <summary>
    /// Vuelve a leer las fijadas (de <c>settings.json</c>; si todavía no hay lista propia, las de Windows), las resuelve y recarga sus
    /// íconos. Lo ya conocido se sigue mostrando mientras tanto. Si se vuelve a llamar antes de terminar, lo viejo se descarta.
    /// </summary>
    public void ReloadPins() => StartLoad(refreshAll: true);

    // ---- Fijadas ----

    private void StartLoad(bool refreshAll)
    {
        if (_disposed) return;
        int generation = ++_generation;
        _ = LoadAsync(generation, refreshAll);
    }

    private bool IsCurrent(int generation) => generation == _generation && !_disposed;

    private async Task LoadAsync(int generation, bool refreshAll)
    {
        try
        {
            IReadOnlyList<PinnedApp> pins;
            if (_settings.Current.Pinned is { } configured) pins = PinList.Normalize(configured);
            else
            {
                IReadOnlyList<PinnedApp> system = await _shell.ReadSystemPinsAsync();
                if (!IsCurrent(generation)) return;
                pins = PinList.Normalize(system);
            }

            // Ya: lo que se sabe de cada fijada (o la fijada tal cual) para que empareje con las ventanas sin esperar al shell.
            _pins = pins;
            _resolved = pins.Select(p => _resolvedCache.TryGetValue(PinList.IdentityOf(p), out var r)
                ? r with { App = p } : ResolvedPin.Unresolved(p)).ToList();
            Prune(pins);
            ScheduleRecompute();

            foreach (PinnedApp pin in pins)
            {
                string id = PinList.IdentityOf(pin);
                if (!refreshAll && _resolvedCache.ContainsKey(id)) continue;
                ResolvedPin resolved = await _shell.ResolveAsync(pin);
                if (!IsCurrent(generation)) return;
                _resolvedCache[id] = resolved;
            }
            _resolved = pins.Select(p => _resolvedCache.TryGetValue(PinList.IdentityOf(p), out var r)
                ? r with { App = p } : ResolvedPin.Unresolved(p)).ToList();
            ScheduleRecompute();

            int size = TaskMetrics.IconRequestPx(_dpiScale());
            foreach (PinnedApp pin in pins)
            {
                string id = PinList.IdentityOf(pin);
                if (!refreshAll && _icons.ContainsKey(id)) continue;
                try
                {
                    IconPixels? pixels = await _shell.LoadIconAsync(pin, size);
                    if (!IsCurrent(generation)) return;
                    if (ToBitmap(pixels) is { } bitmap)
                    {
                        _icons[id] = bitmap;
                        ScheduleRecompute();
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Log.Warn($"tareas: no se pudo cargar el ícono de '{pin.Name}'", ex);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("tareas: no se pudieron cargar las fijadas", ex);
        }
    }

    private void Prune(IReadOnlyList<PinnedApp> pins)
    {
        var ids = pins.Select(PinList.IdentityOf).ToHashSet(StringComparer.Ordinal);
        foreach (string id in _resolvedCache.Keys.Where(k => !ids.Contains(k)).ToList()) _resolvedCache.Remove(id);
        foreach (string id in _icons.Keys.Where(k => !ids.Contains(k)).ToList()) _icons.Remove(id);
    }

    private static BitmapSource? ToBitmap(IconPixels? pixels)
    {
        if (pixels is null || pixels.Width <= 0 || pixels.Height <= 0 || pixels.Bgra.Length < pixels.Width * pixels.Height * 4) return null;
        var bitmap = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Pbgra32, null, pixels.Bgra, pixels.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private readonly Dictionary<(string Path, int Px), ImageSource> _fileIcons = [];

    /// <summary>
    /// El ícono del shell de un archivo a <paramref name="logicalSize"/> px lógicos (por la escala de la barra), decodificado a su tamaño final y
    /// congelado; el shell se consulta fuera del hilo de UI (hilo STA propio). Null si no se pudo (archivo inexistente). Se guarda en memoria por
    /// ruta y tamaño. Lo usan el widget Aplicaciones y su editor (T17b). Hilo de UI.
    /// </summary>
    public async Task<ImageSource?> LoadFileIconAsync(string path, int logicalSize)
    {
        int px = Math.Max(1, (int)Math.Round(logicalSize * Math.Max(1, _dpiScale())));
        if (_fileIcons.TryGetValue((path, px), out ImageSource? cached)) return cached;
        ImageSource? bitmap = null;
        try
        {
            bitmap = ToBitmap(await _shell.LoadIconAsync(new PinnedApp { Name = path, Path = path }, px));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn($"aplicaciones: no se pudo cargar el ícono de '{path}'", ex);
        }
        if (bitmap is not null && !_disposed) _fileIcons[(path, px)] = bitmap;
        return bitmap;
    }

    /// <summary>El ícono que ManagedShell sacó de una ventana de la barra de tareas por su handle (null si no es una o todavía no llegó). Lo usa Título de ventana cuando la ventana no da su ícono.</summary>
    public ImageSource? IconOfWindow(long handle) => _source?.IconOf(handle);

    /// <summary>El ícono del botón: el de su fijada; si no, el que ManagedShell sacó de su primera ventana con ícono. Null si no hay.</summary>
    public ImageSource? IconFor(TaskButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (button.Pin is { } pin && _icons.TryGetValue(PinList.IdentityOf(pin.App), out ImageSource? icon)) return icon;
        if (_source is { } source)
            foreach (TaskWindow w in button.Windows)
                if (source.IconOf(w.Handle) is { } fromWindow) return fromWindow;
        return null;
    }

    // ---- Jump lists ----

    /// <summary>Lado de los íconos de la jump list en el menú (en píxeles lógicos).</summary>
    public const int JumpListIconSize = 16;

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IconPixels, ImageSource> _jumpIcons = [];
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<JumpListItem, ImageSource> _jumpImages = [];
    private readonly HashSet<string> _badImages = new(StringComparer.OrdinalIgnoreCase); // no se reintentan ni se vuelven a loguear

    /// <summary>
    /// La jump list de la app del botón (tareas y categorías personalizadas). Si el archivo no cambió desde la última lectura, la tarea
    /// ya viene completada. Nunca falla: cualquier error = <see cref="JumpList.Empty"/>.
    /// </summary>
    public Task<JumpList> JumpListFor(TaskButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        if (_jumpLists is null || _disposed) return Task.FromResult(JumpList.Empty);
        try
        {
            int size = Math.Max(1, (int)Math.Round(JumpListIconSize * Math.Max(1, _dpiScale())));
            return _jumpLists.ReadAsync(button, size, _isDark());
        }
        catch (Exception ex)
        {
            Log.Warn($"tareas: no se pudo leer la jump list de '{button.Name}'", ex);
            return Task.FromResult(JumpList.Empty);
        }
    }

    /// <summary>
    /// El ícono de una entrada de la jump list (se arma una vez por entrada leída): su imagen propia (PNG/JPG de una app empaquetada,
    /// decodificada a 16 px por la escala y congelada) o el ícono del link; null si no tiene ninguno.
    /// </summary>
    public ImageSource? IconFor(JumpListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.IconPath.Length > 0 && !_badImages.Contains(item.IconPath))
        {
            if (_jumpImages.TryGetValue(item, out ImageSource? image)) return image;
            if (DecodeImage(item.IconPath) is { } decoded)
            {
                _jumpImages.AddOrUpdate(item, decoded);
                return decoded;
            }
        }
        if (item.Icon is not { } pixels) return null;
        if (_jumpIcons.TryGetValue(pixels, out ImageSource? cached)) return cached;
        if (ToBitmap(pixels) is not { } bitmap) return null;
        _jumpIcons.AddOrUpdate(pixels, bitmap);
        return bitmap;
    }

    // PNG/JPG a 16 px × escala (el lado más largo), leído entero al cargar (no deja el archivo abierto) y congelado. Null si falla.
    private BitmapSource? DecodeImage(string path)
    {
        try
        {
            int size = Math.Max(1, (int)Math.Round(JumpListIconSize * Math.Max(1, _dpiScale())));
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = size; // la altura sigue la proporción; el Image del menú encaja en 16×16
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException
                                       or UriFormatException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            _badImages.Add(path);
            Log.Warn($"tareas: no se pudo leer la imagen {System.IO.Path.GetFileName(path)} de la jump list", ex);
            return null;
        }
    }

    /// <summary>Ejecuta una entrada de la jump list (sin esperar; los errores se loguean).</summary>
    public void Launch(JumpListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try { _jumpLists?.Launch(item); }
        catch (Exception ex) { Log.Error($"tareas: falló la entrada '{item.Title}' de la jump list", ex); }
    }

    // ---- Acciones ----

    public void Click(TaskButton button, TaskClick click)
    {
        ArgumentNullException.ThrowIfNull(button);
        try
        {
            long foreground = _source?.ForegroundWindow() ?? 0;
            TaskAction action = TaskActions.OnClick(button, click, foreground);
            if (click == TaskClick.Primary && button.Windows.Count > 0)
            {
                string wins = string.Join(", ", button.Windows.Select(w =>
                    $"0x{w.Handle:X}{(w.IsActive ? " activa" : "")}{(w.IsMinimized ? " min" : "")}{(w.CanMinimize ? "" : " sin-minimizar")}{(w.Handle == foreground ? " fg" : "")}"));
                Log.Info($"tareas: clic en '{button.Name}' -> {action.Kind} 0x{action.Handle:X}; primer plano 0x{foreground:X}; ventanas [{wins}]");
            }
            switch (action.Kind)
            {
                case TaskActionKind.Launch when action.App is { } app: _shell.Launch(app); break;
                case TaskActionKind.Activate: _source?.Activate(action.Handle); break;
                case TaskActionKind.Minimize: _source?.Minimize(action.Handle); break;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"tareas: falló el clic en '{button.Name}'", ex);
        }
    }

    /// <summary>Trae al frente la ventana por su handle (el mismo <c>Activate</c> del clic en un botón de tareas). Lo usa el selector de ventanas.</summary>
    public void ActivateWindow(long handle) => _source?.Activate(handle);

    /// <summary>Pide cerrar la ventana por su handle (el mismo <c>Close</c> de "Cerrar ventana" del menú de un botón). Lo usa el selector de ventanas.</summary>
    public void CloseWindow(long handle) => _source?.Close(handle);

    // ---- Arrastrar algo de otra ventana sobre un botón ----

    /// <summary>Qué hacer con un arrastre quieto sobre el botón (ver <see cref="TaskActions.OnDragHover"/>).</summary>
    public TaskAction DragHover(TaskButton button, bool canPreview) =>
        TaskActions.OnDragHover(button, canPreview, _source?.ForegroundWindow() ?? 0);

    /// <summary>Trae la ventana al frente en medio de un arrastre de otro programa.</summary>
    public void ActivateFromDrag(long handle)
    {
        NativeWindow.ClaimLastInput();
        ActivateWindow(handle);
        Log.Info($"tareas: arrastre sobre un botón -> activar 0x{handle:X}");
    }

    /// <summary>Qué se abre si se sueltan <paramref name="files"/> en el botón; vacío si no se aceptan.</summary>
    public static IReadOnlyList<FileOpen> PlanDrop(TaskButton button, IReadOnlyList<string> files) =>
        FileDrop.Plan(button, files, System.IO.Directory.Exists);

    /// <summary>Abre lo que se soltó en un botón, según <see cref="PlanDrop"/>.</summary>
    public void OpenDropped(IReadOnlyList<FileOpen> plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (_disposed || plan.Count == 0) return;
        try
        {
            Log.Info($"tareas: se soltaron {plan.Sum(p => p.Files.Count)} archivo(s) en '{plan[0].App.Name}'");
            NativeWindow.ClaimLastInput();
            foreach (FileOpen open in plan) _shell.OpenFiles(open.App, open.Files);
        }
        catch (Exception ex) { Log.Error("tareas: no se pudieron abrir los archivos soltados", ex); }
    }

    public void Execute(TaskButton button, TaskMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(button);
        try
        {
            switch (item)
            {
                case TaskMenuItem.OpenApp:
                    if (TaskActions.LaunchTarget(button) is { } app) _shell.Launch(app);
                    break;
                case TaskMenuItem.EndTask:
                    if (TaskActions.CanEndTask(button)) _source?.EndTask([.. button.Windows.Select(w => w.Handle)]);
                    break;
                case TaskMenuItem.Pin:
                    if (TaskActions.LaunchTarget(button) is { } toPin) SavePins(PinList.Add(_pins, toPin));
                    break;
                case TaskMenuItem.Unpin:
                    SavePins(PinList.RemoveAt(_pins, button.PinIndex));
                    break;
                case TaskMenuItem.CloseWindow or TaskMenuItem.CloseAll:
                    foreach (TaskWindow w in button.Windows) _source?.Close(w.Handle);
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"tareas: falló '{item}' en '{button.Name}'", ex);
        }
    }

    /// <summary>Mueve la fijada <paramref name="from"/> a la posición <paramref name="to"/> y guarda la lista.</summary>
    public void MovePin(int from, int to) => SavePins(PinList.Move(_pins, from, to));

    /// <summary>
    /// Mueve una abierta sin fijar dentro de las abiertas (orden solo en memoria, no se guarda). <paramref name="from"/> y
    /// <paramref name="to"/> son posiciones entre las abiertas sin fijar de <see cref="Buttons"/>.
    /// </summary>
    public void MoveOpen(int from, int to)
    {
        if (_disposed) return;
        try
        {
            IReadOnlyList<string> keys = Buttons.Where(b => !b.IsPinned).Select(b => b.Key).ToList();
            IReadOnlyList<string> moved = PinList.MoveOpen(keys, from, to);
            if (ReferenceEquals(moved, keys)) return;
            _openOrder = moved.ToList();
            ScheduleRecompute();
        }
        catch (Exception ex)
        {
            Log.Error("tareas: no se pudo reordenar las abiertas", ex);
        }
    }

    /// <summary>Fija la abierta <paramref name="button"/> en la posición <paramref name="index"/> y guarda la lista.</summary>
    public void PinAt(TaskButton button, int index)
    {
        ArgumentNullException.ThrowIfNull(button);
        try
        {
            if (TaskActions.LaunchTarget(button) is not { } app) return;
            _openOrder.Remove(button.Key);
            SavePins(PinList.Add(_pins, app, index));
        }
        catch (Exception ex)
        {
            Log.Error($"tareas: no se pudo fijar '{button.Name}'", ex);
        }
    }

    // Guarda la lista entera (desde acá la lista es del usuario, no la de Windows) y vuelve a cargar solo lo que falta resolver.
    private void SavePins(IReadOnlyList<PinnedApp> pins)
    {
        if (_disposed || ReferenceEquals(pins, _pins)) return;
        try { _settings.Update(s => s with { Pinned = pins }); }
        catch (Exception ex)
        {
            Log.Error("tareas: no se pudieron guardar las fijadas", ex);
            return;
        }
        StartLoad(refreshAll: false);
    }

    // ---- Recomputación agrupada ----

    // Puede llamarse desde cualquier hilo (ManagedShell): el flag es atómico y el trabajo corre en el hilo de UI.
    private void ScheduleRecompute()
    {
        if (_disposed || Interlocked.Exchange(ref _recomputeQueued, 1) == 1) return;
        _dispatcher.BeginInvoke(new Action(Recompute), DispatcherPriority.Background);
    }

    private void Recompute()
    {
        Volatile.Write(ref _recomputeQueued, 0);
        if (_disposed) return;
        try { Buttons = TaskList.Build(_resolved, _source?.Snapshot() ?? [], _openOrder); }
        catch (Exception ex)
        {
            Log.Error("tareas: no se pudo armar la lista de botones", ex);
            return;
        }
        // Un oyente que falla no debe tirar el dispatcher (sería el camino de crash) ni callar a los demás.
        if (Changed is not { } changed) return;
        foreach (Delegate d in changed.GetInvocationList())
        {
            try { ((Action)d)(); }
            catch (Exception ex) { Log.Error("tareas: falló un oyente de Changed", ex); }
        }
    }

    /// <summary>Suelta la fuente de ventanas (sin más eventos de ManagedShell) y descarta las cargas en curso. Idempotente.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _generation++;
        RectProvider = null;
        TaskWindowSource? source = _source;
        _source = null;
        source?.Dispose();
    }
}
