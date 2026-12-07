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

/// <summary>Qué dispositivos de audio vigila un <see cref="AudioEndpointWatcher"/>.</summary>
public enum AudioFlow { Render, Capture }

/// <summary>
/// Volumen del dispositivo predeterminado de un flujo (salida: eRender/eMultimedia; entrada, el micrófono: eCapture/eConsole) por Core Audio: <c>IAudioEndpointVolume</c> con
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
    private bool _metering;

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
    private readonly EDataFlow _flow;
    private readonly string _tag;
    private int _outputsPending;

    /// <param name="post">Ejecuta una acción en el hilo de UI.</param>
    /// <param name="flow">Qué dispositivos vigila: salidas (default, el volumen de siempre) o entradas (micrófono).</param>
    public AudioEndpointWatcher(Action<Action> post, AudioFlow flow = AudioFlow.Render) : base(post)
    {
        _ui = post;
        _flow = flow == AudioFlow.Capture ? EDataFlow.eCapture : EDataFlow.eRender;
        _tag = flow == AudioFlow.Capture ? "micrófono" : "volumen";
    }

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
            Log.Warn($"{_tag}: no se pudo cambiar el volumen", ex);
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
            Log.Warn($"{_tag}: no se pudo fijar el volumen", ex);
        }
        Refresh();
    }

    /// <summary>Silencia o quita el silencio del dispositivo actual, sin tocar el nivel. Sin dispositivo no hace nada.</summary>
    public void SetMuted(bool muted)
    {
        if (_endpoint is not { } endpoint) return;
        try { endpoint.SetMute(muted); }
        catch (Exception ex) { Log.Warn($"{_tag}: no se pudo cambiar el silencio", ex); }
        Refresh();
    }

    /// <summary>
    /// Pico de audio (0-1) que suena ahora por el dispositivo de salida predeterminado (<c>IAudioMeterInformation</c>, el mismo medidor que
    /// usa el mezclador de Windows): para el visualizer del widget de multimedia. 0 sin dispositivo, sin vigilancia en marcha (hay que
    /// tener algún oyente de <c>Changed</c>) o si falla. Hilo de UI; no suscribe nada, es una lectura puntual.
    /// </summary>
    public float ReadPeak() => _endpoint?.ReadPeak() ?? 0f;

    /// <summary>
    /// Abre un flujo de captura en el dispositivo (modo compartido, sin leer datos) para que Windows actualice su medidor: un micrófono sin
    /// ningún flujo abierto da siempre pico 0 (lo mismo hace Configuración de sonido al probar el micrófono). Mientras dura, Windows muestra
    /// "micrófono en uso". Para el panel del micrófono: <see cref="StopMetering"/> al cerrarlo. Sigue al dispositivo si cambia el predeterminado.
    /// Solo vale con la vigilancia en marcha; sin ella no hace nada. Hilo de UI.
    /// </summary>
    public void StartMetering()
    {
        _metering = true;
        _endpoint?.StartStream();
    }

    /// <summary>Cierra el flujo de <see cref="StartMetering"/>. Seguro de llamar sin haberlo abierto.</summary>
    public void StopMetering()
    {
        _metering = false;
        _endpoint?.StopStream();
    }

    // ---- Salidas de audio (hilo de UI) ----

    /// <summary>
    /// Los dispositivos activos del flujo del vigilante (<c>DEVICE_STATE_ACTIVE</c>; salidas o entradas, aunque el nombre sea de las salidas) ordenados por nombre, con la predeterminada marcada. Vacía si no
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
            return EnumerateOutputs(enumerator, _flow, _tag);
        }
        catch (Exception ex)
        {
            Log.Warn($"{_tag}: no se pudieron listar los dispositivos", ex);
            return [];
        }
        finally
        {
            if (own && enumerator is not null) enumerator->Release();
        }
    }

    private static IReadOnlyList<AudioOutput> EnumerateOutputs(IMMDeviceEnumerator* enumerator, EDataFlow flow, string tag)
    {
        string? defaultId = Endpoint.DefaultId(enumerator, flow);
        IMMDeviceCollection* devices = null;
        var outputs = new List<AudioOutput>();
        try
        {
            enumerator->EnumAudioEndpoints(flow, DEVICE_STATE.DEVICE_STATE_ACTIVE, &devices);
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
                catch (COMException ex) { Log.Warn($"{tag}: no se pudo leer un dispositivo", ex); } // una rota no tira la lista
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
            Log.Warn($"{_tag}: no se pudo cambiar el dispositivo predeterminado a '{id}'; se abre Configuración de sonido", ex);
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
            catch (COMException ex) { Log.Warn($"{_tag}: falló la baja del aviso de dispositivos", ex); }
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
        if (_enumerator is null) return ReadOnce(_flow, _tag);
        if (Interlocked.Exchange(ref _reconcile, 0) == 1) Reconcile();
        return _endpoint?.Read() ?? VolumeSnapshot.NoDevice;
    }

    /// <summary>Lectura sin vigilancia: enumerador y dispositivo propios que se sueltan al terminar.</summary>
    private static VolumeSnapshot ReadOnce(EDataFlow flow, string tag)
    {
        MMDeviceEnumerator.CreateInstance(out IMMDeviceEnumerator* enumerator).ThrowOnFailure();
        try
        {
            using Endpoint? endpoint = Endpoint.Open(enumerator, flow, tag, notify: null);
            return endpoint?.Read() ?? VolumeSnapshot.NoDevice;
        }
        finally { enumerator->Release(); }
    }

    /// <summary>Se queda con el dispositivo predeterminado de ahora: si es otro que el enlazado, se pasa a él (o a "ninguno").</summary>
    private void Reconcile()
    {
        if (_enumerator is null) return;
        string? id = Endpoint.DefaultId(_enumerator, _flow);
        if (_endpoint is not null && _endpoint.Id == id) return;
        _endpoint?.Dispose();
        _endpoint = null;
        if (id is null) return;
        try { _endpoint = Endpoint.Open(_enumerator, _flow, _tag, RequestRefresh); }
        catch (Exception ex) { Log.Warn($"{_tag}: no se pudo abrir el dispositivo predeterminado", ex); }
        if (_metering) _endpoint?.StartStream();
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
        private IAudioClient* _client; // flujo de captura que mantiene vivo el medidor (StartStream)
        private void* _callback;
        private readonly Action? _notify;
        private readonly string _tag;

        private Endpoint(Action? notify, string tag) => (_notify, _tag) = (notify, tag);

        public string Id { get; private set; } = "";

        public string? Name { get; private set; }

        /// <summary>Id del dispositivo de salida predeterminado, o null si no hay ninguno.</summary>
        public static string? DefaultId(IMMDeviceEnumerator* enumerator, EDataFlow flow)
        {
            IMMDevice* device = null;
            try
            {
                enumerator->GetDefaultAudioEndpoint(flow, RoleOf(flow), &device);
                return device is null ? null : IdOf(device);
            }
            catch (COMException) { return null; } // E_NOTFOUND: no hay dispositivo de salida
            finally { if (device is not null) device->Release(); }
        }

        /// <summary>Abre el dispositivo predeterminado y, si <paramref name="notify"/> no es null, se registra para sus cambios de volumen. null si no hay.</summary>
        public static Endpoint? Open(IMMDeviceEnumerator* enumerator, EDataFlow flow, string tag, Action? notify)
        {
            var endpoint = new Endpoint(notify, tag);
            try
            {
                IMMDevice* device = null;
                try { enumerator->GetDefaultAudioEndpoint(flow, RoleOf(flow), &device); }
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
                    Log.Warn($"{_tag}: no se pudo activar el medidor de audio", ex);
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

        /// <summary>Abre y arranca un flujo de captura compartido (no se leen los datos). Si falla se registra y el medidor queda en 0.</summary>
        public void StartStream()
        {
            if (_client is not null || _device is null) return;
            IAudioClient* client = null;
            WAVEFORMATEX* format = null;
            try
            {
                Guid iid = IAudioClient.IID_Guid;
                void* raw = null;
                _device->Activate(&iid, CLSCTX.CLSCTX_ALL, null, &raw);
                client = (IAudioClient*)raw;
                client->GetMixFormat(&format);
                client->Initialize(AUDCLNT_SHAREMODE.AUDCLNT_SHAREMODE_SHARED, 0, 1_000_000, 0, format, null); // búfer de 100 ms
                client->Start();
                _client = client;
                client = null;
            }
            catch (Exception ex)
            {
                Log.Warn($"{_tag}: no se pudo abrir el flujo del medidor", ex);
            }
            finally
            {
                if (format is not null) PInvoke.CoTaskMemFree(format);
                if (client is not null) client->Release();
            }
        }

        public void StopStream()
        {
            if (_client is null) return;
            try { _client->Stop(); }
            catch (COMException ex) { Log.Warn($"{_tag}: falló la detención del flujo del medidor", ex); }
            _client->Release();
            _client = null;
        }

        public void Notify() => _notify?.Invoke();

        public void Dispose()
        {
            StopStream();
            if (_meter is not null) _meter->Release();
            _meter = null;
            if (_callback is not null)
            {
                try { _volume->UnregisterControlChangeNotify((IAudioEndpointVolumeCallback*)_callback); }
                catch (COMException ex) { Log.Warn($"{_tag}: falló la baja del aviso de volumen", ex); }
                ManagedComObject.ReleaseOwnerReference(_callback);
                _callback = null;
            }
            if (_volume is not null) _volume->Release();
            _volume = null;
            if (_device is not null) _device->Release();
            _device = null;
        }

        /// <summary>Rol del predeterminado que muestra Windows: multimedia para salida (como siempre), consola para entrada (el "Entrada" de Configuración de sonido).</summary>
        internal static ERole RoleOf(EDataFlow flow) => flow == EDataFlow.eCapture ? ERole.eConsole : ERole.eMultimedia;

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
    private static int OnDeviceStateChanged(void* self, char* id, uint state) => DevicesChanged(self, -1);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDeviceAdded(void* self, char* id) => DevicesChanged(self, -1);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDeviceRemoved(void* self, char* id) => DevicesChanged(self, -1);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnDefaultDeviceChanged(void* self, int flow, int role, char* id)
        => DevicesChanged(self, flow);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnPropertyValueChanged(void* self, char* id, PROPERTYKEY key) => 0;

    /// <param name="flow">Flujo del aviso (<c>EDataFlow</c>) o -1 si el aviso no lo trae (estado, alta, baja): ahí siempre se relee. El cambio de predeterminado de otro flujo se ignora.</param>
    private static int DevicesChanged(void* self, int flow)
    {
        try
        {
            AudioEndpointWatcher? owner = ManagedComObject.Owner<AudioEndpointWatcher>(self);
            if (owner is not null && (flow < 0 || flow == (int)owner._flow)) owner.OnDevicesChanged();
        }
        catch { /* un callback no puede lanzar */ }
        return 0;
    }
}
