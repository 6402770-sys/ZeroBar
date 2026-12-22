using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTray;
using Windows.Win32;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;

namespace ZeroBar.Platform.Tray;

/// <summary>
/// Un ícono de la bandeja del sistema (envuelve un <c>ManagedShell.WindowsTray.NotifyIcon</c>): lo que la vista dibuja y el reenvío de
/// los eventos del mouse a la app dueña. Hilo de UI.
/// </summary>
public sealed class TrayItem
{
    private readonly NotifyIcon _icon;

    internal TrayItem(NotifyIcon icon) => _icon = icon;

    public string Title => _icon.Title ?? "";

    /// <summary>El ícono más reciente de la app (cambia en vivo); null si no tiene.</summary>
    public ImageSource? Icon => _icon.Icon;

    /// <summary>GUID del ícono (<see cref="Guid.Empty"/> si la app lo registró solo por <c>uID</c>).</summary>
    public Guid Guid => _icon.GUID;

    /// <summary>Ruta del ejecutable de la app dueña.</summary>
    public string Path => _icon.Path ?? "";

    public bool IsHidden => _icon.IsHidden;

    /// <summary>
    /// Proceso dueño de la ventana que registró el ícono (<c>GetWindowThreadProcessId</c> sobre su <c>hWnd</c>); 0 si no se pudo resolver
    /// (la ventana ya no existe). Lo usa el modo menú del desplegable para saber de quién son los menús y el primer plano.
    /// </summary>
    public unsafe uint OwnerProcessId
    {
        get
        {
            try
            {
                uint pid = 0;
                return PInvoke.GetWindowThreadProcessId(new Windows.Win32.Foundation.HWND((nint)_icon.HWnd), &pid) != 0 ? pid : 0;
            }
            catch (Exception ex)
            {
                Log.Warn($"bandeja: no se pudo leer el proceso dueño de '{Title}'", ex);
                return 0;
            }
        }
    }

    /// <summary>
    /// Dónde está el ícono en pantalla (píxeles físicos): lo usa <c>Shell_NotifyIconGetRect</c> para que la app ancle su flyout. Se
    /// actualiza antes de cada clic.
    /// </summary>
    public void SetPlacement(PixelRect rect) => _icon.Placement = new ManagedShell.Interop.NativeMethods.Rect
    {
        Left = rect.X,
        Top = rect.Y,
        Right = rect.X + rect.Width,
        Bottom = rect.Y + rect.Height,
    };

    // El Down de ManagedShell ya llama a AllowSetForegroundWindow con el proceso dueño; el doble clic lo resuelve él con este tiempo.
    public void MouseDown(MouseButton button) => Forward("mouse down", () => _icon.IconMouseDown(button, MouseHelper.GetCursorPositionParam(), DoubleClickTime));

    public void MouseUp(MouseButton button) => Forward("mouse up", () => _icon.IconMouseUp(button, MouseHelper.GetCursorPositionParam(), DoubleClickTime));

    public void MouseEnter() => Forward("mouse enter", () => _icon.IconMouseEnter(MouseHelper.GetCursorPositionParam()));

    public void MouseLeave() => Forward("mouse leave", () => _icon.IconMouseLeave(MouseHelper.GetCursorPositionParam()));

    public void MouseMove() => Forward("mouse move", () => _icon.IconMouseMove(MouseHelper.GetCursorPositionParam()));

    private static int DoubleClickTime => (int)PInvoke.GetDoubleClickTime();

    private void Forward(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.Warn($"bandeja: no se pudo reenviar '{what}' a '{Title}'", ex); }
    }

}

/// <summary>
/// Los íconos de <c>NotificationArea.TrayIcons</c> (ManagedShell), solo por eventos: los cambios de la colección y el
/// <c>PropertyChanged</c> de cada ícono (<c>Icon</c>, <c>Title</c>, <c>IsHidden</c>). El filtro y el agrupado los hace quien la usa.
/// <para>
/// ManagedShell solo saca un ícono si la app lo borra o si el mouse le pasa por encima con su ventana ya destruida: una app que se
/// cierra sin borrarlo (Spotify) lo deja, y al reabrirla suma otro. Acá se vigilan los procesos dueños (<see cref="TrayOwnerWatcher"/>)
/// y <see cref="RemoveDead"/> saca los que quedaron sin ventana.
/// </para>
/// Hilo de UI (ManagedShell vive ahí); <see cref="Changed"/> puede dispararse en el hilo que ManagedShell use.
/// </summary>
public sealed class TraySource : IDisposable
{
    private readonly System.Collections.ObjectModel.ObservableCollection<NotifyIcon>? _icons;
    private readonly Dictionary<NotifyIcon, TrayItem> _items = [];
    private readonly PropertyChangedEventHandler _onIconChanged;
    private readonly TrayOwnerWatcher _owners;
    private bool _removing, _disposed;

    public TraySource(NotificationArea area)
    {
        ArgumentNullException.ThrowIfNull(area);
        _onIconChanged = OnIconChanged;
        _owners = new TrayOwnerWatcher(() => { if (!_disposed) Changed?.Invoke(); });
        _icons = area.TrayIcons;
        if (_icons is not null)
        {
            _icons.CollectionChanged += OnCollectionChanged;
            Rewatch();
        }
    }

    /// <summary>Cambió la lista de íconos o algo de alguno (ícono, título, oculto).</summary>
    public event Action? Changed;

    /// <summary>Todos los íconos, en el orden de ManagedShell (los ocultos también: el filtro es de quien llama).</summary>
    public IReadOnlyList<TrayItem> Snapshot()
    {
        var list = new List<TrayItem>(_items.Count);
        if (_disposed || _icons is null) return list;
        foreach (NotifyIcon icon in _icons.ToArray())
            if (_items.TryGetValue(icon, out TrayItem? item)) list.Add(item);
        return list;
    }

    /// <summary>
    /// Saca los íconos cuya ventana ya no existe (como el Explorador) y deja vigilados a los procesos dueños del resto. Devuelve cuántos
    /// sacó; no dispara <see cref="Changed"/>. No llamar desde un evento de la colección: no se la puede modificar ahí adentro.
    /// </summary>
    public int RemoveDead()
    {
        if (_disposed || _icons is null) return 0;
        // Primero vigilar y después mirar: el que muere en el medio avisa, y el que ya había muerto no tiene ventana.
        _owners.Sync(_items.Values.Select(i => i.OwnerProcessId).ToHashSet());
        int removed = 0;
        _removing = true;
        try
        {
            for (int i = _icons.Count - 1; i >= 0; i--)
            {
                NotifyIcon icon = _icons[i];
                if (PInvoke.IsWindow(new Windows.Win32.Foundation.HWND((nint)icon.HWnd))) continue;
                Log.Info($"bandeja: '{icon.Title}' quedó sin ventana (la app se cerró sin borrarlo); se saca");
                _icons.RemoveAt(i);
                removed++;
            }
        }
        finally { _removing = false; }
        return removed;
    }

    private void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (_disposed) return;
        Rewatch();
        if (!_removing) Changed?.Invoke();
    }

    // Reconcilia los íconos vigentes con los que se están escuchando (pocos: no hace falta más fino).
    private void Rewatch()
    {
        if (_icons is null) return;
        NotifyIcon[] current = _icons.ToArray();
        foreach (NotifyIcon icon in _items.Keys.Where(k => !current.Contains(k)).ToArray())
        {
            icon.PropertyChanged -= _onIconChanged;
            _items.Remove(icon);
        }
        foreach (NotifyIcon icon in current)
        {
            if (_items.ContainsKey(icon)) continue;
            _items[icon] = new TrayItem(icon);
            icon.PropertyChanged += _onIconChanged;
        }
    }

    private void OnIconChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed) return;
        if (e.PropertyName is "Icon" or "Title" or "IsHidden" or null or "") Changed?.Invoke();
    }

    /// <summary>Deja de escuchar la colección y los íconos (sin más eventos de ManagedShell). Idempotente.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_icons is not null) _icons.CollectionChanged -= OnCollectionChanged;
        foreach (NotifyIcon icon in _items.Keys) icon.PropertyChanged -= _onIconChanged;
        _items.Clear();
        _owners.Dispose();
    }
}
