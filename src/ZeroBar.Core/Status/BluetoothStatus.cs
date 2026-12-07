using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Estado del radio Bluetooth: <see cref="Unknown"/> hasta que Windows contesta (arranque del vigilante), <see cref="NoAdapter"/> si no hay radio.</summary>
public enum BluetoothRadio
{
    Unknown,
    NoAdapter,
    Off,
    On,
}

/// <summary>Un dispositivo emparejado (clásico o LE). <paramref name="Id"/> es el de Windows; <paramref name="Connected"/> viene de <c>System.Devices.Aep.IsConnected</c>.</summary>
public sealed record PairedDevice(string Id, string Name, bool Connected);

/// <summary>
/// Lo que muestran la celda y el panel de Bluetooth. La lista va ya ordenada y sin repetidos (<see cref="BluetoothText.Arrange"/>); la igualdad
/// compara el contenido de la lista, así el vigilante solo avisa si algo cambió de verdad.
/// </summary>
public sealed record BluetoothSnapshot(BluetoothRadio Radio, IReadOnlyList<PairedDevice> Devices)
{
    public static BluetoothSnapshot Unknown { get; } = new(BluetoothRadio.Unknown, []);

    public static BluetoothSnapshot NoAdapter { get; } = new(BluetoothRadio.NoAdapter, []);

    public IEnumerable<PairedDevice> ConnectedDevices => Devices.Where(d => d.Connected);

    public bool Equals(BluetoothSnapshot? other) => other is not null && Radio == other.Radio && Devices.SequenceEqual(other.Devices);

    public override int GetHashCode() => HashCode.Combine(Radio, Devices.Count);
}

/// <summary>Glifo, textos y orden del widget de Bluetooth (puros; el idioma se pasa explícito para poder probarlos).</summary>
public static class BluetoothText
{
    /// <summary>Segoe Fluent Icons: E702 Bluetooth.</summary>
    public const string Glyph = "";

    /// <summary>Radio apagado, sin adaptador o todavía sin respuesta: el glifo va atenuado.</summary>
    public static bool IsDimmed(BluetoothSnapshot snapshot) => snapshot.Radio != BluetoothRadio.On;

    public static string Tooltip(BluetoothSnapshot snapshot, Lang lang)
    {
        switch (snapshot.Radio)
        {
            case BluetoothRadio.NoAdapter: return Pick(lang, "Sin Bluetooth", "No Bluetooth");
            case BluetoothRadio.Off: return Pick(lang, "Bluetooth desactivado", "Bluetooth off");
            case BluetoothRadio.Unknown: return "Bluetooth";
        }
        string head = Pick(lang, "Bluetooth activado", "Bluetooth on");
        string[] names = snapshot.ConnectedDevices.Select(d => d.Name).ToArray();
        return names.Length == 0
            ? $"{head} · {Pick(lang, "Ningún dispositivo conectado", "No devices connected")}"
            : $"{head} · {Pick(lang, "Conectados", "Connected")}: {string.Join(", ", names)}";
    }

    /// <summary>Subtítulo gris de una fila conectada del panel.</summary>
    public static string ConnectedLabel(Lang lang) => Pick(lang, "Conectado", "Connected");

    /// <summary>
    /// Lista final: un dispositivo físico suele aparecer dos veces (clásico y LE) con el mismo nombre, así que se junta por nombre
    /// (conectado si alguno lo está); sin nombre se descarta. Primero los conectados y después por nombre, sin distinguir mayúsculas.
    /// </summary>
    public static IReadOnlyList<PairedDevice> Arrange(IEnumerable<PairedDevice> devices) =>
        devices
            .Where(d => !string.IsNullOrWhiteSpace(d.Name))
            .GroupBy(d => d.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new PairedDevice(g.OrderBy(d => d.Id, StringComparer.Ordinal).First().Id, g.First().Name.Trim(), g.Any(d => d.Connected)))
            .OrderBy(d => d.Connected ? 0 : 1)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(d => d.Id, StringComparer.Ordinal)
            .ToList();

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
