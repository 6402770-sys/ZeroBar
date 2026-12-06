using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

public enum NetworkKind { Disconnected, Wired, WiFi, Cellular }

/// <summary>
/// Conexión a Internet actual. <paramref name="Name"/> es el SSID (Wi-Fi) o el nombre del perfil (datos móviles); <paramref name="SignalBars"/>
/// va de 0 a 5 (null si no se sabe); <paramref name="Internet"/> es false si hay red pero sin salida a Internet.
/// </summary>
public sealed record NetworkSnapshot(NetworkKind Kind, string? Name, int? SignalBars, bool Internet)
{
    public static readonly NetworkSnapshot Disconnected = new(NetworkKind.Disconnected, null, null, false);
}

/// <summary>Glifo y tooltip del widget de red.</summary>
public static class NetworkText
{
    /// <summary>
    /// Segoe Fluent Icons: E839 cableado, E872/E873/E874/E701 Wi-Fi por barras (0-1, 2, 3, 4-5 o desconocido), F384 sin red.
    /// Datos móviles usa las barras del Wi-Fi si se conocen y si no, el cableado.
    /// </summary>
    public static string Glyph(NetworkSnapshot snapshot) => snapshot.Kind switch
    {
        NetworkKind.Disconnected => "",
        NetworkKind.Wired => "",
        NetworkKind.Cellular when snapshot.SignalBars is null => "",
        _ => snapshot.SignalBars switch
        {
            null => "",
            <= 1 => "",
            2 => "",
            3 => "",
            _ => "",
        },
    };

    public static string Tooltip(NetworkSnapshot snapshot, Lang lang)
    {
        if (snapshot.Kind == NetworkKind.Disconnected) return Pick(lang, "Sin conexión", "Not connected");
        string first = snapshot.Kind switch
        {
            NetworkKind.WiFi => string.IsNullOrWhiteSpace(snapshot.Name) ? "Wi-Fi" : $"Wi-Fi: {snapshot.Name}",
            NetworkKind.Cellular => string.IsNullOrWhiteSpace(snapshot.Name)
                ? Pick(lang, "Datos móviles", "Mobile data")
                : $"{Pick(lang, "Datos móviles", "Mobile data")}: {snapshot.Name}",
            _ => "Ethernet",
        };
        string second = snapshot.Internet ? Pick(lang, "Acceso a Internet", "Internet access") : Pick(lang, "Sin acceso a Internet", "No Internet access");
        return first + "\n" + second;
    }

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
