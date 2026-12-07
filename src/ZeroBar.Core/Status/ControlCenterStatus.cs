using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// Estado de un mosaico del Centro de control (T17c): <paramref name="On"/> = relleno de acento, <paramref name="State"/> = la línea de
/// estado de abajo y <paramref name="Enabled"/> false = el mosaico se ve atenuado y no responde al clic (sin adaptador o sin dispositivo).
/// </summary>
public sealed record ControlTileState(bool On, string State, bool Enabled = true);

/// <summary>
/// Glifos y textos del widget Centro de control (puros; el idioma se pasa explícito para poder probarlos). Cada función de mosaico
/// recibe las mismas instantáneas que usan los widgets sueltos (Wi-Fi, Bluetooth, No molestar, Micrófono): el panel no interpreta nada
/// por su cuenta.
/// </summary>
public static class ControlCenterText
{
    /// <summary>Segoe Fluent Icons: E9E9 (ajustes rápidos), el glifo de la celda y del catálogo.</summary>
    public const string CatalogGlyph = "";

    /// <summary>Segoe Fluent Icons: E76C chevron a la derecha (filas que abren algo) y E76B a la izquierda (volver).</summary>
    public const string ChevronRight = "", ChevronLeft = "";

    /// <summary>Segoe Fluent Icons de la fila de multimedia: sin portada, anterior, reproducir, pausa y siguiente (los mismos del panel de multimedia).</summary>
    public const string NoteGlyph = "", PreviousGlyph = "", PlayGlyph = "", PauseGlyph = "", NextGlyph = "";

    /// <summary>Segoe Fluent Icons: E701 Wi-Fi (el del widget de red cuando no se conocen las barras).</summary>
    public const string WifiGlyph = "";

    /// <summary>Configuración (el pie del panel). El mismo ms-settings: que abren los demás pies, sin página.</summary>
    public const string SettingsUri = "ms-settings:";

    public static string Title(Lang lang) => Pick(lang, "Centro de control", "Control center");

    public static string Tooltip(Lang lang) => Title(lang);

    public static string SettingsLabel(Lang lang) => Pick(lang, "Configuración", "Settings");

    // ---- Nombres de los mosaicos ----

    public const string WifiName = "Wi-Fi", BluetoothName = "Bluetooth";

    public static string DoNotDisturbName(Lang lang) => Pick(lang, "No molestar", "Do not disturb");

    public static string MicName(Lang lang) => Pick(lang, "Micrófono", "Microphone");

    // ---- Estados de los mosaicos ----

    /// <summary>
    /// Wi-Fi. Sin adaptador: "Sin Wi-Fi" y mosaico inerte. Radio apagado: "Apagado". Conectado por Wi-Fi: el SSID (encendido). Radio encendido
    /// sin conexión: "Desconectado" (encendido). Si el radio no se conoce todavía (antes de <c>InitAsync</c> o sin permiso de ubicación) manda
    /// la red: conectada por Wi-Fi = encendido con su SSID, si no, apagado y "Desconectado".
    /// </summary>
    public static ControlTileState Wifi(WifiAccess access, bool? radioOn, NetworkSnapshot network, Lang lang)
    {
        if (access == WifiAccess.NoAdapter) return new(false, Pick(lang, "Sin Wi-Fi", "No Wi-Fi"), false);
        if (radioOn == false) return new(false, Pick(lang, "Apagado", "Off"));
        if (network.Kind == NetworkKind.WiFi)
            return new(true, string.IsNullOrWhiteSpace(network.Name) ? Pick(lang, "Conectado", "Connected") : network.Name.Trim());
        return new(radioOn == true, Pick(lang, "Desconectado", "Disconnected"));
    }

    /// <summary>Bluetooth: "N conectados" / "Encendido" / "Apagado"; sin adaptador "Sin Bluetooth" (inerte); sin respuesta todavía "Buscando…".</summary>
    public static ControlTileState Bluetooth(BluetoothSnapshot snapshot, Lang lang)
    {
        switch (snapshot.Radio)
        {
            case BluetoothRadio.NoAdapter: return new(false, Pick(lang, "Sin Bluetooth", "No Bluetooth"), false);
            case BluetoothRadio.Unknown: return new(false, Pick(lang, "Buscando…", "Searching…"));
            case BluetoothRadio.Off: return new(false, Pick(lang, "Apagado", "Off"));
        }
        int connected = snapshot.ConnectedDevices.Count();
        return new(true, connected == 0 ? Pick(lang, "Encendido", "On") : ConnectedCount(connected, lang));
    }

    /// <summary>"1 conectado", "3 conectados" / "3 connected".</summary>
    public static string ConnectedCount(int count, Lang lang) =>
        lang == Lang.En ? $"{count} connected" : count == 1 ? "1 conectado" : $"{count} conectados";

    /// <summary>No molestar: "Activado" / "Desactivado" ("No disponible" si Windows no dejó leer el modo; el clic abre Configuración).</summary>
    public static ControlTileState DoNotDisturb(DoNotDisturbState state, Lang lang)
    {
        if (!state.Available) return new(false, Pick(lang, "No disponible", "Unavailable"));
        return new(state.IsOn, state.IsOn ? Pick(lang, "Activado", "On") : Pick(lang, "Desactivado", "Off"));
    }

    /// <summary>Micrófono: encendido = activo (no silenciado): "Activo" / "Silenciado"; sin dispositivo "Sin micrófono" (inerte).</summary>
    public static ControlTileState Mic(VolumeSnapshot snapshot, Lang lang)
    {
        if (!snapshot.HasDevice) return new(false, Pick(lang, "Sin micrófono", "No microphone"), false);
        return snapshot.Muted ? new(false, Pick(lang, "Silenciado", "Muted")) : new(true, Pick(lang, "Activo", "On"));
    }

    // ---- Encabezado, multimedia y plan ----

    /// <summary>Texto gris del encabezado: "78 %".</summary>
    public static string BatteryText(PowerSnapshot snapshot) => $"{Math.Clamp(snapshot.Percent, 0, 100)} %";

    /// <summary>Línea gris bajo el título de la fila de multimedia: "Artista · App", omitiendo lo que falte.</summary>
    public static string MediaSubtitle(MediaSnapshot snapshot)
    {
        bool artist = !string.IsNullOrWhiteSpace(snapshot.Artist), app = !string.IsNullOrWhiteSpace(snapshot.AppName);
        if (artist && app) return snapshot.Artist.Trim() + " · " + snapshot.AppName.Trim();
        return artist ? snapshot.Artist.Trim() : app ? snapshot.AppName.Trim() : "";
    }

    /// <summary>Fila del plan de energía: "Plan: Equilibrado" (sin nombre conocido, solo "Plan de energía").</summary>
    public static string PlanRow(PowerPlanSnapshot snapshot, Lang lang) =>
        string.IsNullOrWhiteSpace(snapshot.Name) ? Pick(lang, "Plan de energía", "Power plan") : $"Plan: {snapshot.Name.Trim()}";

    private static string Pick(Lang lang, string es, string en) => lang == Lang.En ? en : es;
}
