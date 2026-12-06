using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;
using Windows.Win32.Media.Audio.Endpoints;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Shell.PropertiesSystem;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Volumen del dispositivo de salida predeterminado (eRender/eMultimedia) por Core Audio: <c>IAudioEndpointVolume</c> con
/// <c>RegisterControlChangeNotify</c> y <c>IMMNotificationClient</c> para pasarse al dispositivo nuevo cuando cambia el predeterminado.
/// Todo el COM corre en el hilo de UI; los callbacks (hilos del sistema) solo piden una relectura (<see cref="StatusWatcher{T}.RequestRefresh"/>)
/// y, si fue un evento de dispositivos, marcan que hay que volver a elegir el dispositivo antes de leer. Sin polling.
/// </summary>
public sealed unsafe class AudioEndpointWatcher : StatusWatcher<VolumeSnapshot>
{
    /// <summary>Contexto de los cambios que hace ZeroBar (para distinguirlos en <c>OnNotify</c> si hace falta).</summary>
    private static readonly Guid OwnContext = new("6C1E5E0B-6E8A-4E4B-9B64-5A4F0B7E1A02");

    private static readonly void** VolumeVtbl;
    private static readonly void** NotifyVtbl;

    private IMMDeviceEnumerator* _enumerator;
    private void* _notifyClient;
    private Endpoint? _endpoint;
    private int _reconcile;

    static AudioEndpointWatcher()
    {
        VolumeVtbl = ManagedComObject.CreateVtable((nint)(delegate* unmanaged[Stdcall]<void*, AUDIO_VOLUME_NOTIFICATION_DATA*, int>)&OnVolumeNotify);
        NotifyVtbl = ManagedComObject.CreateVtable(
            (nint)(delegate* unmanaged[Stdcall]<void*, char*, uint, int>)&OnDeviceStateChanged,
            (nint)(delegate* unmanaged[Stdcall]<void*, char*, int>)&OnDeviceAdded,
            (nint)(delegate* unmanaged[Stdcall]<void*, char*, int>)&OnDeviceRemoved,
            (nint)(delegate* unmanaged[Stdcall]<void*, int, int, char*, int>)&OnDefaultDeviceChanged,
            (nint)(delegate* unmanaged[Stdcall]<void*, char*, PROPERTYKEY, int>)&OnPropertyValueChanged);
    }

    private readonly Action<Action> _ui;
    private int _outputsPending;

    public AudioEndpointWatcher(Action<Action> post) : base(post) => _ui = post;

    protected override VolumeSnapshot Fallback => VolumeSnapshot.NoDevice;

    /// <summary>
    /// Cambió la lista de salidas activas o cuál es la predeterminada (dispositivo agregado, quitado, con otro estado o nuevo
    /// predeterminado de salida). Llega en el hilo de UI, agrupado (una ráfaga = un aviso), y solo mientras la vigilancia está en marcha
    /// (es decir, mientras hay oyentes de <c>Changed</c>); engancharlo no la arranca. Quien lo use relee <see cref="ListOutputs"/>.
    /// </summary>
    public event Action? OutputsChanged;

    // ---- Subir o bajar el volumen (hilo de UI, con la vigilancia en marcha) ----

    /// <summary>
    /// Mueve el volumen <paramref name="notches"/> muescas de la rueda (positivo sube; 2 puntos por muesca, acotado a 0-100). Si estaba
    /// silenciado y sube, también quita el silencio. Sin dispositivo no hace nada.
    /// </summary>
    public void ChangeVolume(int notches)
    {
        if (_endpoint is not { } endpoint || notches == 0) return;
        try
        {
            VolumeSnapshot now = endpoint.Read();
            endpoint.SetLevel(VolumeText.AfterWheel(now.Level, notches));
            if (now.Muted && notches > 0) endpoint.SetMute(false);
        }
        catch (Exception ex)
        {
            Log.Warn("volumen: no se pudo cambiar el volumen", ex);
        }
        Refresh();
    }

    /// <summary>
    /// Pone el volumen en <paramref name="level"/> (0-100 absoluto). Si estaba silenciado, quita el silencio (como Windows al mover el
    /// control); si no, no toca el silencio. Sin dispositivo no hace nada.
    /// </summary>
    public void SetLevel(int level)
    {
        if (_endpoint is not { } endpoint) return;
        try
        {
            bool muted = endpoint.Read().Muted;
            endpoint.SetLevel(level);
            if (muted) endpoint.SetMute(false);
        }
        catch (Exception ex)
        {
            Log.Warn("volumen: no se pudo fijar el volumen", ex);
        }
        Refresh();
    }

    /// <summary>Silencia o quita el silencio del dispositivo actual, sin tocar el nivel. Sin dispositivo no hace nada.</summary>
    public void SetMuted(bool muted)
    {
        if (_endpoint is not { } endpoint) return;
        try { endpoint.SetMute(muted); }
        catch (Exception ex) { Log.Warn("volumen: no se pudo cambiar el silencio", ex); }
        Refresh();
    }

    /// <summary>
    /// Pico de audio (0-1) que suena ahora por el dispositivo de salida predeterminado (<c>IAudioMeterInformation</c>, el mismo medidor que
    /// usa el mezclador de Windows): para el visualizer del widget de multimedia. 0 sin dispositivo, sin vigilancia en marcha (hay que
    /// tener algún oyente de <c>Changed</c>) o si falla. Hilo de UI; no suscribe nada, es una lectura puntual.
    /// </summary>
    public float ReadPeak() => _endpoint?.ReadPeak() ?? 0f;

    // ---- Salidas de audio (hilo de UI) ----

    /// <summary>
    /// Las salidas activas (<c>eRender</c>, <c>DEVICE_STATE_ACTIVE</c>) ordenadas por nombre, con la predeterminada marcada. Vacía si no
    /// hay ninguna o si falla (se registra). Usa el enumerador de la vigilancia o, sin ella, uno propio que se suelta al terminar.
    /// </summary>
    public IReadOnlyList<AudioOutput> ListOutputs()
    {
        IMMDeviceEnumerator* enumerator = _enumerator;
        bool own = false;
        try
        {
            if (enumerator is null)
            {
                MMDeviceEnumerator.CreateInstance(out enumerator).ThrowOnFailure();
                own = true;
            }
            return EnumerateOutputs(enumerator);
        }
        catch (Exception ex)
        {
            Log.Warn("volumen: no se pudieron listar las salidas", ex);
            return [];
        }
        finally
        {
            if (own && enumerator is not null) enumerator->Release();
        }
    }

    private static IReadOnlyList<AudioOutput> EnumerateOutputs(IMMDeviceEnumerator* enumerator)
    {
        string? defaultId = Endpoint.DefaultId(enumerator);
        IMMDeviceCollection* devices = null;
        var outputs = new List<AudioOutput>();
        try
        {
            enumerator->EnumAudioEndpoints(EDataFlow.eRender, DEVICE_STATE.DEVICE_STATE_ACTIVE, &devices);
            uint count = 0;
            devices->GetCount(&count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice* device = null;
                try
                {
                    devices->Item(i, &device);
                    string id = Endpoint.IdOf(device);
                    outputs.Add(new AudioOutput(id, Endpoint.FriendlyName(device) ?? id, id == defaultId));
                }
                catch (COMException ex) { Log.Warn("volumen: no se pudo leer una salida", ex); } // una rota no tira la lista
                finally { if (device is not null) device->Release(); }
            }
        }
        finally { if (devices is not null) devices->Release(); }
        return AudioOutputList.Sort(outputs);
    }

    /// <summary>
    /// Cambia la salida predeterminada a <paramref name="id"/> (en los tres roles) con <see cref="PolicyConfig"/>. Si falla (la interfaz no
    /// está documentada y puede cambiar), lo registra, abre Configuración de sonido como plan B y devuelve false; el que llama no necesita
    /// hacer más que, por ejemplo, cerrar su panel. El nuevo predeterminado llega por <see cref="OutputsChanged"/> y <c>Changed</c>.
    /// </summary>
    public bool SetDefaultOutput(string id)
    {
        try
        {
            PolicyConfig.SetDefaultEndpoint(id);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"volumen: no se pudo cambiar la salida predeterminada a '{id}'; se abre Configuración de sonido", ex);
            ShellLauncher.OpenUri(ShellLauncher.SoundSettingsUri);
            return false;
        }
    }

    // ---- Vigilancia ----

    protected override void OnStart()
    {
        MMDeviceEnumerator.CreateInstance(out IMMDeviceEnumerator* enumerator).ThrowOnFailure();
        _enumerator = enumerator;
        _notifyClient = ManagedComObject.Create(NotifyVtbl, IMMNotificationClient.IID_Guid, this);
        _enumerator->RegisterEndpointNotificationCallback((IMMNotificationClient*)_notifyClient);
        Reconcile();
    }

    protected override void OnStop()
    {
        if (_enumerator is not null && _notifyClient is not null)
        {
            try { _enumerator->UnregisterEndpointNotificationCallback((IMMNotificationClient*)_notifyClient); }
            catch (COMException ex) { Log.Warn("volumen: falló la baja del aviso de dispositivos", ex); }
        }
        if (_notifyClient is not null) ManagedComObject.ReleaseOwnerReference(_notifyClient);
        _notifyClient = null;
        _endpoint?.Dispose();
        _endpoint = null;
        if (_enumerator is not null) _enumerator->Release();
        _enumerator = null;
    }

    protected override VolumeSnapshot Read()
    {
        if (_enumerator is null) return ReadOnce();
        if (Interlocked.Exchange(ref _reconcile, 0) == 1) Reconcile();
        return _endpoint?.Read() ?? VolumeSnapshot.NoDevice;
    }

    /// <summary>Lectura sin vigilancia: enumerador y dispositivo propios que se sueltan al terminar.</summary>
    private static VolumeSnapshot ReadOnce()
    {
        MMDeviceEnumerator.CreateInstance(out IMMDeviceEnumerator* enumerator).ThrowOnFailure();
        try
        {
            using Endpoint? endpoint = Endpoint.Open(enumerator, notify: null);
            return endpoint?.Read() ?? VolumeSnapshot.NoDevice;
        }
        finally { enumerator->Release(); }
    }

    /// <summary>Se queda con el dispositivo predeterminado de ahora: si es otro que el enlazado, se pasa a él (o a "ninguno").</summary>
    private void Reconcile()
    {
        if (_enumerator is null) return;
        string? id = Endpoint.DefaultId(_enumerator);
        if (_endpoint is not null && _endpoint.Id == id) return;
        _endpoint?.Dispose();
        _endpoint = null;
        if (id is null) return;
        try { _endpoint = Endpoint.Open(_enumerator, RequestRefresh); }
        catch (Exception ex) { Log.Warn("volumen: no se pudo abrir el dispositivo predeterminado", ex); }
    }

    private void OnDevicesChanged()
    {
        Volatile.Write(ref _reconcile, 1);
        RequestRefresh();
        if (Interlocked.Exchange(ref _outputsPending, 1) == 1) return;
        _ui(() =>
        {
            Volatile.Write(ref _outputsPending, 0);
            if (_enumerator is not null) OutputsChanged?.Invoke(); // ya detenido: nadie lo espera
        });
    }

    // ---- El dispositivo enlazado ----

    private sealed class Endpoint : IDisposable
    {
        private IMMDevice* _device;
        private IAudioEndpointVolume* _volume;
        private IAudioMeterInformation* _meter; // se activa en la primera lectura del pico (solo lo pide el visualizer)
        private bool _meterFailed;
        private void* _callback;
        private readonly Action? _notify;

        private Endpoint(Action? notify) => _notify = notify;

        public string Id { get; private set; } = "";

        public string? Name { get; private set; }

        /// <summary>Id del dispositivo de salida predeterminado, o null si no hay ninguno.</summary>
        public static string? DefaultId(IMMDeviceEnumerator* enumerator)
        {
            IMMDevice* device = null;
            try
            {
                enumerator->GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, &device);
                return device is null ? null : IdOf(device);
            }
            catch (COMException) { return null; } // E_NOTFOUND: no hay dispositivo de salida
            finally { if (device is not null) device->Release(); }
        }

        /// <summary>Abre el dispositivo predeterminado y, si <paramref name="notify"/> no es null, se registra para sus cambios de volumen. null si no hay.</summary>
        public static Endpoint? Open(IMMDeviceEnumerator* enumerator, Action? notify)
        {
            var endpoint = new Endpoint(notify);
            try
            {
                IMMDevice* device = null;
                try { enumerator->GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, &device); }
                catch (COMException) { return endpoint.Fail(); }
                if (device is null) return endpoint.Fail();
                endpoint._device = device;

                Guid iid = IAudioEndpointVolume.IID_Guid;
                void* volume = null;
                device->Activate(&iid, CLSCTX.CLSCTX_ALL, null, &volume);
                endpoint._volume = (IAudioEndpointVolume*)volume;
                endpoint.Id = IdOf(device);
                endpoint.Name = FriendlyName(device);

                if (notify is not null)
                {
                    endpoint._callback = ManagedComObject.Create(VolumeVtbl, IAudioEndpointVolumeCallback.IID_Guid, endpoint);
                    endpoint._volume->RegisterControlChangeNotify((IAudioEndpointVolumeCallback*)endpoint._callback);
                }
                return endpoint;
            }
            catch
            {
                endpoint.Dispose();
                throw;
            }
        }

        private Endpoint? Fail()
        {
            Dispose();
            return null;
        }

        public VolumeSnapshot Read()
        {
            float scalar;
            BOOL muted;
            _volume->GetMasterVolumeLevelScalar(&scalar);
            _volume->GetMute(&muted);
            return new VolumeSnapshot(true, VolumeSnapshot.LevelFromScalar(scalar), muted, Name);
        }

        public void SetLevel(int level)
        {
            Guid context = OwnContext;
            _volume->SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 100) / 100f, &context);
        }

        public void SetMute(bool muted)
        {
            Guid context = OwnContext;
            _volume->SetMute(muted, &context);
        }

        /// <summary>Pico 0-1 del dispositivo (activa el medidor la primera vez; si no se puede, 0 y no lo vuelve a intentar).</summary>
        public float ReadPeak()
        {
            if (_device is null) return 0f;
            if (_meter is null)
            {
                if (_meterFailed) return 0f;
                try
                {
                    Guid iid = IAudioMeterInformation.IID_Guid;
                    void* meter = null;
                    _device->Activate(&iid, CLSCTX.CLSCTX_ALL, null, &meter);
                    _meter = (IAudioMeterInformation*)meter;
                }
                catch (COMException ex)
                {
                    _meterFailed = true;
                    Log.Warn("volumen: no se pudo activar el medidor de audio", ex);
                    return 0f;
                }
                if (_meter is null)
                {
                    _meterFailed = true;
                    return 0f;
                }
            }
            try
            {
                float peak = 0f;
                _meter->GetPeakValue(&peak);
                return float.IsNaN(peak) ? 0f : Math.Clamp(peak, 0f, 1f);
            }
            catch (COMException) { return 0f; }
        }

        public void Notify() => _notify?.Invoke();

        public void Dispose()
        {
            if (_meter is not null) _meter->Release();
            _meter = null;
            if (_callback is not null)
            {
                try { _volume->UnregisterControlChangeNotify((IAudioEndpointVolumeCallback*)_callback); }
                catch (COMException ex) { Log.Warn("volumen: falló la baja del aviso de volumen", ex); }
                ManagedComObject.ReleaseOwnerReference(_callback);
                _callback = null;
            }
            if (_volume is not null) _volume->Release();
            _volume = null;
            if (_device is not null) _device->Release();
            _device = null;
        }

        internal static string IdOf(IMMDevice* device)
        {
            PWSTR id = default;
            device->GetId(&id);
            try { return id.ToString() ?? ""; }
            finally { PInvoke.CoTaskMemFree(id.Value); }
        }

        /// <summary>"Altavoces (Realtek(R) Audio)"; null si no se pudo leer (el nombre es opcional).</summary>
        internal static string? FriendlyName(IMMDevice* device)
        {
            IPropertyStore* store = null;
            PROPVARIANT value = default;
            try
            {
                device->OpenPropertyStore(STGM.STGM_READ, &store);
                PROPERTYKEY key = PInvoke.PKEY_Device_FriendlyName;
                store->GetValue(&key, &value);
                return value.vt == VARENUM.VT_LPWSTR ? value.pwszVal.ToString() : null;
            }
            catch (COMException) { return null; }
            finally
            {
                PInvoke.PropVariantClear(&value);
                if (store is not null) store->Release();
            }
        }
    }

    // ---- Callbacks de COM (hilos del sistema: solo encolan) ----

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnVolumeNotify(void* self, AUDIO_VOLUME_NOTIFICATION_DATA* data)
    {
        try { ManagedComObject.Owner<Endpoint>(self)?.Notify(); }
        catch { /* un callback no puede lanzar */ }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDeviceStateChanged(void* self, char* id, uint state) => DevicesChanged(self);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDeviceAdded(void* self, char* id) => DevicesChanged(self);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDeviceRemoved(void* self, char* id) => DevicesChanged(self);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDefaultDeviceChanged(void* self, int flow, int role, char* id)
        => flow == (int)EDataFlow.eRender ? DevicesChanged(self) : 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnPropertyValueChanged(void* self, char* id, PROPERTYKEY key) => 0;

    private static int DevicesChanged(void* self)
    {
        try { ManagedComObject.Owner<AudioEndpointWatcher>(self)?.OnDevicesChanged(); }
        catch { /* un callback no puede lanzar */ }
        return 0;
    }
}
