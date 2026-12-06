using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Apps;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Multimedia del sistema por WinRT (<see cref="GlobalSystemMediaTransportControlsSessionManager"/>, T10a). Mismo contrato que
/// <see cref="StatusWatcher{T}"/>: una instancia por proceso; no escucha nada hasta que se engancha el primer oyente de
/// <see cref="Changed"/> y suelta todo al irse el último; todo el acceso es del hilo de UI y los avisos del sistema (hilos ajenos) solo
/// piden una relectura agrupada. La diferencia: leer las propiedades es asíncrono, así que la relectura es una tarea que se serializa
/// (si llega otro aviso mientras corre, repite) y la instantánea inicial llega un instante después de suscribirse.
/// <para>
/// Sesión elegida = la actual del sistema, salvo que el usuario elija otra (<see cref="ChooseSource"/>): se recuerda por AUMID hasta que
/// esa sesión desaparece. De la elegida se escuchan <c>MediaPropertiesChanged</c>, <c>PlaybackInfoChanged</c> y
/// <c>TimelinePropertiesChanged</c>. Las apps de multimedia fallan seguido: toda excepción de WinRT se registra y no sale de acá.
/// Los comandos habilitados dependen de lo que la sesión declara (<c>PlaybackInfo.Controls</c>).
/// </para>
/// <para>
/// La miniatura no viaja en la instantánea: <see cref="ReadThumbnailAsync"/> la pide (una lectura compartida por versión).
/// <see cref="MediaSnapshot.ArtVersion"/> avisa cuándo pudo cambiar. Los títulos no se registran en el log.
/// </para>
/// </summary>
public sealed class MediaWatcher : IDisposable
{
    private const int MaxThumbnailBytes = 4 * 1024 * 1024;

    private readonly Action<Action> _post;
    private readonly AppShell? _shell;
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _resolving = new(StringComparer.OrdinalIgnoreCase);

    private readonly TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, SessionsChangedEventArgs> _onSessions;
    private readonly TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, CurrentSessionChangedEventArgs> _onCurrent;
    private readonly TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> _onProperties;
    private readonly TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> _onPlayback;
    private readonly TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> _onTimeline;

    private Action<MediaSnapshot>? _changed;
    private MediaSnapshot _current = MediaSnapshot.None;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private string? _chosen;
    private int _generation, _pending, _artVersion;
    private bool _running, _refreshing, _again, _disposed;

    // Miniatura en curso o ya leída para (sesión, versión): la comparten la barra y el panel.
    private (string AppId, int Version)? _thumbKey;
    private Task<byte[]?>? _thumbTask;

    /// <param name="post">Ejecuta una acción en el hilo de UI; se puede llamar desde cualquier hilo.</param>
    /// <param name="shell">Para resolver el nombre de la app por su AUMID (opcional: sin él se muestra el AUMID limpio).</param>
    public MediaWatcher(Action<Action> post, AppShell? shell = null)
    {
        _post = post;
        _shell = shell;
        _onSessions = (_, _) => RequestRefresh();
        _onCurrent = (_, _) => RequestRefresh();
        _onProperties = (_, _) =>
        {
            Interlocked.Increment(ref _artVersion); // pudo cambiar la miniatura
            RequestRefresh();
        };
        _onPlayback = (_, _) => RequestRefresh();
        _onTimeline = (_, _) => RequestRefresh();
    }

    /// <summary>Cambió la instantánea (ya en el hilo de UI). Enganchar el primer oyente arranca la vigilancia; soltar el último la detiene.</summary>
    public event Action<MediaSnapshot>? Changed
    {
        add
        {
            bool first = _changed is null;
            _changed += value;
            if (first && _changed is not null) Start();
        }
        remove
        {
            _changed -= value;
            if (_changed is null) Stop();
        }
    }

    /// <summary>
    /// La última instantánea publicada (también detenido: así una vista recreada arranca ya con el ancho correcto; la primera relectura
    /// al suscribirse la corrige si cambió).
    /// </summary>
    public MediaSnapshot Current => _current;

    /// <summary>Sigue a la sesión que el sistema considera actual (<paramref name="appId"/> null) o fija la del AUMID dado hasta que desaparezca.</summary>
    public void ChooseSource(string? appId)
    {
        _chosen = string.IsNullOrEmpty(appId) ? null : appId;
        RequestRefresh();
    }

    // ---- Comandos (hilo de UI; lo que la sesión no acepte se registra y no pasa nada) ----

    public void PlayPause() => Run("reproducir/pausar", static s => s.TryTogglePlayPauseAsync());

    public void Next() => Run("siguiente", static s => s.TrySkipNextAsync());

    public void Previous() => Run("anterior", static s => s.TrySkipPreviousAsync());

    /// <summary>Salta a <paramref name="position"/> (en la escala de la línea de tiempo de la app: entre Start y End).</summary>
    public void Seek(TimeSpan position)
    {
        long ticks = Math.Max(0, position.Ticks);
        Run("buscar", s => s.TryChangePlaybackPositionAsync(ticks));
    }

    private void Run(string what, Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> command)
    {
        if (_session is { } session) _ = RunAsync(what, session, command);
    }

    private static async Task RunAsync(string what, GlobalSystemMediaTransportControlsSession session, Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> command)
    {
        try
        {
            if (!await command(session)) Log.Info($"multimedia: la sesión no aceptó '{what}'");
        }
        catch (Exception ex)
        {
            Log.Warn($"multimedia: falló '{what}'", ex);
        }
    }

    // ---- Miniatura ----

    /// <summary>
    /// Los bytes de la imagen de portada de la sesión elegida (PNG/JPEG del reproductor), o null si no hay o falla. Una sola lectura por
    /// sesión y <see cref="MediaSnapshot.ArtVersion"/>: quien la pide a la vez (barra y panel) comparte el resultado. La App la decodifica
    /// al tamaño final.
    /// </summary>
    public Task<byte[]?> ReadThumbnailAsync()
    {
        GlobalSystemMediaTransportControlsSession? session = _session;
        if (session is null) return Task.FromResult<byte[]?>(null);
        var key = (SafeAppId(session), Volatile.Read(ref _artVersion));
        if (_thumbKey == key && _thumbTask is not null) return _thumbTask;
        _thumbKey = key;
        return _thumbTask = ReadThumbnailCoreAsync(session);
    }

    private static async Task<byte[]?> ReadThumbnailCoreAsync(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            GlobalSystemMediaTransportControlsSessionMediaProperties? properties = await session.TryGetMediaPropertiesAsync();
            IRandomAccessStreamReference? reference = properties?.Thumbnail;
            if (reference is null) return null;
            using IRandomAccessStreamWithContentType stream = await reference.OpenReadAsync();
            ulong size = stream.Size;
            if (size == 0 || size > MaxThumbnailBytes) return null;
            byte[] bytes = new byte[(int)size];
            using Stream input = stream.AsStreamForRead();
            int read = 0;
            while (read < bytes.Length)
            {
                int n = await input.ReadAsync(bytes.AsMemory(read));
                if (n == 0) break;
                read += n;
            }
            return read == bytes.Length ? bytes : null;
        }
        catch (Exception ex)
        {
            Log.Warn("multimedia: no se pudo leer la miniatura", ex);
            return null;
        }
    }

    // ---- Vigilancia ----

    private void Start()
    {
        if (_running || _disposed) return;
        _running = true;
        _ = StartAsync(++_generation);
    }

    private async Task StartAsync(int generation)
    {
        try
        {
            GlobalSystemMediaTransportControlsSessionManager manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (generation != _generation || !_running)
                return; // se soltó mientras se pedía
            _manager = manager;
            manager.SessionsChanged += _onSessions;
            manager.CurrentSessionChanged += _onCurrent;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            Log.Warn("multimedia: falló el arranque; sin avisos en vivo", ex);
        }
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;
        _generation++; // lo que esté en vuelo se descarta
        try
        {
            if (_manager is { } manager)
            {
                manager.SessionsChanged -= _onSessions;
                manager.CurrentSessionChanged -= _onCurrent;
            }
        }
        catch (Exception ex) { Log.Warn("multimedia: falló la detención", ex); }
        _manager = null;
        Unhook();
        _thumbKey = null;
        _thumbTask = null; // los bytes no se retienen con la vigilancia detenida
    }

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
        _changed = null;
    }

    /// <summary>Lo que llaman los avisos del sistema, desde cualquier hilo: pide una relectura en el hilo de UI (una por ráfaga).</summary>
    private void RequestRefresh()
    {
        if (_disposed || Interlocked.Exchange(ref _pending, 1) == 1) return;
        _post(() =>
        {
            Volatile.Write(ref _pending, 0);
            _ = RefreshAsync();
        });
    }

    // Serializada: un aviso que llega con una lectura en curso la repite al terminar.
    private async Task RefreshAsync()
    {
        if (!_running || _disposed) return;
        if (_refreshing)
        {
            _again = true;
            return;
        }
        _refreshing = true;
        try
        {
            do
            {
                _again = false;
                await RefreshOnceAsync();
            }
            while (_again && _running);
        }
        catch (Exception ex)
        {
            Log.Warn("multimedia: falló la lectura", ex);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RefreshOnceAsync()
    {
        int generation = _generation;
        GlobalSystemMediaTransportControlsSessionManager? manager = _manager;
        if (manager is null) return;

        var sessions = new List<GlobalSystemMediaTransportControlsSession>();
        foreach (GlobalSystemMediaTransportControlsSession candidate in manager.GetSessions())
        {
            if (SafeStatus(candidate) != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed) sessions.Add(candidate);
        }

        GlobalSystemMediaTransportControlsSession? chosen = null;
        if (_chosen is { } wanted)
        {
            chosen = sessions.FirstOrDefault(s => SafeAppId(s).Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (chosen is null) _chosen = null; // la sesión elegida desapareció: vuelve a seguir a la del sistema
        }
        if (chosen is null)
        {
            GlobalSystemMediaTransportControlsSession? system = null;
            try { system = manager.GetCurrentSession(); }
            catch (Exception ex) { Log.Warn("multimedia: no se pudo leer la sesión actual", ex); }
            chosen = system is not null && sessions.Any(s => ReferenceEquals(s, system) || SafeAppId(s) == SafeAppId(system))
                ? sessions.First(s => ReferenceEquals(s, system) || SafeAppId(s) == SafeAppId(system))
                : sessions.FirstOrDefault();
        }

        Hook(chosen);
        MediaSnapshot snapshot = chosen is null ? MediaSnapshot.None : await BuildAsync(chosen, sessions);
        if (generation != _generation || !_running) return;
        Publish(snapshot);
    }

    private void Publish(MediaSnapshot snapshot)
    {
        if (snapshot.Equals(_current)) return;
        _current = snapshot;
        _changed?.Invoke(snapshot);
    }

    /// <summary>Se engancha a la sesión elegida (y suelta la anterior). Otra sesión cuenta como nueva miniatura.</summary>
    private void Hook(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(_session, session)) return;
        Unhook();
        _session = session;
        Interlocked.Increment(ref _artVersion);
        if (session is null) return;
        try
        {
            session.MediaPropertiesChanged += _onProperties;
            session.PlaybackInfoChanged += _onPlayback;
            session.TimelinePropertiesChanged += _onTimeline;
        }
        catch (Exception ex)
        {
            Log.Warn("multimedia: no se pudo escuchar la sesión", ex);
        }
    }

    private void Unhook()
    {
        if (_session is not { } session) return;
        _session = null;
        try
        {
            session.MediaPropertiesChanged -= _onProperties;
            session.PlaybackInfoChanged -= _onPlayback;
            session.TimelinePropertiesChanged -= _onTimeline;
        }
        catch (Exception ex)
        {
            Log.Warn("multimedia: no se pudo soltar la sesión", ex);
        }
    }

    private async Task<MediaSnapshot> BuildAsync(GlobalSystemMediaTransportControlsSession session, List<GlobalSystemMediaTransportControlsSession> sessions)
    {
        string appId = SafeAppId(session);
        GlobalSystemMediaTransportControlsSessionPlaybackInfo? info = null;
        GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline = null;
        GlobalSystemMediaTransportControlsSessionMediaProperties? properties = null;
        try { info = session.GetPlaybackInfo(); }
        catch (Exception ex) { Log.Warn("multimedia: no se pudo leer el estado de reproducción", ex); }
        try { timeline = session.GetTimelineProperties(); }
        catch (Exception ex) { Log.Warn("multimedia: no se pudo leer la línea de tiempo", ex); }
        try { properties = await session.TryGetMediaPropertiesAsync(); }
        catch (Exception ex) { Log.Warn("multimedia: no se pudieron leer las propiedades", ex); }

        GlobalSystemMediaTransportControlsSessionPlaybackControls? controls = info?.Controls;
        bool playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        double rate = info?.PlaybackRate is { } r && double.IsFinite(r) && r > 0 ? r : 1;

        var sources = new List<MediaSource>();
        foreach (GlobalSystemMediaTransportControlsSession s in sessions)
        {
            string id = SafeAppId(s);
            if (id.Length > 0 && !sources.Any(x => x.AppId.Equals(id, StringComparison.OrdinalIgnoreCase))) sources.Add(new MediaSource(id, AppName(id)));
        }
        sources.Sort(static (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.AppName, b.AppName));

        return new MediaSnapshot(
            HasSession: true,
            Title: properties?.Title ?? "",
            Artist: properties?.Artist ?? "",
            Album: properties?.AlbumTitle ?? "",
            AppName: AppName(appId),
            AppId: appId,
            IsPlaying: playing,
            CanPlayPause: controls is not null && (controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled),
            CanNext: controls?.IsNextEnabled == true,
            CanPrevious: controls?.IsPreviousEnabled == true,
            CanSeek: controls?.IsPlaybackPositionEnabled == true,
            Start: timeline?.StartTime ?? TimeSpan.Zero,
            End: timeline?.EndTime ?? TimeSpan.Zero,
            Position: timeline?.Position ?? TimeSpan.Zero,
            LastUpdated: timeline?.LastUpdatedTime ?? default,
            PlaybackRate: rate,
            ArtVersion: Volatile.Read(ref _artVersion),
            Sources: sources);
    }

    private static string SafeAppId(GlobalSystemMediaTransportControlsSession session)
    {
        try { return session.SourceAppUserModelId ?? ""; }
        catch (Exception) { return ""; }
    }

    private static GlobalSystemMediaTransportControlsSessionPlaybackStatus SafeStatus(GlobalSystemMediaTransportControlsSession session)
    {
        try { return session.GetPlaybackInfo().PlaybackStatus; }
        catch (Exception) { return GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped; }
    }

    // ---- Nombre de la app (hilo de UI) ----

    /// <summary>El nombre del shell si ya se resolvió; si no, el AUMID limpio y se pide el del shell (al llegar, se relee).</summary>
    private string AppName(string appId)
    {
        if (appId.Length == 0) return "";
        if (_names.TryGetValue(appId, out string? name)) return name;
        string fallback = MediaText.CleanAppName(appId);
        if (_shell is not null && _resolving.Add(appId)) _ = ResolveNameAsync(appId, _shell);
        return fallback.Length > 0 ? fallback : appId;
    }

    private async Task ResolveNameAsync(string appId, AppShell shell)
    {
        string? resolved = null;
        try { resolved = await shell.ResolveAppNameAsync(appId); }
        catch (Exception ex) { Log.Warn("multimedia: no se pudo resolver el nombre de la app", ex); }
        // Siempre se anota algo (el nombre limpio si el shell no la conoce): no se vuelve a preguntar.
        string value = !string.IsNullOrWhiteSpace(resolved) ? resolved.Trim() : MediaText.CleanAppName(appId);
        _post(() =>
        {
            _names[appId] = value.Length > 0 ? value : appId;
            if (_running) RequestRefresh();
        });
    }
}
