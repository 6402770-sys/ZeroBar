using Windows.UI.Notifications;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// "No molestar" (T15d3), en dos capas (ver docs/SPIKE-donotdisturb.md):
/// <list type="bullet">
/// <item><b>Estado</b> (API pública de WinRT): <c>ToastNotificationManager.GetDefault().NotificationMode</c> y su evento
/// <c>NotificationModeChanged</c>, enganchado solo mientras hay oyentes de <see cref="StatusWatcher{T}.Changed"/>. Encendido = el modo efectivo no
/// es "sin restricciones". El evento llega en un hilo del sistema: solo pide una relectura en el hilo de UI. Si <c>GetDefault()</c> falla,
/// <see cref="DoNotDisturbState.Available"/> es false.</item>
/// <item><b>Perfil elegido y alternar</b> (<see cref="QuietHours"/>, API interna): al empezar a escuchar y en cada cambio se lee el perfil que
/// eligió el usuario; si el modo efectivo está encendido y ese perfil es "sin restricciones", lo encendió una regla automática
/// (<see cref="DoNotDisturbState.ByRule"/>). <see cref="ToggleAsync"/> escribe el perfil y confirma con el evento público dentro de
/// <see cref="ConfirmTimeout"/>; si la prueba o la confirmación fallan, <see cref="DoNotDisturbState.CanToggle"/> queda en false el resto de la
/// sesión (un solo aviso en el log) y el clic abre Configuración.</item>
/// </list>
/// Sin oyentes no hay evento, ni hilo COM, ni lecturas.
/// </summary>
public sealed class DoNotDisturbWatcher : StatusWatcher<DoNotDisturbState>
{
    public static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(2);

    private readonly Action<Action> _post;
    private ToastNotificationManagerForUser? _manager;
    private bool _managerFailed;
    private QuietHours? _quiet;
    private string? _userProfile;
    private bool _canToggle = true; // optimista hasta la primera prueba; una vez en false no vuelve en la sesión
    private bool _toggling;
    private int _generation;

    public DoNotDisturbWatcher(Action<Action> post) : base(post) => _post = post;

    protected override DoNotDisturbState Fallback => DoNotDisturbState.Unavailable;

    protected override void OnStart()
    {
        _generation++;
        if (Manager() is { } manager) manager.NotificationModeChanged += OnModeChanged;
        ReloadProfile();
    }

    protected override void OnStop()
    {
        _generation++;
        if (_manager is { } manager) manager.NotificationModeChanged -= OnModeChanged;
        if (!_toggling) ReleaseQuiet(); // si hay un clic en curso, lo suelta él al terminar
        _userProfile = null;
    }

    private void ReleaseQuiet()
    {
        _quiet?.Dispose();
        _quiet = null;
    }

    protected override DoNotDisturbState Read()
    {
        ToastNotificationMode? mode = Mode();
        return mode is null
            ? DoNotDisturbState.Unavailable
            : DoNotDisturbText.Resolve(true, mode != ToastNotificationMode.Unrestricted, _userProfile, _canToggle);
    }

    // ---- WinRT (público) ----

    private ToastNotificationManagerForUser? Manager()
    {
        if (_manager is not null || _managerFailed) return _manager;
        try { _manager = ToastNotificationManager.GetDefault(); }
        catch (Exception ex)
        {
            _managerFailed = true;
            Log.Warn("no molestar: ToastNotificationManager.GetDefault falló; el widget queda sin disponibilidad", ex);
        }
        return _manager;
    }

    // Se puede llamar desde cualquier hilo (el evento y la confirmación del clic).
    private ToastNotificationMode? Mode()
    {
        try { return Manager()?.NotificationMode; }
        catch (Exception ex)
        {
            Log.Warn("no molestar: no se pudo leer NotificationMode", ex);
            return null;
        }
    }

    private void OnModeChanged(ToastNotificationManagerForUser sender, object args)
    {
        RequestRefresh();
        int generation = Volatile.Read(ref _generation);
        _post(() =>
        {
            if (generation == _generation) ReloadProfile();
        });
    }

    // ---- Perfil elegido (API interna) ----

    private async void ReloadProfile()
    {
        if (!_canToggle) return;
        int generation = _generation;
        QuietHoursReading reading;
        try { reading = await (_quiet ??= new QuietHours()).ReadAsync(); }
        catch (Exception ex) // async void: nada se puede escapar
        {
            Log.Warn("no molestar: falló al leer el perfil", ex);
            return;
        }
        // Vuelve en el hilo de UI (contexto de WPF). Si se dejó de escuchar mientras tanto, el resultado se descarta.
        if (generation != _generation) return;
        if (!reading.Ok)
        {
            DisableToggle($"la prueba de IQuietHoursSettings falló ({reading.Failure})");
            return;
        }
        _userProfile = reading.Profile;
        RequestRefresh();
    }

    private void DisableToggle(string reason)
    {
        if (!_canToggle) return;
        _canToggle = false;
        Log.Warn($"no molestar: {reason}; solo lectura, el clic abre Configuración");
        RequestRefresh();
    }

    // ---- Alternar (hilo de UI) ----

    /// <summary>
    /// Enciende ("solo prioritarias", lo que hace Windows 11) o apaga ("sin restricciones") según el modo efectivo, y confirma con el evento
    /// público dentro de <see cref="ConfirmTimeout"/>. false = no se pudo (API interna caída, regla automática activa o sin confirmación): quien
    /// llama abre Configuración. Un clic mientras otro está en curso no hace nada (true).
    /// </summary>
    public async Task<bool> ToggleAsync()
    {
        if (_toggling) return true;
        if (!_canToggle || Mode() is not { } mode) return false;
        _toggling = true;
        int generation = _generation;
        try
        {
            QuietHours quiet = _quiet ??= new QuietHours();
            QuietHoursReading reading = await quiet.ReadAsync();
            if (!reading.Ok)
            {
                DisableToggle($"la prueba de IQuietHoursSettings falló ({reading.Failure})");
                return false;
            }
            _userProfile = reading.Profile;
            bool on = mode != ToastNotificationMode.Unrestricted;
            if (on && reading.Profile == QuietHoursProfiles.Unrestricted)
            {
                RequestRefresh(); // la encendió una regla automática: no se puede prometer apagarla
                return false;
            }

            bool wantOn = !on;
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnChanged(ToastNotificationManagerForUser sender, object args) => changed.TrySetResult();
            ToastNotificationManagerForUser manager = Manager()!;
            manager.NotificationModeChanged += OnChanged;
            try
            {
                if (!await quiet.SetAsync(wantOn ? QuietHoursProfiles.PriorityOnly : QuietHoursProfiles.Unrestricted))
                {
                    DisableToggle("IQuietHoursSettings no aceptó el cambio de perfil");
                    return false;
                }
                try { await changed.Task.WaitAsync(ConfirmTimeout); }
                catch (TimeoutException) { /* se mira el modo igual: el evento puede haber llegado antes de engancharlo */ }
                if (Mode() is { } now && (now != ToastNotificationMode.Unrestricted) == wantOn)
                {
                    _userProfile = wantOn ? QuietHoursProfiles.PriorityOnly : QuietHoursProfiles.Unrestricted;
                    RequestRefresh();
                    return true;
                }
                DisableToggle($"el modo no cambió a {(wantOn ? "encendido" : "apagado")} dentro de {ConfirmTimeout.TotalSeconds:0} s");
                return false;
            }
            finally
            {
                manager.NotificationModeChanged -= OnChanged;
            }
        }
        catch (Exception ex)
        {
            Log.Warn("no molestar: falló al alternar", ex);
            DisableToggle("falló al alternar");
            return false;
        }
        finally
        {
            _toggling = false;
            if (generation != _generation) ReleaseQuiet(); // se dejó de escuchar mientras tanto
        }
    }
}
