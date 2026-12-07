using System.Diagnostics;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Escritorios virtuales (T15c), en dos capas:
/// <list type="bullet">
/// <item><b>Estado</b> (robusto): lista, nombres y actual salen del registro (<c>HKCU\...\Explorer\VirtualDesktops</c>: <c>VirtualDesktopIDs</c>,
/// <c>CurrentVirtualDesktop</c>, <c>Desktops\{guid}\Name</c>; en algunos builds lo de la sesión va en <c>SessionInfo\&lt;sesión&gt;\VirtualDesktops</c>).
/// Mientras hay oyentes, <c>RegNotifyChangeKeyValue</c> (subárbol, con un evento y una espera del pool) pide una relectura agrupada en el
/// hilo de UI. Windows no escribe los ids hasta que hay un segundo escritorio: sin ids es uno solo.</item>
/// <item><b>Acciones</b> (API interna no documentada, <see cref="VirtualDesktopManager"/>): se prueba al empezar a escuchar; si no anda en este
/// build, el widget queda en solo lectura (<see cref="VirtualDesktopControl.ReadOnly"/>) y se registra por qué, una vez por motivo. Un motivo
/// pasajero (Explorador reiniciándose, registro a medio escribir) se vuelve a probar con el próximo cambio del registro, como mucho cada 30 s.</item>
/// </list>
/// Sin oyentes no hay vigilancia, ni hilo COM, ni objetos del Explorador.
/// </summary>
public sealed class VirtualDesktopWatcher : StatusWatcher<VirtualDesktopSnapshot>
{
    private const string MainPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    private const long ReprobeIntervalMs = 30_000;

    private static readonly string SessionPath = SessionKeyPath();

    private readonly Action<Action> _post;
    private VirtualDesktopManager? _manager;
    private RegistryWatch? _mainWatch, _sessionWatch;
    private VirtualDesktopControl _control = VirtualDesktopControl.Probing;
    private VirtualDesktopProbeFailure _failure = VirtualDesktopProbeFailure.None;
    private VirtualDesktopProbeFailure? _logged;
    private long _probedAt = long.MinValue / 2;
    private bool _probing;
    private int _generation;

    public VirtualDesktopWatcher(Action<Action> post) : base(post) => _post = post;

    protected override VirtualDesktopSnapshot Fallback => VirtualDesktopSnapshot.Single;

    protected override void OnStart()
    {
        _generation++;
        _control = VirtualDesktopControl.Probing;
        _mainWatch = RegistryWatch.TryStart(MainPath, OnRegistryChanged);
        if (_mainWatch is null) Log.Warn("escritorios: no se pudo vigilar HKCU\\" + MainPath + "; el widget no se actualiza solo");
        _sessionWatch = RegistryWatch.TryStart(SessionPath, OnRegistryChanged); // puede no existir: no es un error
        _manager = new VirtualDesktopManager(Environment.OSVersion.Version.Build, ReadRegistry);
        StartProbe();
    }

    protected override void OnStop()
    {
        _generation++;
        _mainWatch?.Dispose();
        _mainWatch = null;
        _sessionWatch?.Dispose();
        _sessionWatch = null;
        _manager?.Dispose();
        _manager = null;
        _probing = false;
        _control = VirtualDesktopControl.Probing;
    }

    protected override VirtualDesktopSnapshot Read() => VirtualDesktopRules.Resolve(ReadRegistry(), NameOf, _control);

    // ---- Acciones (hilo de UI) ----

    /// <summary>Cambia al escritorio <paramref name="index"/> del estado actual. En solo lectura abre la Vista de tareas.</summary>
    public void SwitchTo(int index)
    {
        VirtualDesktopSnapshot state = Current;
        if (!state.CanControl || _manager is null)
        {
            ShellLauncher.OpenTaskView();
            return;
        }
        if (index < 0 || index >= state.Count || index == state.CurrentIndex) return;
        Run(_manager.SwitchAsync(state.Desktops[index].Id));
    }

    /// <summary>Rueda: <paramref name="notches"/> muescas hacia arriba (positivas) van al anterior; sin dar la vuelta. Nada en solo lectura.</summary>
    public void Step(int notches)
    {
        VirtualDesktopSnapshot state = Current;
        if (!state.CanControl) return;
        SwitchTo(VirtualDesktopRules.WheelTarget(state.CurrentIndex, state.Count, notches));
    }

    public void Create()
    {
        if (Current.CanControl && _manager is not null) Run(_manager.CreateAsync());
    }

    /// <summary>Elimina el escritorio <paramref name="id"/> (sus ventanas pasan al vecino). Nada si es el único o no se puede controlar.</summary>
    public void Remove(Guid id)
    {
        VirtualDesktopSnapshot state = Current;
        if (!state.CanControl || _manager is null || !VirtualDesktopRules.CanRemove(state.Count) || id == Guid.Empty) return;
        Run(_manager.RemoveAsync(id));
    }

    /// <summary>Renombra el escritorio <paramref name="id"/> (<see cref="Guid.Empty"/> = el actual, cuando es el único); vacío vuelve al nombre por defecto.</summary>
    public void Rename(Guid id, string name)
    {
        if (!Current.CanControl || _manager is null) return;
        Run(_manager.RenameAsync(id, VirtualDesktopRules.CleanNewName(name)));
    }

    // Una acción que falló puede querer decir que la API dejó de andar (Explorador nuevo, build nuevo): se vuelve a probar.
    private async void Run(Task<bool> action)
    {
        int generation = _generation;
        try
        {
            bool ok = await action; // la continuación vuelve al hilo de UI (contexto del dispatcher)
            if (generation != _generation) return;
            if (!ok) StartProbe(force: true);
            Refresh();
        }
        catch (Exception ex) { Log.Warn("escritorios: falló una acción", ex); }
    }

    // ---- Prueba de la API ----

    private async void StartProbe(bool force = false)
    {
        if (_probing || _manager is null) return;
        long now = Environment.TickCount64;
        if (!force && now - _probedAt < ReprobeIntervalMs && _control != VirtualDesktopControl.Probing) return;
        _probing = true;
        _probedAt = now;
        int generation = _generation;
        VirtualDesktopManager manager = _manager;
        VirtualDesktopProbeFailure failure;
        try { failure = await manager.ProbeAsync(); }
        catch (Exception ex)
        {
            Log.Warn("escritorios: falló la prueba de la API interna", ex);
            failure = VirtualDesktopProbeFailure.CallFailed;
        }
        if (generation != _generation) return;
        _probing = false;
        _failure = failure;
        _control = VirtualDesktopRules.ControlFor(failure);
        if (_logged != failure)
        {
            _logged = failure;
            if (failure == VirtualDesktopProbeFailure.None)
                Log.Info($"escritorios: API interna en uso ({manager.LayoutName}, build {Environment.OSVersion.Version.Build})");
            else
                Log.Warn($"escritorios: solo lectura (build {Environment.OSVersion.Version.Build}): {VirtualDesktopRules.Describe(failure)}");
        }
        Refresh();
    }

    // Cualquier hilo (el del pool de la espera del registro).
    private void OnRegistryChanged()
    {
        RequestRefresh();
        _post(() =>
        {
            if (_control == VirtualDesktopControl.ReadOnly && VirtualDesktopRules.IsTransient(_failure)) StartProbe();
        });
    }

    // ---- Registro ----

    /// <summary>Lee ids y actual (cualquier hilo; nunca lanza: vacío si falla).</summary>
    public static VirtualDesktopRegistryState ReadRegistry()
    {
        try
        {
            using RegistryKey? main = Registry.CurrentUser.OpenSubKey(MainPath, writable: false);
            using RegistryKey? session = Registry.CurrentUser.OpenSubKey(SessionPath, writable: false);
            IReadOnlyList<Guid> ids = VirtualDesktopRules.ParseIds(main?.GetValue("VirtualDesktopIDs") as byte[]);
            if (ids.Count == 0) ids = VirtualDesktopRules.ParseIds(session?.GetValue("VirtualDesktopIDs") as byte[]);
            Guid? current = VirtualDesktopRules.ParseGuid(main?.GetValue("CurrentVirtualDesktop"))
                ?? VirtualDesktopRules.ParseGuid(session?.GetValue("CurrentVirtualDesktop"));
            return new VirtualDesktopRegistryState(ids, current);
        }
        catch (Exception ex)
        {
            Log.Warn("escritorios: no se pudo leer el registro", ex);
            return VirtualDesktopRegistryState.Empty;
        }
    }

    private static string SessionKeyPath()
    {
        using Process self = Process.GetCurrentProcess();
        return $@"Software\Microsoft\Windows\CurrentVersion\Explorer\SessionInfo\{self.SessionId}\VirtualDesktops";
    }

    private static string? NameOf(Guid id)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey($@"{MainPath}\Desktops\{id:B}", writable: false);
            return key?.GetValue("Name") as string;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>
    /// Vigila un subárbol del registro (nombres y valores) con <c>RegNotifyChangeKeyValue</c> asíncrono y <c>REG_NOTIFY_THREAD_AGNOSTIC</c>
    /// (no depende del hilo que lo armó): el hilo del pool que despierta lo vuelve a armar antes de avisar, así no se pierde un cambio.
    /// </summary>
    private sealed class RegistryWatch : IDisposable
    {
        private readonly object _gate = new();
        private readonly Action _changed;
        private RegistryKey? _key;
        private AutoResetEvent? _event;
        private RegisteredWaitHandle? _wait;

        private RegistryWatch(RegistryKey key, Action changed)
        {
            _key = key;
            _changed = changed;
        }

        /// <summary>null si la clave no existe o no se pudo vigilar.</summary>
        public static RegistryWatch? TryStart(string path, Action changed)
        {
            RegistryKey? key = null;
            try
            {
                key = Registry.CurrentUser.OpenSubKey(path, writable: false);
                if (key is null) return null;
                var watch = new RegistryWatch(key, changed);
                watch.Start();
                return watch;
            }
            catch (Exception ex)
            {
                Log.Warn("escritorios: no se pudo vigilar HKCU\\" + path, ex);
                key?.Dispose();
                return null;
            }
        }

        private void Start()
        {
            lock (_gate)
            {
                _event = new AutoResetEvent(false);
                Arm();
                _wait = ThreadPool.RegisterWaitForSingleObject(_event, OnSignaled, null, Timeout.Infinite, executeOnlyOnce: false);
            }
        }

        private void Arm()
        {
            WIN32_ERROR error = PInvoke.RegNotifyChangeKeyValue(
                new HKEY(_key!.Handle.DangerousGetHandle()), true,
                REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_NAME | REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_LAST_SET | REG_NOTIFY_FILTER.REG_NOTIFY_THREAD_AGNOSTIC,
                new HANDLE(_event!.SafeWaitHandle.DangerousGetHandle()), true);
            if (error != WIN32_ERROR.ERROR_SUCCESS) throw new InvalidOperationException($"RegNotifyChangeKeyValue devolvió {(uint)error}");
        }

        private void OnSignaled(object? state, bool timedOut)
        {
            lock (_gate)
            {
                if (_key is null) return;
                try { Arm(); }
                catch (Exception ex)
                {
                    Log.Warn("escritorios: se perdió la vigilancia del registro", ex);
                    ReleaseUnlocked();
                }
            }
            try { _changed(); }
            catch (Exception ex) { Log.Warn("escritorios: falló el aviso de cambio del registro", ex); }
        }

        public void Dispose()
        {
            lock (_gate) ReleaseUnlocked();
        }

        // Primero la espera (el pool deja de usar el evento), después la clave (cerrarla señala el evento) y por último el evento.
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
}
