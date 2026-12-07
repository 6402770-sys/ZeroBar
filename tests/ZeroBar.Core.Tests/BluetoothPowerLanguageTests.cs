using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class BluetoothTextTests
{
    private static PairedDevice Dev(string id, string name, bool connected = false) => new(id, name, connected);

    private static BluetoothSnapshot On(params PairedDevice[] devices) => new(BluetoothRadio.On, BluetoothText.Arrange(devices));

    [Fact]
    public void Glyph_is_bluetooth_and_dims_unless_radio_is_on()
    {
        BluetoothText.Glyph.Should().Be("");
        BluetoothText.IsDimmed(On()).Should().BeFalse();
        BluetoothText.IsDimmed(new BluetoothSnapshot(BluetoothRadio.Off, [])).Should().BeTrue();
        BluetoothText.IsDimmed(BluetoothSnapshot.NoAdapter).Should().BeTrue();
        BluetoothText.IsDimmed(BluetoothSnapshot.Unknown).Should().BeTrue();
    }

    [Fact]
    public void Tooltip_lists_connected_devices_in_order()
    {
        BluetoothSnapshot snapshot = On(Dev("1", "Mouse Y", true), Dev("2", "Auriculares X", true), Dev("3", "Teclado", false));
        BluetoothText.Tooltip(snapshot, Lang.Es).Should().Be("Bluetooth activado · Conectados: Auriculares X, Mouse Y");
        BluetoothText.Tooltip(snapshot, Lang.En).Should().Be("Bluetooth on · Connected: Auriculares X, Mouse Y");
    }

    [Fact]
    public void Tooltip_states_without_connected_devices()
    {
        BluetoothText.Tooltip(On(Dev("1", "Teclado")), Lang.Es).Should().Be("Bluetooth activado · Ningún dispositivo conectado");
        BluetoothText.Tooltip(On(), Lang.En).Should().Be("Bluetooth on · No devices connected");
        BluetoothText.Tooltip(new BluetoothSnapshot(BluetoothRadio.Off, []), Lang.Es).Should().Be("Bluetooth desactivado");
        BluetoothText.Tooltip(new BluetoothSnapshot(BluetoothRadio.Off, []), Lang.En).Should().Be("Bluetooth off");
        BluetoothText.Tooltip(BluetoothSnapshot.NoAdapter, Lang.Es).Should().Be("Sin Bluetooth");
        BluetoothText.Tooltip(BluetoothSnapshot.NoAdapter, Lang.En).Should().Be("No Bluetooth");
        BluetoothText.ConnectedLabel(Lang.Es).Should().Be("Conectado");
    }

    [Fact]
    public void Arrange_puts_connected_first_then_by_name_ignoring_case()
    {
        IReadOnlyList<PairedDevice> list = BluetoothText.Arrange([Dev("a", "zeta"), Dev("b", "Beta", true), Dev("c", "alfa"), Dev("d", "Omega", true)]);
        list.Select(d => d.Name).Should().Equal("Beta", "Omega", "alfa", "zeta");
    }

    [Fact]
    public void Arrange_merges_classic_and_le_entries_of_the_same_device_and_drops_nameless_ones()
    {
        IReadOnlyList<PairedDevice> list = BluetoothText.Arrange([Dev("classic", "Auriculares"), Dev("le", "auriculares ", true), Dev("x", "  "), Dev("y", "")]);
        list.Should().ContainSingle();
        list[0].Name.Should().Be("Auriculares");
        list[0].Connected.Should().BeTrue();
    }

    [Fact]
    public void Snapshots_compare_by_content()
    {
        On(Dev("1", "A", true)).Should().Be(On(Dev("1", "A", true)));
        On(Dev("1", "A", true)).Equals(On(Dev("1", "A", false))).Should().BeFalse();
        On(Dev("1", "A")).Equals(new BluetoothSnapshot(BluetoothRadio.Off, BluetoothText.Arrange([Dev("1", "A")]))).Should().BeFalse();
        On().Should().Be(On());
    }
}

public class PowerPlanTextTests
{
    [Fact]
    public void Cell_text_and_tooltip()
    {
        var snapshot = new PowerPlanSnapshot(Guid.NewGuid(), "Equilibrado");
        PowerPlanText.CellText(snapshot).Should().Be("Equilibrado");
        PowerPlanText.Tooltip(snapshot, Lang.Es).Should().Be("Plan de energía: Equilibrado");
        PowerPlanText.Tooltip(snapshot with { Name = "Balanced" }, Lang.En).Should().Be("Power plan: Balanced");
        PowerPlanText.CellText(PowerPlanSnapshot.None).Should().Be("—");
        PowerPlanText.Tooltip(PowerPlanSnapshot.None, Lang.Es).Should().Be("Plan de energía");
        PowerPlanText.Glyph.Should().Be("");
        PowerPlanText.CellMaxTextWidth.Should().Be(120);
    }

    [Fact]
    public void Arrange_sorts_by_name_and_drops_nameless_and_duplicates()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        IReadOnlyList<PowerPlan> plans = PowerPlanText.Arrange([new(a, "Equilibrado"), new(b, "alto rendimiento"), new(c, " "), new(a, "Equilibrado")]);
        plans.Select(p => p.Name).Should().Equal("alto rendimiento", "Equilibrado");
    }

    [Fact]
    public void Snapshots_compare_by_value()
    {
        Guid id = Guid.NewGuid();
        new PowerPlanSnapshot(id, "A").Should().Be(new PowerPlanSnapshot(id, "A"));
        new PowerPlanSnapshot(id, "A").Should().NotBe(new PowerPlanSnapshot(id, "B"));
    }
}

public class LanguageTextTests
{
    [Theory]
    [InlineData("español (Argentina)", "ESP")]
    [InlineData("Español", "ESP")]
    [InlineData("English (United States)", "ENG")]
    [InlineData("português (Brasil)", "POR")]
    [InlineData("Português", "POR")]
    [InlineData("Deutsch (Deutschland)", "DEU")]
    [InlineData("français (France)", "FRA")]
    [InlineData("Français, Canada", "FRA")]
    [InlineData("čeština (Česko)", "CES")]
    [InlineData("Ñandú", "NAN")]
    [InlineData("日本語 (日本)", "日本語")]
    [InlineData("Ab", "AB")]
    [InlineData("", "")]
    public void Abbreviation_is_three_letters_without_diacritics(string native, string expected) =>
        LanguageText.Abbreviation(native).Should().Be(expected);

    [Fact]
    public void Display_capitalizes_the_native_name()
    {
        LanguageText.Display("español (Argentina)").Should().Be("Español (Argentina)");
        LanguageText.Display("English (United States)").Should().Be("English (United States)");
        LanguageText.Display("").Should().Be("");
    }

    [Theory]
    [InlineData("Latinoamericano", "LATI")]
    [InlineData("Estados Unidos", "EU")]
    [InlineData("Estados Unidos-Internacional", "EUI")]
    [InlineData("Dvorak", "DVOR")]
    [InlineData("US", "US")]
    [InlineData("Español (España)", "EE")]
    [InlineData("", "")]
    public void Layout_tag_is_short(string layout, string expected) => LanguageText.LayoutTag(layout).Should().Be(expected);

    private static LanguageSnapshot Snapshot(bool multiple, string tag = "EU") => new(0x04090409, "ENG", "English (United States)", "Estados Unidos", tag, multiple);

    [Fact]
    public void Second_line_needs_44px_bar_multiple_layouts_and_a_tag()
    {
        LanguageText.ShowsTag(Snapshot(true), 44).Should().BeTrue();
        LanguageText.ShowsTag(Snapshot(true), 52).Should().BeTrue();
        LanguageText.ShowsTag(Snapshot(true), 40).Should().BeFalse();
        LanguageText.ShowsTag(Snapshot(false), 44).Should().BeFalse();
        LanguageText.ShowsTag(Snapshot(true, tag: ""), 44).Should().BeFalse();
    }

    [Fact]
    public void Tooltip_has_language_and_keyboard_in_both_languages()
    {
        var snapshot = new LanguageSnapshot(0x080A2C0A, "ESP", "español (Argentina)", "Latinoamericano", "LATI", false);
        LanguageText.Tooltip(snapshot, Lang.Es).Should().Be("Español (Argentina) · Teclado: Latinoamericano");
        LanguageText.Tooltip(snapshot, Lang.En).Should().Be("Español (Argentina) · Keyboard: Latinoamericano");
        LanguageText.Tooltip(snapshot with { LayoutName = "" }, Lang.Es).Should().Be("Español (Argentina)");
        LanguageText.Tooltip(LanguageSnapshot.None, Lang.Es).Should().Be("Idioma de entrada");
    }

    [Fact]
    public void Group_keeps_windows_order_and_merges_same_language()
    {
        InputLayout[] layouts =
        [
            new(0x080A080A, "español (México)", "Latinoamericano"),
            new(0x04090409, "English (United States)", "Estados Unidos"),
            new(0x080A0001, "español (México)", "Otra"),
        ];
        IReadOnlyList<InputLanguageGroup> groups = LanguageText.Group(layouts);
        groups.Select(g => g.LanguageName).Should().Equal("Español (México)", "English (United States)");
        groups[0].Layouts.Select(l => l.LayoutName).Should().Equal("Latinoamericano", "Otra");
    }

    [Fact]
    public void Snapshots_compare_by_value()
    {
        Snapshot(true).Should().Be(Snapshot(true));
        Snapshot(true).Should().NotBe(Snapshot(false));
    }
}

public class T15b2WidgetRegistrationTests
{
    [Fact]
    public void Bluetooth_powerplan_and_language_are_known_catalog_types_with_names_and_glyphs()
    {
        foreach (string type in new[] { "bluetooth", "powerplan", "language" })
        {
            WidgetTypes.IsKnown(type).Should().BeTrue();
            WidgetTypes.All.Should().Contain(type);
            WidgetCatalog.Name(type).Should().NotBeNullOrWhiteSpace();
            WidgetCatalog.Glyph(type).Should().NotBeEmpty();
        }
        WidgetCatalog.Glyph(WidgetTypes.Bluetooth).Should().Be("");
        WidgetCatalog.Glyph(WidgetTypes.PowerPlan).Should().Be("");
    }

    [Fact]
    public void Preview_gives_the_new_types_a_width()
    {
        // La vista previa da un ancho propio a cada tipo conocido (0 = tipo desconocido).
        foreach (string type in new[] { WidgetTypes.Bluetooth, WidgetTypes.PowerPlan, WidgetTypes.Language }) BarPreviewLayout.ApproxWidth(type, 48).Should().BeGreaterThan(0);
    }
}
