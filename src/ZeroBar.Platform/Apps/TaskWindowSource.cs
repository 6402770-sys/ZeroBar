using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Media;
using ManagedShell.Interop;
using ManagedShell.WindowsTasks;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Platform.Apps;

/// <summary>
/// <see cref="ITaskWindows"/> sobre <c>ManagedShell.WindowsTasks.Tasks.GroupedWindows</c> (ventanas con <c>ShowInTaskbar</c>), solo
/// por eventos: los cambios de la colección y el <c>PropertyChanged</c> de cada ventana (título, ícono, estado). Lleva el orden de
/// activación de cada ventana (para elegir la más reciente de un grupo) y responde <c>GetButtonRect</c> (el rect al que va la
/// animación de minimizar). Hilo de UI (ManagedShell vive ahí).
/// </summary>
public sealed class TaskWindowSource : ITaskWindows, IDisposable
{
    private readonly ICollectionView _view;
    private readonly Dictionary<ApplicationWindow, ApplicationWindow.GetButtonRectEventHandler> _watched = [];
    private readonly Dictionary<long, ApplicationWindow> _byHandle = [];
    private readonly Dictionary<long, long> _lastActivated = [];
    private long _activations;
    private bool _disposed;

    public TaskWindowSource(Tasks tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        _view = tasks.GroupedWindows;
        if (_view is INotifyCollectionChanged changes) changes.CollectionChanged += OnCollectionChanged;
        Rewatch();
    }

    public event Action? Changed;

    /// <summary>Rect del botón de una ventana en píxeles físicos de pantalla (null si no se ve); lo usa Windows al minimizar.</summary>
    public Func<long, PixelRect?>? ButtonRect { get; set; }

    public IReadOnlyList<TaskWindow> Snapshot()
    {
        var list = new List<TaskWindow>(_byHandle.Count);
        if (_disposed) return list;
        foreach (object item in _view)
        {
            if (item is not ApplicationWindow w) continue;
            try { list.Add(ToTask(w)); }
            catch (Exception ex) { Log.Warn("tareas: no se pudo leer una ventana", ex); }
        }
        return list;
    }

    /// <summary>El ícono que ManagedShell sacó de la ventana (llega después, con un <see cref="Changed"/>); null si todavía no hay.</summary>
    public ImageSource? IconOf(long handle) => _byHandle.TryGetValue(handle, out var w) ? w.Icon : null;

    public long ForegroundWindow()
    {
        try
        {
            var fg = Windows.Win32.PInvoke.GetForegroundWindow();
            if (fg.IsNull) return 0;
            var root = Windows.Win32.PInvoke.GetAncestor(fg, Windows.Win32.UI.WindowsAndMessaging.GET_ANCESTOR_FLAGS.GA_ROOTOWNER);
            nint raw = root.IsNull ? fg : root;
            return raw;
        }
        catch (Exception ex)
        {
            Log.Warn("tareas: no se pudo leer el primer plano", ex);
            return 0;
        }
    }

    public void Activate(long handle) => Do(handle, w => w.BringToFront(), "activar");

    public void Minimize(long handle) => Do(handle, w => w.Minimize(), "minimizar");

    public void Close(long handle) => Do(handle, w => w.Close(), "cerrar");

    public void EndTask(IReadOnlyList<long> handles) => TaskEnder.End(handles);

    private void Do(long handle, Action<ApplicationWindow> action, string what)
    {
        if (!_byHandle.TryGetValue(handle, out var w)) return;
        try { action(w); }
        catch (Exception ex) { Log.Warn($"tareas: no se pudo {what} la ventana 0x{handle:X}", ex); }
    }

    /// <summary>WS_MINIMIZEBOX del estilo de la ventana; true si no se puede leer.</summary>
    private static bool HasMinimizeBox(long handle)
    {
        try
        {
            var style = (Windows.Win32.UI.WindowsAndMessaging.WINDOW_STYLE)(uint)Windows.Win32.PInvoke.GetWindowLongPtr(
                new Windows.Win32.Foundation.HWND((nint)handle), Windows.Win32.UI.WindowsAndMessaging.WINDOW_LONG_PTR_INDEX.GWL_STYLE);
            if ((uint)style == 0) return true;
            return (style & Windows.Win32.UI.WindowsAndMessaging.WINDOW_STYLE.WS_MINIMIZEBOX) != 0;
        }
        catch { return true; }
    }

    private TaskWindow ToTask(ApplicationWindow w)
    {
        long h = w.Handle;
        return new TaskWindow(h, w.Title ?? "", w.AppUserModelID ?? "", w.WinFileName ?? "", w.IsUWP)
        {
            IsActive = w.State == ApplicationWindow.WindowState.Active,
            IsMinimized = w.IsMinimized,
            CanMinimize = HasMinimizeBox(h),
            IsFlashing = w.State == ApplicationWindow.WindowState.Flashing,
            LastActivated = _lastActivated.GetValueOrDefault(h),
            AppName = w.WinFileDescription ?? "",
        };
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_disposed) return;
        Rewatch();
        Changed?.Invoke();
    }

    /// <summary>Se suscribe a las ventanas nuevas y suelta las que ya no están (la colección puede llegar con Reset).</summary>
    private void Rewatch()
    {
        var current = new HashSet<ApplicationWindow>();
        foreach (object item in _view)
            if (item is ApplicationWindow w) current.Add(w);

        foreach (var (w, handler) in _watched.ToArray())
        {
            if (current.Contains(w)) continue;
            Unwatch(w, handler);
            _watched.Remove(w);
        }

        _byHandle.Clear();
        foreach (var w in current)
        {
            long h = w.Handle;
            _byHandle[h] = w;
            if (_watched.ContainsKey(w)) continue;
            ApplicationWindow.GetButtonRectEventHandler handler = (ref NativeMethods.ShortRect rect) => FillButtonRect(h, ref rect);
            w.PropertyChanged += OnWindowChanged;
            w.GetButtonRect += handler;
            _watched[w] = handler;
            if (w.State == ApplicationWindow.WindowState.Active) _lastActivated[h] = ++_activations;
        }

        foreach (long h in _lastActivated.Keys.ToArray())
            if (!_byHandle.ContainsKey(h)) _lastActivated.Remove(h);
    }

    private void Unwatch(ApplicationWindow w, ApplicationWindow.GetButtonRectEventHandler handler)
    {
        w.PropertyChanged -= OnWindowChanged;
        w.GetButtonRect -= handler;
    }

    private void OnWindowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed || sender is not ApplicationWindow w) return;
        if (e.PropertyName == nameof(ApplicationWindow.State) && w.State == ApplicationWindow.WindowState.Active)
            _lastActivated[w.Handle] = ++_activations;
        Changed?.Invoke();
    }

    private void FillButtonRect(long handle, ref NativeMethods.ShortRect rect)
    {
        try
        {
            if (ButtonRect?.Invoke(handle) is not { } r) return;
            rect.Left = (short)r.X;
            rect.Top = (short)r.Y;
            rect.Right = (short)(r.X + r.Width);
            rect.Bottom = (short)(r.Y + r.Height);
        }
        catch (Exception ex) { Log.Warn("tareas: falló GetButtonRect", ex); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_view is INotifyCollectionChanged changes) changes.CollectionChanged -= OnCollectionChanged;
        foreach (var (w, handler) in _watched) Unwatch(w, handler);
        _watched.Clear();
        _byHandle.Clear();
    }
}
