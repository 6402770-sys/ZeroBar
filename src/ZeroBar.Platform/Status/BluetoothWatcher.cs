using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Bluetooth por WinRT (T15b): el radio (<c>Windows.Devices.Radios</c>, como <see cref="WifiService"/> con el Wi-Fi: mismo acceso y mismo manejo
/// de errores) y los dispositivos emparejados, clásicos y LE, con dos <c>DeviceWatcher</c> (selectores <c>GetDeviceSelectorFromPairingState(true)</c>)
/// que piden <c>System.Devices.Aep.IsConnected</c>. Todo por eventos y solo mientras hay un oyente de <see cref="StatusWatcher{T}.Changed"/>
/// (celda o panel): al engancharse el primero arrancan los dos vigilantes y se busca el radio; al irse el último se sueltan.
/// Los eventos llegan en hilos del sistema: tocan solo el diccionario (bajo lock) y piden una relectura en el hilo de UI.
/// <para>Limitación: el radio se busca al arrancar y en <see cref="ReloadRadioAsync"/> (al abrir el panel); si se enchufa o saca un adaptador USB con
/// la celda ya cargada, se nota recién al abrir el panel.</para>
/// </summary>
public sealed class BluetoothWatcher : StatusWatcher<BluetoothSnapshot>
{
    private const string IsConnected = "System.Devices.Aep.IsConnected";

    private readonly object _lock = new();
    private readonly Dictionary<string, PairedDevice> _devices = new();
    private readonly List<DeviceWatcher> _watchers = [];
    private Radio? _radio;
    private bool _radioAllowed, _radioKnown;
    private int _generation;

    public BluetoothWatcher(Action<Action> post) : base(post) { }

    protected override BluetoothSnapshot Fallback => BluetoothSnapshot.Unknown;

    /// <summary>El radio existe y Windows dejó controlarlo (si no, el interruptor del panel queda deshabilitado).</summary>
    public bool CanControlRadio => _radio is not null && _radioAllowed;

    protected override void OnStart()
    {
        int generation = Interlocked.Increment(ref _generation);
        lock (_lock) _devices.Clear();
        _radioKnown = false;
        StartWatcher(Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true));
        StartWatcher(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true));
        _ = LoadRadioAsync(generation);
    }

    protected override void OnStop()
    {
        Interlocked.Increment(ref _generation);
        foreach (DeviceWatcher watcher in _watchers) StopWatcher(watcher);
        _watchers.Clear();
        SetRadio(null);
        lock (_lock) _devices.Clear();
    }

    protected override BluetoothSnapshot Read()
    {
        if (!_radioKnown) return BluetoothSnapshot.Unknown;
        Radio? radio = _radio;
        if (radio is null) return BluetoothSnapshot.NoAdapter;
        BluetoothRadio state;
        try { state = radio.State == RadioState.On ? BluetoothRadio.On : BluetoothRadio.Off; }
        catch (Exception ex)
        {
            Log.Warn("bluetooth: no se pudo leer el estado del radio", ex);
            state = BluetoothRadio.Off;
        }
        PairedDevice[] devices;
        lock (_lock) devices = _devices.Values.ToArray();
        return new BluetoothSnapshot(state, BluetoothText.Arrange(devices));
    }

    // ---- Radio ----

    /// <summary>Busca de nuevo el radio (al abrir el panel: el adaptador o el permiso pueden haber cambiado) y avisa si cambió algo.</summary>
    public Task ReloadRadioAsync() => LoadRadioAsync(Volatile.Read(ref _generation));

    private async Task LoadRadioAsync(int generation)
    {
        Radio? found = null;
        bool allowed = false;
        try
        {
            RadioAccessStatus access = await Radio.RequestAccessAsync();
            IReadOnlyList<Radio> radios = await Radio.GetRadiosAsync();
            found = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            allowed = access == RadioAccessStatus.Allowed;
            if (found is not null && !allowed) Log.Info($"bluetooth: no se puede controlar el radio ({access})");
        }
        catch (Exception ex)
        {
            Log.Warn("bluetooth: no se pudo leer el radio", ex);
        }
        // Vuelve en el hilo de UI (contexto de WPF). Si el vigilante se detuvo mientras tanto, el resultado se descarta.
        if (generation != Volatile.Read(ref _generation)) return;
        SetRadio(found);
        _radioAllowed = allowed;
        _radioKnown = true;
        RequestRefresh();
    }

    private void SetRadio(Radio? radio)
    {
        if (ReferenceEquals(_radio, radio)) return;
        if (_radio is { } old) old.StateChanged -= OnRadioStateChanged;
        _radio = radio;
        if (radio is not null) radio.StateChanged += OnRadioStateChanged;
        if (radio is null) _radioKnown = false;
    }

    private void OnRadioStateChanged(Radio sender, object args) => RequestRefresh();

    /// <summary>Enciende o apaga el radio. false si no se pudo (sin radio, acceso denegado o error); queda en el log.</summary>
    public async Task<bool> SetRadioAsync(bool on)
    {
        Radio? radio = _radio;
        if (radio is null) return false;
        try
        {
            RadioAccessStatus access = await Radio.RequestAccessAsync();
            _radioAllowed = access == RadioAccessStatus.Allowed;
            if (!_radioAllowed)
            {
                Log.Warn($"bluetooth: acceso al radio denegado ({access})");
                return false;
            }
            RadioAccessStatus result = await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
            Log.Info($"bluetooth: radio {(on ? "encendido" : "apagado")}: {result}");
            return result == RadioAccessStatus.Allowed;
        }
        catch (Exception ex)
        {
            Log.Warn("bluetooth: no se pudo cambiar el radio", ex);
            return false;
        }
    }

    // ---- Dispositivos ----

    private void StartWatcher(string selector)
    {
        try
        {
            DeviceWatcher watcher = DeviceInformation.CreateWatcher(selector, [IsConnected], DeviceInformationKind.AssociationEndpoint);
            watcher.Added += OnAdded;
            watcher.Updated += OnUpdated;
            watcher.Removed += OnRemoved;
            watcher.Start();
            _watchers.Add(watcher);
        }
        catch (Exception ex)
        {
            Log.Warn("bluetooth: no se pudo vigilar los dispositivos", ex);
        }
    }

    private void StopWatcher(DeviceWatcher watcher)
    {
        try
        {
            watcher.Added -= OnAdded;
            watcher.Updated -= OnUpdated;
            watcher.Removed -= OnRemoved;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
        }
        catch (Exception ex)
        {
            Log.Warn("bluetooth: no se pudo detener el vigilante de dispositivos", ex);
        }
    }

    private void OnAdded(DeviceWatcher sender, DeviceInformation info)
    {
        bool connected = info.Properties.TryGetValue(IsConnected, out object? value) && value is true;
        lock (_lock) _devices[info.Id] = new PairedDevice(info.Id, info.Name ?? "", connected);
        RequestRefresh();
    }

    private void OnUpdated(DeviceWatcher sender, DeviceInformationUpdate update)
    {
        lock (_lock)
        {
            if (!_devices.TryGetValue(update.Id, out PairedDevice? device)) return;
            if (update.Properties.TryGetValue(IsConnected, out object? value)) device = device with { Connected = value is true };
            _devices[update.Id] = device;
        }
        RequestRefresh();
    }

    private void OnRemoved(DeviceWatcher sender, DeviceInformationUpdate update)
    {
        lock (_lock) _devices.Remove(update.Id);
        RequestRefresh();
    }
}
