using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.ApplicationModel;
using Windows.Storage.Streams;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Apps;
using ZeroBar.Platform.Shell;

namespace ZeroBar.Platform.Status;

/// <summary>
/// La lista de notificaciones del centro de Windows (T17d2) con <c>UserNotificationListener</c>, que sirve para leer sin identidad de paquete
/// (docs/SPIKE-notifications.md) si Configuración &gt; Privacidad &gt; Notificaciones deja a las apps de escritorio. Su evento
/// <c>NotificationChanged</c> no anda sin identidad (<c>0x80070490</c>): la lista se relee cuando el panel se abre y cuando
/// <see cref="NotificationCountWatcher"/> avisa un cambio (WNF); acá no hay timers ni polling.
/// <para>
/// Acceso: <see cref="EnsureAccessAsync"/> consulta el estado y, si es "sin especificar", pide permiso una sola vez; cualquier excepción deja el
/// estado en <see cref="NotificationAccess.Unavailable"/> (una línea en el log). Borrar (<see cref="RemoveAsync"/>, <see cref="RemoveManyAsync"/>,
/// <see cref="ClearAllAsync"/>) sin identidad no está verificado: el primer fallo apaga <see cref="CanRemove"/> (una advertencia en el log) y el
/// panel esconde los controles de borrado. Los títulos y cuerpos nunca van al log.
/// </para>
/// <para>
/// Los logos de las apps (<c>AppInfo.DisplayInfo.GetLogo</c>, 32 px) se decodifican a un <see cref="BitmapSource"/> congelado y se guardan por
/// AUMID; si no se puede, el panel muestra un glifo genérico. Las lecturas de WinRT y la decodificación corren en el pool; quien llama las
/// espera desde el hilo de UI y vuelve a él.
/// </para>
/// </summary>
public sealed class NotificationListSource
{
    private const int MaxLogoBytes = 1024 * 1024, MaxLogos = 64, LogoPixels = 32;

    // AUMID → logo ya decodificado (null = se intentó y no hubo). Lo toca el pool al leer y la UI al pintar.
    private readonly ConcurrentDictionary<string, ImageSource?> _logos = new(StringComparer.OrdinalIgnoreCase);
    private volatile NotificationAccess _access = NotificationAccess.Unknown;
    private volatile bool _canRemove = true;
    private int _requested, _warnedRemove, _warnedAccess, _warnedRead;

    /// <summary>El último estado conocido del permiso (lo que dejó la última <see cref="EnsureAccessAsync"/> o lectura fallida).</summary>
    public NotificationAccess Access => _access;

    /// <summary>false desde que un borrado falló: sin identidad de paquete Windows puede negarse, y el panel esconde los controles de borrar.</summary>
    public bool CanRemove => _canRemove;

    /// <summary>El logo de la app ya leído en la última lectura; null si no hay (todavía) o no se pudo.</summary>
    public ImageSource? LogoFor(string appId) => appId.Length > 0 && _logos.TryGetValue(appId, out ImageSource? logo) ? logo : null;

    // ---- Acceso ----

    /// <summary>
    /// Consulta el permiso y, si Windows no lo tiene especificado, lo pide una sola vez en la vida del proceso. "Sin especificar" después de
    /// pedirlo cuenta como denegado (se arregla en Configuración). Nunca lanza.
    /// </summary>
    public async Task<NotificationAccess> EnsureAccessAsync()
    {
        try
        {
            UserNotificationListener listener = UserNotificationListener.Current;
            UserNotificationListenerAccessStatus status = listener.GetAccessStatus();
            if (status == UserNotificationListenerAccessStatus.Unspecified && Interlocked.Exchange(ref _requested, 1) == 0)
                status = await listener.RequestAccessAsync();
            return _access = status == UserNotificationListenerAccessStatus.Allowed ? NotificationAccess.Allowed : NotificationAccess.Denied;
        }
        catch (Exception ex)
        {
            WarnAccess(ex);
            return _access = NotificationAccess.Unavailable;
        }
    }

    // ---- Lectura ----

    /// <summary>
    /// Las notificaciones de tipo toast que hay ahora en el centro (en cualquier orden). null si no se pudo leer (el acceso queda en
    /// <see cref="NotificationAccess.Unavailable"/>, o en <see cref="NotificationAccess.Denied"/> si Windows lo negó). Nunca lanza.
    /// </summary>
    public async Task<IReadOnlyList<NotificationItem>?> ReadAsync()
    {
        try
        {
            return await Task.Run(ReadCoreAsync).ConfigureAwait(false);
        }
        catch (UnauthorizedAccessException ex)
        {
            _access = NotificationAccess.Denied;
            WarnRead(ex);
            return null;
        }
        catch (Exception ex)
        {
            _access = NotificationAccess.Unavailable;
            WarnRead(ex);
            return null;
        }
    }

    private async Task<IReadOnlyList<NotificationItem>> ReadCoreAsync()
    {
        UserNotificationListener listener = UserNotificationListener.Current;
        IReadOnlyList<UserNotification> toasts = await listener.GetNotificationsAsync(NotificationKinds.Toast);
        var items = new List<NotificationItem>(toasts.Count);
        var apps = new Dictionary<string, AppInfo>(StringComparer.OrdinalIgnoreCase); // AUMID → app, para pedir los logos que falten
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (UserNotification toast in toasts)
        {
            try
            {
                (string appId, string appName) = AppOf(toast, apps, names);
                (string title, string body) = TextsOf(toast);
                items.Add(new NotificationItem(toast.Id, appId, appName, title, body, toast.CreationTime));
            }
            catch (Exception ex)
            {
                // Una notificación rara no tumba la lista: se la salta (sin su contenido en el log).
                Log.Warn("notificaciones: se saltó una notificación ilegible", ex);
            }
        }

        await LoadLogosAsync(apps).ConfigureAwait(false);
        return items;
    }

    private static (string AppId, string AppName) AppOf(UserNotification toast, Dictionary<string, AppInfo> apps, Dictionary<string, string> names)
    {
        AppInfo? info;
        try { info = toast.AppInfo; }
        catch (Exception) { return ("", ""); }
        if (info is null) return ("", "");

        string appId = "";
        try { appId = info.AppUserModelId ?? ""; }
        catch (Exception) { /* sin AUMID: la app no se puede abrir, solo mostrar */ }

        string name = "";
        if (appId.Length > 0 && names.TryGetValue(appId, out string? known)) return (appId, known);
        try { name = info.DisplayInfo?.DisplayName ?? ""; }
        catch (Exception) { /* sin nombre: el panel usa el AUMID */ }
        if (appId.Length > 0)
        {
            names[appId] = name;
            apps[appId] = info;
        }
        return (appId, name);
    }

    // El primer texto del enlace ToastGeneric es el título; el resto, unidos con salto de línea, el cuerpo.
    private static (string Title, string Body) TextsOf(UserNotification toast)
    {
        NotificationBinding? binding = toast.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
        if (binding is null) return ("", "");
        IReadOnlyList<AdaptiveNotificationText> texts = binding.GetTextElements();
        if (texts.Count == 0) return ("", "");
        string title = texts[0].Text ?? "";
        string body = texts.Count > 1 ? string.Join("\n", texts.Skip(1).Select(t => t.Text ?? "")) : "";
        return (title, body);
    }

    // ---- Logos ----

    private async Task LoadLogosAsync(Dictionary<string, AppInfo> apps)
    {
        List<KeyValuePair<string, AppInfo>> missing = [.. apps.Where(a => !_logos.ContainsKey(a.Key))];
        if (missing.Count == 0) return;
        if (_logos.Count + missing.Count > MaxLogos) _logos.Clear(); // tope: una lista rara no hace crecer la memoria sin límite
        await Task.WhenAll(missing.Select(a => LoadLogoAsync(a.Key, a.Value))).ConfigureAwait(false);
    }

    private async Task LoadLogoAsync(string appId, AppInfo info)
    {
        ImageSource? logo = null;
        try
        {
            RandomAccessStreamReference reference = info.DisplayInfo.GetLogo(new Windows.Foundation.Size(LogoPixels, LogoPixels));
            using IRandomAccessStreamWithContentType stream = await reference.OpenReadAsync();
            ulong size = stream.Size;
            if (size > 0 && size <= MaxLogoBytes)
            {
                byte[] bytes = new byte[(int)size];
                using Stream input = stream.AsStreamForRead();
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = await input.ReadAsync(bytes.AsMemory(read)).ConfigureAwait(false);
                    if (n == 0) break;
                    read += n;
                }
                if (read == bytes.Length) logo = Decode(bytes);
            }
        }
        catch (Exception)
        {
            // sin logo: el panel pone el glifo genérico (no es un fallo que valga una línea de log por app)
        }
        _logos[appId] = logo;
    }

    private static BitmapSource? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // lee todo ahora: el stream se suelta al salir
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = LogoPixels;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze(); // congelado: sirve a cualquier hilo
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    // ---- Borrar ----

    /// <summary>Quita una notificación del centro. false si Windows no lo permitió (y desde entonces <see cref="CanRemove"/> es false).</summary>
    public Task<bool> RemoveAsync(uint id) => RunRemoveAsync(l => l.RemoveNotification(id));

    /// <summary>Quita varias (las de una app). Sigue con las demás si una falla; false si alguna falló.</summary>
    public Task<bool> RemoveManyAsync(IEnumerable<uint> ids)
    {
        uint[] list = [.. ids];
        return RunRemoveAsync(l =>
        {
            foreach (uint id in list) l.RemoveNotification(id);
        });
    }

    /// <summary>Borra todas las notificaciones del centro.</summary>
    public Task<bool> ClearAllAsync() => RunRemoveAsync(l => l.ClearNotifications());

    private async Task<bool> RunRemoveAsync(Action<UserNotificationListener> action)
    {
        if (!_canRemove) return false;
        try
        {
            await Task.Run(() => action(UserNotificationListener.Current)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _canRemove = false;
            if (Interlocked.Exchange(ref _warnedRemove, 1) == 0)
                Log.Warn("notificaciones: Windows no deja borrar notificaciones sin identidad de paquete; el panel esconde los controles de borrar", ex);
            return false;
        }
    }

    // ---- Abrir la app ----

    /// <summary>
    /// Clic en una notificación: abre la app por su AUMID como las fijadas de la barra (<see cref="AppShell.LaunchAumid"/>) y la quita del centro.
    /// Sin AUMID solo la quita. Hilo de UI (cede el primer plano a lo que se abra).
    /// </summary>
    public void Activate(NotificationItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.AppId.Length > 0) AppShell.LaunchAumid(item.AppId);
        _ = RemoveAsync(item.Id);
    }

    // ---- Registro (una línea por causa, sin contenido) ----

    private void WarnAccess(Exception ex)
    {
        if (Interlocked.Exchange(ref _warnedAccess, 1) == 0) Log.Warn("notificaciones: no se pudo consultar el permiso de lectura", ex);
    }

    private void WarnRead(Exception ex)
    {
        if (Interlocked.Exchange(ref _warnedRead, 1) == 0) Log.Warn("notificaciones: no se pudo leer la lista", ex);
    }
}
