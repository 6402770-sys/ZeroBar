using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Una red Wi-Fi del último escaneo: SSID, barras (0-4), si pide contraseña y si es empresarial (802.1X: no se conecta desde el panel).</summary>
public sealed record WifiNetwork(string Ssid, int Bars, bool Secured, bool Enterprise);

/// <summary>Si la app puede escanear redes y si hay adaptador. <see cref="Unknown"/> hasta el primer <c>InitAsync</c>.</summary>
public enum WifiAccess { Unknown, Allowed, Denied, NoAdapter }

/// <summary>Resultado de pedir una conexión. <see cref="NeedsPassword"/>: la red guarda clave y no se pasó ninguna (o no hay perfil guardado).</summary>
public enum WifiConnectResult { Success, NeedsPassword, WrongPassword, Failed }

/// <summary>Orden y filtro de la lista de redes del panel de Wi-Fi (puro).</summary>
public static class WifiList
{
    /// <summary>
    /// Deja la lista que se muestra: sin SSID vacíos (redes ocultas), un solo ítem por SSID (el de más barras; a igualdad, el primero),
    /// sin la red conectada (<paramref name="connectedSsid"/>: va en la tarjeta de arriba), por barras de mayor a menor y luego por nombre.
    /// La comparación de SSID es ordinal (distingue mayúsculas, como el estándar); el orden por nombre no.
    /// </summary>
    public static IReadOnlyList<WifiNetwork> Arrange(IEnumerable<WifiNetwork> raw, string? connectedSsid)
    {
        var best = new Dictionary<string, WifiNetwork>(StringComparer.Ordinal);
        foreach (WifiNetwork network in raw)
        {
            if (string.IsNullOrWhiteSpace(network.Ssid)) continue;
            if (connectedSsid is not null && string.Equals(network.Ssid, connectedSsid, StringComparison.Ordinal)) continue;
            if (!best.TryGetValue(network.Ssid, out WifiNetwork? current) || network.Bars > current.Bars) best[network.Ssid] = network;
        }
        return best.Values
            .OrderByDescending(n => n.Bars)
            .ThenBy(n => n.Ssid, StringComparer.OrdinalIgnoreCase)
            .ThenBy(n => n.Ssid, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>Glifo y textos del panel de Wi-Fi (puros; el idioma se pasa explícito para poder probarlos).</summary>
public static class WifiText
{
    /// <summary>Candado de Segoe Fluent Icons para las redes con contraseña.</summary>
    public const string LockGlyph = "";

    /// <summary>Barras de señal (0-4): los mismos glifos que el widget de la barra (<see cref="NetworkText"/>).</summary>
    public static string Glyph(int bars) => NetworkText.Glyph(new NetworkSnapshot(NetworkKind.WiFi, null, Math.Clamp(bars, 0, 4), true));

    public static string Connected(bool internet, Lang lang) => internet
        ? Pick(lang, "Conectado, con Internet", "Connected, internet")
        : Pick(lang, "Conectado, sin Internet", "Connected, no internet");

    public static string Connect(Lang lang) => Pick(lang, "Conectar", "Connect");

    public static string ConnectAutomatically(Lang lang) => Pick(lang, "Conectar automáticamente", "Connect automatically");

    public static string Connecting(Lang lang) => Pick(lang, "Conectando…", "Connecting…");

    public static string Searching(Lang lang) => Pick(lang, "Buscando…", "Searching…");

    public static string WrongPassword(Lang lang) => Pick(lang, "Contraseña incorrecta", "Wrong password");

    public static string Failed(Lang lang) => Pick(lang, "No se pudo conectar", "Couldn't connect");

    public static string NeedsLocation(Lang lang) => Pick(lang,
        "Para ver las redes cercanas, permití el acceso a la ubicación para apps de escritorio.",
        "To see nearby networks, allow location access for desktop apps.");

    public static string NoAdapter(Lang lang) => Pick(lang, "No hay adaptador Wi-Fi", "No Wi-Fi adapter");

    public static string RadioOff(Lang lang) => Pick(lang, "Wi-Fi desactivado", "Wi-Fi is off");

    public static string NoNetworks(Lang lang) => Pick(lang, "No se encontraron redes", "No networks found");

    /// <summary>Texto de una fila según el resultado de un intento de conexión (null si no hay nada que decir: éxito o pedir contraseña).</summary>
    public static string? ResultMessage(WifiConnectResult result, Lang lang) => result switch
    {
        WifiConnectResult.WrongPassword => WrongPassword(lang),
        WifiConnectResult.Failed => Failed(lang),
        _ => null,
    };

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
