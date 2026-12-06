using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Tray;

namespace ZeroBar.Platform.Tray;

/// <summary>
/// Lee y vigila <c>HKCU\Control Panel\NotifyIconSettings</c> (qué íconos de la bandeja tiene Windows "promovidos"). Sin polling:
/// <c>RegNotifyChangeKeyValue</c> (subárbol, asíncrono, con un evento) + <see cref="ThreadPool.RegisterWaitForSingleObject"/>. Cuando
/// el evento se señala, el hilo del pool solo manda <c>post</c> (al hilo de UI); ahí se vuelve a armar la notificación (antes de
/// leer: no se pierde ningún cambio) y se llama <c>changed</c>, y quien escucha vuelve a leer con <see cref="Read"/>. La notificación
/// es <c>REG_NOTIFY_THREAD_AGNOSTIC</c>: no depende del hilo que la armó. <see cref="Dispose"/> libera todo, en el orden que pide la API.
/// </summary>
public sealed class NotifyIconSettingsWatcher : IDisposable
{
    /// <summary>Clave de Windows 11 con una subclave por ícono (relativa a HKCU).</summary>
    public const string DefaultKeyPath = @"Control Panel\NotifyIconSettings";

    private readonly string _keyPath;
    private readonly Action<Action> _post;
    private readonly Action _changed;
    private readonly object _gate = new();
    private RegistryKey? _key;
    private ManualResetEvent? _event;
    private RegisteredWaitHandle? _wait;
    private bool _disposed;

    /// <param name="post">Ejecuta una acción en el hilo de UI (el dispatcher).</param>
    /// <param name="changed">Algo cambió en el subárbol (ya en el hilo de UI). Puede ser un cambio que no afecta a lo promovido.</param>
    /// <param name="keyPath">Clave relativa a HKCU; solo cambia en las pruebas.</param>
    public NotifyIconSettingsWatcher(Action<Action> post, Action changed, string keyPath = DefaultKeyPath)
    {
        _post = post;
        _changed = changed;
        _keyPath = keyPath;
    }

    /// <summary>Abre la clave y arma la notificación. false si la clave no existe o no se pudo vigilar (se sigue sin cambios en vivo).</summary>
    public bool Start()
    {
        lock (_gate)
        {
            if (_disposed || _key is not null) return _key is not null;
            try
            {
                _key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: false);
                if (_key is null)
                {
                    Log.Info("bandeja: no existe HKCU\\" + _keyPath + "; no se sabe qué íconos promovió Windows");
                    return false;
                }
                _event = new ManualResetEvent(false);
                Arm();
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("bandeja: no se pudo vigilar el registro de íconos", ex);
                ReleaseUnlocked();
                return false;
            }
        }
    }

    /// <summary>Las entradas promovidas (<c>IsPromoted</c> distinto de 0) tal como están hoy en el registro. Nunca lanza: vacío si falla.</summary>
    public IReadOnlyList<NotifyIconSetting> Read()
    {
        var list = new List<NotifyIconSetting>();
        try
        {
            using RegistryKey? root = Registry.CurrentUser.OpenSubKey(_keyPath, writable: false);
            if (root is null) return list;
            foreach (string name in root.GetSubKeyNames())
            {
                try
                {
                    using RegistryKey? entry = root.OpenSubKey(name, writable: false);
                    if (entry is null) continue;
                    if (entry.GetValue("IsPromoted") is not int promoted || promoted == 0) continue;
                    string path = entry.GetValue("ExecutablePath") as string ?? "";
                    Guid.TryParse(entry.GetValue("IconGuid") as string, out Guid iconGuid);
                    list.Add(new NotifyIconSetting(iconGuid, path, IsPromoted: true));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    // Una subclave que cambia o desaparece mientras se lee: se la saltea (el próximo aviso la vuelve a leer).
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("bandeja: no se pudo leer el registro de íconos", ex);
        }
        return list;
    }

    // Con el lock tomado (o desde el hilo de UI tras OnSignaled, que lo toma).
    private void Arm()
    {
        if (_key is null || _event is null) return;
        _event.Reset();
        var hkey = new HKEY(_key.Handle.DangerousGetHandle());
        var hevent = new HANDLE(_event.SafeWaitHandle.DangerousGetHandle());
        WIN32_ERROR error = PInvoke.RegNotifyChangeKeyValue(
            hkey, true,
            REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_NAME | REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_LAST_SET | REG_NOTIFY_FILTER.REG_NOTIFY_THREAD_AGNOSTIC,
            hevent, true);
        if (error != WIN32_ERROR.ERROR_SUCCESS) throw new InvalidOperationException($"RegNotifyChangeKeyValue devolvió {(uint)error}");
        _wait?.Unregister(null);
        _wait = ThreadPool.RegisterWaitForSingleObject(_event, OnSignaled, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    // Hilo del pool: no toca nada de la clave, solo vuelve al hilo de UI.
    private void OnSignaled(object? state, bool timedOut)
    {
        if (timedOut || Volatile.Read(ref _disposed)) return;
        try { _post(OnChangedOnUi); }
        catch (Exception ex) { Log.Warn("bandeja: no se pudo avisar del cambio del registro", ex); }
    }

    private void OnChangedOnUi()
    {
        lock (_gate)
        {
            if (_disposed || _key is null) return;
            try { Arm(); }
            catch (Exception ex)
            {
                Log.Warn("bandeja: se perdió la vigilancia del registro de íconos", ex);
                ReleaseUnlocked();
                return;
            }
        }
        _changed();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseUnlocked();
        }
    }

    // Primero la espera (así el pool no usa el evento), después la clave (cerrarla señala el evento) y por último el evento.
    private void ReleaseUnlocked()
    {
        try { _wait?.Unregister(null); } catch (Exception) { }
        _wait = null;
        try { _key?.Dispose(); } catch (Exception) { }
        _key = null;
        try { _event?.Dispose(); } catch (Exception) { }
        _event = null;
    }
}
