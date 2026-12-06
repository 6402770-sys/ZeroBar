using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Security.Credentials;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Wi-Fi por WinRT (<c>Windows.Devices.WiFi</c> y <c>Windows.Devices.Radios</c>) para el panel de la barra. Todo bajo demanda: el panel
/// llama <see cref="InitAsync"/> y <see cref="ScanAsync"/> al abrirse y nada queda vigilando. No toca la UI: los <c>await</c> vuelven en el
/// contexto del que llama (el hilo de UI de WPF) y las excepciones de WinRT (COM, permisos) se atrapan acá y se devuelven como estados.
/// En Windows 11 24H2 o posterior escanear desde una app de escritorio exige el permiso de ubicación (<see cref="WifiAccess.Denied"/>).
/// Nunca se registra ni se guarda una contraseña: el log lleva el SSID y el resultado.
/// </summary>
public sealed class WifiService : IDisposable
{
    private WiFiAdapter? _adapter;
    private Radio? _radio;
    private bool _radioAllowed, _disposed;

    /// <summary>Lo que dijo el último <see cref="InitAsync"/> (Unknown antes del primero).</summary>
    public WifiAccess Access { get; private set; } = WifiAccess.Unknown;

    /// <summary>true si el radio Wi-Fi está encendido, false si apagado, null si no se conoce o no hay radio.</summary>
    public bool? RadioOn
    {
        get
        {
            try { return _radio is null ? null : _radio.State == RadioState.On; }
            catch (Exception ex) { Log.Warn("wifi: no se pudo leer el estado del radio", ex); return null; }
        }
    }

    /// <summary>El radio existe y Windows dejó controlarlo (si no, el interruptor del panel queda deshabilitado).</summary>
    public bool CanControlRadio => _radio is not null && _radioAllowed;

    /// <summary>
    /// Pide acceso, busca el primer adaptador Wi-Fi y su radio. Se vuelve a correr en cada apertura del panel (el permiso de ubicación
    /// o el adaptador pueden haber cambiado). Nunca lanza.
    /// </summary>
    public async Task<WifiAccess> InitAsync()
    {
        if (_disposed) return WifiAccess.Unknown;
        try
        {
            WiFiAccessStatus status = await WiFiAdapter.RequestAccessAsync();
            if (status != WiFiAccessStatus.Allowed)
            {
                Log.Info($"wifi: sin acceso ({status})");
                _adapter = null;
                _radio = null;
                return Access = WifiAccess.Denied;
            }

            IReadOnlyList<WiFiAdapter> adapters = await WiFiAdapter.FindAllAdaptersAsync();
            _adapter = adapters.Count > 0 ? adapters[0] : null;
            await FindRadioAsync();
            if (_adapter is null)
            {
                Log.Info("wifi: no hay adaptador");
                return Access = WifiAccess.NoAdapter;
            }
            return Access = WifiAccess.Allowed;
        }
        catch (Exception ex)
        {
            Log.Warn("wifi: falló la inicialización", ex);
            _adapter = null;
            _radio = null;
            return Access = WifiAccess.NoAdapter;
        }
    }

    private async Task FindRadioAsync()
    {
        _radio = null;
        _radioAllowed = false;
        try
        {
            RadioAccessStatus access = await Radio.RequestAccessAsync();
            IReadOnlyList<Radio> radios = await Radio.GetRadiosAsync();
            _radio = radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
            _radioAllowed = access == RadioAccessStatus.Allowed;
            if (_radio is not null && !_radioAllowed) Log.Info($"wifi: no se puede controlar el radio ({access})");
        }
        catch (Exception ex)
        {
            Log.Warn("wifi: no se pudo leer el radio", ex);
        }
    }

    /// <summary>Enciende o apaga el radio. false si no se pudo (sin radio, acceso denegado o error); queda en el log.</summary>
    public async Task<bool> SetRadioAsync(bool on)
    {
        if (_disposed || _radio is null) return false;
        try
        {
            RadioAccessStatus access = await Radio.RequestAccessAsync();
            _radioAllowed = access == RadioAccessStatus.Allowed;
            if (!_radioAllowed)
            {
                Log.Warn($"wifi: acceso al radio denegado ({access})");
                return false;
            }
            RadioAccessStatus result = await _radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
            Log.Info($"wifi: radio {(on ? "encendido" : "apagado")}: {result}");
            return result == RadioAccessStatus.Allowed;
        }
        catch (Exception ex)
        {
            Log.Warn("wifi: no se pudo cambiar el radio", ex);
            return false;
        }
    }

    /// <summary>Las redes del último reporte del adaptador (instantáneo; sin escanear).</summary>
    public IReadOnlyList<WifiNetwork> Cached()
    {
        if (_adapter is null) return [];
        try { return Map(_adapter.NetworkReport?.AvailableNetworks); }
        catch (Exception ex)
        {
            Log.Warn("wifi: no se pudo leer el reporte", ex);
            return [];
        }
    }

    /// <summary>Pide un escaneo al adaptador y devuelve el reporte nuevo. Si falla devuelve el último reporte.</summary>
    public async Task<IReadOnlyList<WifiNetwork>> ScanAsync()
    {
        WiFiAdapter? adapter = _adapter;
        if (_disposed || adapter is null) return [];
        try { await adapter.ScanAsync(); }
        catch (Exception ex) { Log.Warn("wifi: falló el escaneo", ex); }
        return Cached();
    }

    /// <summary>
    /// Conecta a <paramref name="ssid"/> (la de mejor señal del último reporte). Sin contraseña sirve para redes abiertas y para
    /// perfiles ya guardados; con contraseña, para una red nueva. Nunca lanza.
    /// </summary>
    public async Task<WifiConnectResult> ConnectAsync(string ssid, string? password, bool automatic)
    {
        WiFiAdapter? adapter = _adapter;
        if (_disposed || adapter is null) return WifiConnectResult.Failed;
        try
        {
            WiFiAvailableNetwork? target = null;
            foreach (WiFiAvailableNetwork candidate in adapter.NetworkReport?.AvailableNetworks ?? [])
            {
                if (!string.Equals(candidate.Ssid, ssid, StringComparison.Ordinal)) continue;
                if (target is null || candidate.SignalBars > target.SignalBars) target = candidate;
            }
            if (target is null)
            {
                Log.Warn($"wifi: '{ssid}' ya no está en el reporte");
                return WifiConnectResult.Failed;
            }

            bool withPassword = !string.IsNullOrEmpty(password);
            WiFiReconnectionKind kind = automatic ? WiFiReconnectionKind.Automatic : WiFiReconnectionKind.Manual;
            WiFiConnectionResult result = withPassword
                ? await adapter.ConnectAsync(target, kind, new PasswordCredential { Password = password })
                : await adapter.ConnectAsync(target, kind);
            WifiConnectResult mapped = Map(result.ConnectionStatus, withPassword);
            Log.Info($"wifi: conectar a '{ssid}' (automático: {automatic}): {result.ConnectionStatus} ({mapped})");
            return mapped;
        }
        catch (Exception ex)
        {
            Log.Warn($"wifi: falló la conexión a '{ssid}'", ex);
            return WifiConnectResult.Failed;
        }
    }

    /// <summary>Corta la conexión Wi-Fi actual del adaptador.</summary>
    public void Disconnect()
    {
        if (_disposed || _adapter is null) return;
        try
        {
            _adapter.Disconnect();
            Log.Info("wifi: desconectado");
        }
        catch (Exception ex)
        {
            Log.Warn("wifi: no se pudo desconectar", ex);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _adapter = null;
        _radio = null;
    }

    // ---- Mapeos ----

    private static WifiConnectResult Map(WiFiConnectionStatus status, bool withPassword) => status switch
    {
        WiFiConnectionStatus.Success => WifiConnectResult.Success,
        WiFiConnectionStatus.InvalidCredential => withPassword ? WifiConnectResult.WrongPassword : WifiConnectResult.NeedsPassword,
        _ => WifiConnectResult.Failed,
    };

    private static List<WifiNetwork> Map(IEnumerable<WiFiAvailableNetwork>? networks)
    {
        var list = new List<WifiNetwork>();
        if (networks is null) return list;
        foreach (WiFiAvailableNetwork network in networks)
        {
            try
            {
                NetworkAuthenticationType auth = network.SecuritySettings.NetworkAuthenticationType;
                list.Add(new WifiNetwork(network.Ssid, Math.Clamp((int)network.SignalBars, 0, 4), IsSecured(auth), IsEnterprise(auth)));
            }
            catch (Exception ex)
            {
                Log.Warn("wifi: red ilegible en el reporte", ex);
            }
        }
        return list;
    }

    // Abierta (y OWE, cifrada sin clave) no piden contraseña; lo desconocido se trata como protegido (si hace falta clave, ConnectAsync lo dice).
    private static bool IsSecured(NetworkAuthenticationType auth) =>
        auth is not (NetworkAuthenticationType.None or NetworkAuthenticationType.Open80211 or NetworkAuthenticationType.Owe);

    // 802.1X: WPA/WPA2/WPA3 empresarial y los esquemas de proveedor (los "-PSK" y SAE son personales). Estas no se conectan desde el panel.
    private static bool IsEnterprise(NetworkAuthenticationType auth) =>
        auth is NetworkAuthenticationType.Wpa or NetworkAuthenticationType.Rsna or NetworkAuthenticationType.Wpa3Enterprise
            or NetworkAuthenticationType.Wpa3Enterprise192Bits or NetworkAuthenticationType.Ihv;
}
