using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class ControlCenterTests
{
    private static NetworkSnapshot WifiNet(string? name) => new(NetworkKind.WiFi, name, 3, true);

    private static BluetoothSnapshot Bt(BluetoothRadio radio, params bool[] connected) =>
        new(radio, connected.Select((c, i) => new PairedDevice("id" + i, "Dev" + i, c)).ToList());

    [Fact]
    public void Wifi_without_adapter_is_inert()
    {
        ControlTileState tile = ControlCenterText.Wifi(WifiAccess.NoAdapter, null, NetworkSnapshot.Disconnected, Lang.Es);
        tile.Should().Be(new ControlTileState(false, "Sin Wi-Fi", false));
        ControlCenterText.Wifi(WifiAccess.NoAdapter, null, NetworkSnapshot.Disconnected, Lang.En).State.Should().Be("No Wi-Fi");
    }

    [Fact]
    public void Wifi_radio_off_wins_over_a_stale_connection()
    {
        ControlTileState tile = ControlCenterText.Wifi(WifiAccess.Allowed, false, WifiNet("Casa"), Lang.Es);
        tile.Should().Be(new ControlTileState(false, "Apagado"));
        ControlCenterText.Wifi(WifiAccess.Allowed, false, WifiNet("Casa"), Lang.En).State.Should().Be("Off");
    }

    [Fact]
    public void Wifi_connected_shows_the_ssid_and_is_on()
    {
        ControlCenterText.Wifi(WifiAccess.Allowed, true, WifiNet(" Casa "), Lang.Es).Should().Be(new ControlTileState(true, "Casa"));
        ControlCenterText.Wifi(WifiAccess.Allowed, true, WifiNet(null), Lang.En).State.Should().Be("Connected");
    }

    [Fact]
    public void Wifi_radio_on_without_connection_is_on_and_disconnected()
    {
        ControlCenterText.Wifi(WifiAccess.Allowed, true, NetworkSnapshot.Disconnected, Lang.Es).Should().Be(new ControlTileState(true, "Desconectado"));
        // Conectado por cable con el radio encendido: el mosaico habla del Wi-Fi.
        ControlCenterText.Wifi(WifiAccess.Allowed, true, new NetworkSnapshot(NetworkKind.Wired, null, null, true), Lang.En)
            .Should().Be(new ControlTileState(true, "Disconnected"));
    }

    [Fact]
    public void Wifi_with_unknown_radio_follows_the_network()
    {
        ControlCenterText.Wifi(WifiAccess.Unknown, null, WifiNet("Casa"), Lang.Es).Should().Be(new ControlTileState(true, "Casa"));
        ControlCenterText.Wifi(WifiAccess.Denied, null, NetworkSnapshot.Disconnected, Lang.Es).Should().Be(new ControlTileState(false, "Desconectado"));
    }

    [Fact]
    public void Bluetooth_states()
    {
        ControlCenterText.Bluetooth(BluetoothSnapshot.NoAdapter, Lang.Es).Should().Be(new ControlTileState(false, "Sin Bluetooth", false));
        ControlCenterText.Bluetooth(BluetoothSnapshot.Unknown, Lang.En).State.Should().Be("Searching…");
        ControlCenterText.Bluetooth(Bt(BluetoothRadio.Off, true), Lang.Es).Should().Be(new ControlTileState(false, "Apagado"));
        ControlCenterText.Bluetooth(Bt(BluetoothRadio.On), Lang.Es).Should().Be(new ControlTileState(true, "Encendido"));
        ControlCenterText.Bluetooth(Bt(BluetoothRadio.On, false, false), Lang.En).State.Should().Be("On");
    }

    [Fact]
    public void Bluetooth_counts_only_connected_devices_with_plural()
    {
        ControlCenterText.Bluetooth(Bt(BluetoothRadio.On, true, false), Lang.Es).State.Should().Be("1 conectado");
        ControlCenterText.Bluetooth(Bt(BluetoothRadio.On, true, true, false), Lang.Es).State.Should().Be("2 conectados");
        ControlCenterText.Bluetooth(Bt(BluetoothRadio.On, true, true, true), Lang.En).State.Should().Be("3 connected");
        ControlCenterText.ConnectedCount(1, Lang.En).Should().Be("1 connected");
    }

    [Fact]
    public void DoNotDisturb_states()
    {
        ControlCenterText.DoNotDisturb(new DoNotDisturbState(true, true, false, true), Lang.Es).Should().Be(new ControlTileState(true, "Activado"));
        ControlCenterText.DoNotDisturb(new DoNotDisturbState(true, true, true, true), Lang.En).Should().Be(new ControlTileState(true, "On"));
        ControlCenterText.DoNotDisturb(new DoNotDisturbState(true, false, false, true), Lang.Es).Should().Be(new ControlTileState(false, "Desactivado"));
        ControlCenterText.DoNotDisturb(new DoNotDisturbState(true, false, false, true), Lang.En).State.Should().Be("Off");
        // Sin lectura: el clic abre Configuración, así que el mosaico sigue habilitado.
        ControlCenterText.DoNotDisturb(DoNotDisturbState.Unavailable, Lang.Es).Should().Be(new ControlTileState(false, "No disponible"));
    }

    [Fact]
    public void Mic_on_means_active_not_muted()
    {
        ControlCenterText.Mic(new VolumeSnapshot(true, 60, false, "Mic"), Lang.Es).Should().Be(new ControlTileState(true, "Activo"));
        ControlCenterText.Mic(new VolumeSnapshot(true, 60, false, "Mic"), Lang.En).State.Should().Be("On");
        ControlCenterText.Mic(new VolumeSnapshot(true, 60, true, "Mic"), Lang.Es).Should().Be(new ControlTileState(false, "Silenciado"));
        ControlCenterText.Mic(new VolumeSnapshot(true, 60, true, "Mic"), Lang.En).State.Should().Be("Muted");
    }

    [Fact]
    public void Mic_without_device_is_inert()
    {
        ControlCenterText.Mic(VolumeSnapshot.NoDevice, Lang.Es).Should().Be(new ControlTileState(false, "Sin micrófono", false));
        ControlCenterText.Mic(VolumeSnapshot.NoDevice, Lang.En).State.Should().Be("No microphone");
    }

    [Fact]
    public void Battery_text_is_percent_clamped()
    {
        ControlCenterText.BatteryText(new PowerSnapshot(true, 78, false, false, false, null)).Should().Be("78 %");
        ControlCenterText.BatteryText(new PowerSnapshot(true, 140, true, true, false, null)).Should().Be("100 %");
        ControlCenterText.BatteryText(new PowerSnapshot(true, -3, false, false, false, null)).Should().Be("0 %");
    }

    [Fact]
    public void Media_subtitle_is_artist_and_app_skipping_missing_parts()
    {
        MediaSnapshot Snap(string artist, string app) => MediaSnapshot.None with { HasSession = true, Artist = artist, AppName = app };
        ControlCenterText.MediaSubtitle(Snap(" Soda Stereo ", " Spotify ")).Should().Be("Soda Stereo · Spotify");
        ControlCenterText.MediaSubtitle(Snap("", "Spotify")).Should().Be("Spotify");
        ControlCenterText.MediaSubtitle(Snap("Soda Stereo", " ")).Should().Be("Soda Stereo");
        ControlCenterText.MediaSubtitle(Snap("", "")).Should().BeEmpty();
    }

    [Fact]
    public void Plan_row_shows_the_active_plan()
    {
        ControlCenterText.PlanRow(new PowerPlanSnapshot(Guid.NewGuid(), " Equilibrado "), Lang.Es).Should().Be("Plan: Equilibrado");
        ControlCenterText.PlanRow(PowerPlanSnapshot.None, Lang.Es).Should().Be("Plan de energía");
        ControlCenterText.PlanRow(PowerPlanSnapshot.None, Lang.En).Should().Be("Power plan");
    }

    [Fact]
    public void Titles_are_bilingual()
    {
        ControlCenterText.Title(Lang.Es).Should().Be("Centro de control");
        ControlCenterText.Title(Lang.En).Should().Be("Control center");
        ControlCenterText.SettingsLabel(Lang.Es).Should().Be("Configuración");
        ControlCenterText.SettingsLabel(Lang.En).Should().Be("Settings");
        ControlCenterText.DoNotDisturbName(Lang.En).Should().Be("Do not disturb");
        ControlCenterText.MicName(Lang.Es).Should().Be("Micrófono");
    }

    [Fact]
    public void Widget_is_registered_with_name_unique_glyph_and_preview_width()
    {
        WidgetTypes.IsKnown("control").Should().BeTrue();
        WidgetTypes.All.Should().Contain(WidgetTypes.Control);
        WidgetCatalog.Name(WidgetTypes.Control).Should().NotBe(WidgetTypes.Control);
        WidgetCatalog.Glyph(WidgetTypes.Control).Should().Be(ControlCenterText.CatalogGlyph).And.NotBeEmpty();
        // Su "X de Windows" (controlwin) lleva el mismo glifo a propósito.
        WidgetTypes.All.Where(t => WidgetCatalog.Glyph(t) == ControlCenterText.CatalogGlyph).Should().Equal(WidgetTypes.Control, WidgetTypes.ControlWin);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Control, 48).Should().BeGreaterThan(0);
    }
}
