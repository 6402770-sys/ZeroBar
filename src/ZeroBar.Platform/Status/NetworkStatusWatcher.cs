using Windows.Networking.Connectivity;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Estado de la red por WinRT (<see cref="NetworkInformation.NetworkStatusChanged"/>, que llega en un hilo del sistema). Las barras de
/// señal del Wi-Fi no generan evento: quien muestra el widget llama <see cref="StatusWatcher{T}.Refresh"/> al pasar el mouse.
/// </summary>
public sealed class NetworkStatusWatcher : StatusWatcher<NetworkSnapshot>
{
    private NetworkStatusChangedEventHandler? _handler;

    public NetworkStatusWatcher(Action<Action> post) : base(post) { }

    protected override NetworkSnapshot Fallback => NetworkSnapshot.Disconnected;

    protected override void OnStart()
    {
        _handler = _ => RequestRefresh();
        NetworkInformation.NetworkStatusChanged += _handler;
    }

    protected override void OnStop()
    {
        if (_handler is null) return;
        NetworkInformation.NetworkStatusChanged -= _handler;
        _handler = null;
    }

    protected override NetworkSnapshot Read()
    {
        ConnectionProfile? profile = NetworkInformation.GetInternetConnectionProfile();
        bool internet = profile is not null;
        // Red conectada pero sin salida a Internet: GetInternetConnectionProfile devuelve null; se busca el mejor perfil conectado.
        profile ??= BestLocalProfile();
        if (profile is null) return NetworkSnapshot.Disconnected;

        if (internet) internet = profile.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
        int? bars = profile.GetSignalBars() is { } b ? b : null;

        if (profile.IsWlanConnectionProfile)
        {
            string? ssid = null;
            try { ssid = profile.WlanConnectionProfileDetails?.GetConnectedSsid(); }
            catch (Exception ex) { Log.Warn("red: no se pudo leer el SSID", ex); }
            if (string.IsNullOrWhiteSpace(ssid)) ssid = profile.ProfileName;
            return new NetworkSnapshot(NetworkKind.WiFi, ssid, bars, internet);
        }
        if (profile.IsWwanConnectionProfile) return new NetworkSnapshot(NetworkKind.Cellular, profile.ProfileName, bars, internet);
        return new NetworkSnapshot(NetworkKind.Wired, null, null, internet);
    }

    private static ConnectionProfile? BestLocalProfile()
    {
        ConnectionProfile? best = null;
        foreach (ConnectionProfile candidate in NetworkInformation.GetConnectionProfiles())
        {
            if (candidate.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.None) continue;
            if (candidate.IsWlanConnectionProfile) return candidate;
            best ??= candidate;
        }
        return best;
    }
}
