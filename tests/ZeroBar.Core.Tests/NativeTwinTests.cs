using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

/// <summary>Los widgets "X de Windows": la celda de su widget propio, pero el clic abre la interfaz nativa de Windows.</summary>
public class NativeTwinTests
{
    public static TheoryData<string, string, string, string> Twins => new()
    {
        { WidgetTypes.ClockWin, WidgetTypes.Clock, "Reloj de Windows", "Windows clock" },
        { WidgetTypes.VolumeWin, WidgetTypes.Volume, "Volumen de Windows", "Windows volume" },
        { WidgetTypes.NetworkWin, WidgetTypes.Network, "Red de Windows", "Windows network" },
        { WidgetTypes.BluetoothWin, WidgetTypes.Bluetooth, "Bluetooth de Windows", "Windows Bluetooth" },
        { WidgetTypes.ControlWin, WidgetTypes.Control, "Configuración rápida de Windows", "Windows Quick Settings" },
        { WidgetTypes.LanguageWin, WidgetTypes.Language, "Idioma de Windows", "Windows language" },
        { WidgetTypes.SwitcherWin, WidgetTypes.Switcher, "Vista de tareas de Windows", "Windows Task View" },
        { WidgetTypes.WeatherWin, WidgetTypes.Weather, "Clima de Windows", "Windows weather" },
    };

    public static TheoryData<string, string> Pairs
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (object[] row in Twins) data.Add((string)row[0], (string)row[1]);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Twin_is_registered_right_after_its_own_widget_and_maps_to_it(string twin, string own)
    {
        WidgetTypes.IsKnown(twin).Should().BeTrue();
        WidgetTypes.NativeTwinOf(twin).Should().Be(own);
        WidgetTypes.IsNativeTwin(twin).Should().BeTrue();
        WidgetTypes.IsNativeTwin(own).Should().BeFalse();
        WidgetTypes.NativeTwinOf(own).Should().BeNull();
        var all = WidgetTypes.All.ToList();
        all.IndexOf(twin).Should().Be(all.IndexOf(own) + 1);
        WidgetTypes.IsRepeatable(twin).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Twins))]
    public void Twin_has_names_in_both_languages_the_glyph_and_width_of_its_own_widget_and_no_panel(string twin, string own, string es, string en)
    {
        var before = L.Current;
        try
        {
            L.Set(Lang.Es);
            WidgetCatalog.Name(twin).Should().Be(es);
            L.Set(Lang.En);
            WidgetCatalog.Name(twin).Should().Be(en);
        }
        finally { L.Set(before); }
        WidgetCatalog.Glyph(twin).Should().NotBeEmpty().And.Be(WidgetCatalog.Glyph(own));
        WidgetCatalog.HasPanel(twin).Should().BeFalse("abre la interfaz de Windows, no un panel de ZeroBar");
        foreach (int height in new[] { 36, 44, 48 })
            BarPreviewLayout.ApproxWidth(twin, height).Should().BeGreaterThan(0).And.Be(BarPreviewLayout.ApproxWidth(own, height));
    }

    [Fact]
    public void Twin_set_is_exactly_the_eight_widgets_and_other_types_are_not_twins()
    {
        WidgetTypes.All.Where(WidgetTypes.IsNativeTwin).Should().BeEquivalentTo(Twins.Select(t => (string)t[0]));
        // La pareja de notificaciones es anterior y va aparte (misma campana, sin mapeo).
        WidgetTypes.IsNativeTwin(WidgetTypes.Notifications).Should().BeFalse();
        WidgetTypes.NativeTwinOf(WidgetTypes.NotificationCenter).Should().BeNull();
        WidgetTypes.NativeTwinOf(null).Should().BeNull();
        WidgetTypes.NativeTwinOf("hologram").Should().BeNull();
    }

    [Fact]
    public void Glyphs_are_unique_among_non_twins_and_each_twin_shares_its_own_widgets_glyph()
    {
        WidgetTypes.All.Where(t => !WidgetTypes.IsNativeTwin(t) && t != WidgetTypes.NotificationCenter)
            .Select(WidgetCatalog.Glyph).Should().OnlyHaveUniqueItems();
        foreach (string twin in WidgetTypes.All.Where(WidgetTypes.IsNativeTwin))
            WidgetCatalog.Glyph(twin).Should().Be(WidgetCatalog.Glyph(WidgetTypes.NativeTwinOf(twin)!), twin);
    }

    [Fact]
    public void Only_widgets_with_their_own_panel_have_panel_opacity_so_no_twin_does()
    {
        foreach (string twin in WidgetTypes.All.Where(WidgetTypes.IsNativeTwin))
            WidgetCatalog.HasPanel(twin).Should().BeFalse(twin);
    }

    [Fact]
    public void Normalize_keeps_a_twin_next_to_its_own_widget_in_the_same_zone_but_not_two_of_the_same_twin()
    {
        var zones = new ZoneSettings
        {
            Right =
            [
                new() { Id = "clock", Type = WidgetTypes.Clock },
                new() { Id = "clockwin", Type = WidgetTypes.ClockWin },
                new() { Id = "clockwin2", Type = WidgetTypes.ClockWin },
                new() { Id = "volume", Type = WidgetTypes.Volume },
                new() { Id = "volumewin", Type = WidgetTypes.VolumeWin },
            ],
        };
        var normalized = ZoneLayout.Normalize(zones);
        normalized.Right.Select(w => w.Type).Should().Equal(WidgetTypes.Clock, WidgetTypes.ClockWin, WidgetTypes.Volume, WidgetTypes.VolumeWin);
    }

    [Fact]
    public void A_twin_can_be_added_where_its_own_widget_already_is()
    {
        var zones = ZoneLayout.CreateDefault();
        ZoneLayout.IsPresent(zones, WidgetTypes.Clock).Should().BeTrue();
        ZoneLayout.CanAdd(zones, BarZone.Right, WidgetTypes.ClockWin).Should().BeTrue();
        var added = ZoneLayout.Add(zones, BarZone.Right, WidgetTypes.ClockWin);
        added.Right.Select(w => w.Type).Should().Contain([WidgetTypes.Clock, WidgetTypes.ClockWin]);
        ZoneLayout.CanAdd(added, BarZone.Right, WidgetTypes.ClockWin).Should().BeFalse();
    }

    [Fact]
    public void A_clock_twin_reads_the_same_date_setting_as_the_clock()
    {
        var twin = new WidgetInstance
        {
            Id = "clockwin", Type = WidgetTypes.ClockWin,
            Settings = new Dictionary<string, string> { [WidgetOptions.DateKey] = WidgetOptions.ClockDateValue(ClockDateMode.Always) },
        };
        WidgetOptions.ClockDate(twin).Should().Be(ClockDateMode.Always);
    }
}
