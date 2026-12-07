using FluentAssertions;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class MicTextTests
{
    private static VolumeSnapshot Level(int level, bool muted = false) => new(true, level, muted, "Micrófono (USB)");

    [Fact]
    public void Glyph_is_microphone_or_mic_off_when_muted()
    {
        MicText.Glyph(Level(60)).Should().Be("");
        MicText.Glyph(Level(60, muted: true)).Should().Be("");
        MicText.Glyph(Level(0)).Should().Be(""); // nivel 0 sin silencio no es silenciado
        MicText.Glyph(VolumeSnapshot.NoDevice).Should().Be("");
    }

    [Fact]
    public void No_device_is_dimmed_only_without_device()
    {
        MicText.IsDimmed(VolumeSnapshot.NoDevice).Should().BeTrue();
        MicText.IsDimmed(Level(50)).Should().BeFalse();
        MicText.IsDimmed(Level(50, muted: true)).Should().BeFalse();
    }

    [Fact]
    public void Tooltip_es_and_en()
    {
        MicText.Tooltip(Level(60), Lang.Es).Should().Be("Micrófono: 60 %");
        MicText.Tooltip(Level(60), Lang.En).Should().Be("Microphone: 60 %");
        MicText.Tooltip(Level(60, muted: true), Lang.Es).Should().Be("Micrófono silenciado");
        MicText.Tooltip(Level(60, muted: true), Lang.En).Should().Be("Microphone muted");
        MicText.Tooltip(VolumeSnapshot.NoDevice, Lang.Es).Should().Be("Sin micrófono");
        MicText.Tooltip(VolumeSnapshot.NoDevice, Lang.En).Should().Be("No microphone");
    }

    [Fact]
    public void Wheel_uses_the_volume_step_and_clamps()
    {
        MicText.WheelStep.Should().Be(VolumeText.WheelStep);
        MicText.AfterWheel(60, 1).Should().Be(62);
        MicText.AfterWheel(60, -3).Should().Be(54);
        MicText.AfterWheel(99, 5).Should().Be(100);
        MicText.AfterWheel(1, -5).Should().Be(0);
    }

    [Theory]
    [InlineData(0f, 0.0)]
    [InlineData(-1f, 0.0)]
    [InlineData(float.NaN, 0.0)]
    [InlineData(1f, 1.0)]
    [InlineData(2f, 1.0)]
    [InlineData(0.001f, 0.0)] // -60 dB: el piso
    [InlineData(0.0001f, 0.0)]
    [InlineData(0.0316227766f, 0.5)] // -30 dB: la mitad
    public void Meter_fraction_maps_linear_peak_through_decibels(float peak, double fraction) =>
        MicText.MeterFraction(peak).Should().BeApproximately(fraction, 1e-4);

    [Fact]
    public void Meter_fraction_grows_with_the_peak()
    {
        double previous = -1;
        foreach (float peak in new[] { 0.002f, 0.01f, 0.05f, 0.2f, 0.7f, 1f })
        {
            double now = MicText.MeterFraction(peak);
            now.Should().BeGreaterThan(previous);
            previous = now;
        }
    }

    [Fact]
    public void Meter_attacks_instantly_and_falls_slowly()
    {
        MicText.MeterNext(0.2, 0.9).Should().Be(0.9);
        MicText.MeterNext(0.9, 0.0).Should().BeApproximately(0.9 - MicText.MeterFall, 1e-9);
        MicText.MeterNext(0.9, 0.85).Should().BeApproximately(0.85, 1e-9); // la caída no pasa de lo pedido
        MicText.MeterNext(0.05, 0.0).Should().Be(0.0);
        MicText.MeterNext(0.0, 0.0).Should().Be(0.0);
    }
}

public class BrightnessMathTests
{
    [Theory]
    [InlineData(50, 1, 55)]
    [InlineData(50, -1, 45)]
    [InlineData(50, 3, 65)]
    [InlineData(98, 1, 100)]
    [InlineData(100, 5, 100)]
    [InlineData(3, -1, 0)]
    [InlineData(0, -4, 0)]
    [InlineData(50, 0, 50)]
    public void Wheel_moves_five_percent_per_notch_and_clamps(int percent, int notches, int expected) =>
        BrightnessMath.AfterWheel(percent, notches).Should().Be(expected);

    [Theory]
    [InlineData(0u, 0u, 100u, 0)]
    [InlineData(75u, 0u, 100u, 75)]
    [InlineData(100u, 0u, 100u, 100)]
    [InlineData(30u, 10u, 50u, 50)] // rango que no empieza en 0
    [InlineData(10u, 10u, 50u, 0)]
    [InlineData(5u, 10u, 50u, 0)] // fuera de rango: se acota
    [InlineData(999u, 10u, 50u, 100)]
    [InlineData(5u, 5u, 5u, 0)] // rango vacío
    public void To_percent_normalizes_the_raw_range(uint current, uint min, uint max, int expected) =>
        BrightnessMath.ToPercent(current, min, max).Should().Be(expected);

    [Theory]
    [InlineData(0, 0u, 100u, 0u)]
    [InlineData(70, 0u, 100u, 70u)]
    [InlineData(50, 10u, 50u, 30u)]
    [InlineData(100, 10u, 50u, 50u)]
    [InlineData(-5, 10u, 50u, 10u)]
    [InlineData(150, 10u, 50u, 50u)]
    [InlineData(33, 0u, 10u, 3u)] // redondeo al valor crudo más cercano
    [InlineData(40, 5u, 5u, 5u)]
    public void From_percent_maps_into_the_raw_range(int percent, uint min, uint max, uint expected) =>
        BrightnessMath.FromPercent(percent, min, max).Should().Be(expected);

    [Fact]
    public void Percent_round_trips_for_a_hundred_step_range()
    {
        for (int p = 0; p <= 100; p++)
            BrightnessMath.ToPercent(BrightnessMath.FromPercent(p, 0, 100), 0, 100).Should().Be(p);
    }
}

public class BrightnessWriteGateTests
{
    [Fact]
    public void First_value_is_written_immediately()
    {
        var gate = new BrightnessWriteGate();
        gate.Submit(40).Should().Be(40);
        gate.IsBusy.Should().BeTrue();
    }

    [Fact]
    public void While_one_is_in_flight_new_values_are_held_and_only_the_last_survives()
    {
        var gate = new BrightnessWriteGate();
        gate.Submit(40).Should().Be(40);
        gate.Submit(45).Should().BeNull();
        gate.Submit(50).Should().BeNull();
        gate.Submit(55).Should().BeNull();
        gate.Complete().Should().Be(55); // 45 y 50 se descartan
        gate.Complete().Should().BeNull();
        gate.IsBusy.Should().BeFalse();
    }

    [Fact]
    public void Pending_equal_to_what_was_just_written_is_dropped()
    {
        var gate = new BrightnessWriteGate();
        gate.Submit(40).Should().Be(40);
        gate.Submit(60).Should().BeNull();
        gate.Submit(40).Should().BeNull(); // el usuario volvió al valor que ya está yendo
        gate.Complete().Should().BeNull();
        gate.IsBusy.Should().BeFalse();
    }

    [Fact]
    public void Idle_gate_accepts_the_next_value_immediately()
    {
        var gate = new BrightnessWriteGate();
        gate.Submit(10);
        gate.Complete().Should().BeNull();
        gate.Submit(10).Should().Be(10); // lo mismo de nuevo, ya libre: se escribe
        gate.Complete();
        gate.Submit(20).Should().Be(20);
    }

    [Fact]
    public void Complete_without_anything_in_flight_is_harmless()
    {
        var gate = new BrightnessWriteGate();
        gate.Complete().Should().BeNull();
        gate.IsBusy.Should().BeFalse();
    }

    [Fact]
    public void A_burst_never_has_two_writes_in_flight()
    {
        var gate = new BrightnessWriteGate();
        var written = new List<int>();
        int? next = gate.Submit(0);
        written.Add(next!.Value);
        for (int v = 1; v <= 20; v++) gate.Submit(v).Should().BeNull();
        while ((next = gate.Complete()) is { } v2) written.Add(v2);
        written.Should().Equal(0, 20);
    }
}

public class BrightnessTextTests
{
    private static BrightnessMonitor Ext(string id, string? name, int percent = 70) => new(id, name, percent, false);

    private static BrightnessMonitor Internal(string id = "wmi:x", int percent = 70) => new(id, null, percent, true);

    [Fact]
    public void Tooltip_shows_the_first_monitor_level()
    {
        var snapshot = new BrightnessSnapshot(true, [Internal(percent: 70), Ext("ddc:1", "Dell", 30)]);
        BrightnessText.Tooltip(snapshot, Lang.Es).Should().Be("Brillo: 70 %");
        BrightnessText.Tooltip(snapshot, Lang.En).Should().Be("Brightness: 70 %");
    }

    [Fact]
    public void Tooltip_unavailable_only_after_scanning()
    {
        BrightnessText.Tooltip(BrightnessSnapshot.None, Lang.Es).Should().Be("Brillo no disponible");
        BrightnessText.Tooltip(BrightnessSnapshot.None, Lang.En).Should().Be("Brightness unavailable");
        BrightnessText.Tooltip(BrightnessSnapshot.Unknown, Lang.Es).Should().Be("Brillo"); // aún leyendo
        BrightnessText.IsDimmed(BrightnessSnapshot.None).Should().BeTrue();
        BrightnessText.IsDimmed(BrightnessSnapshot.Unknown).Should().BeFalse();
        BrightnessText.IsDimmed(new BrightnessSnapshot(true, [Internal()])).Should().BeFalse();
    }

    [Fact]
    public void Glyph_is_brightness()
    {
        BrightnessText.Glyph.Should().Be("");
        WidgetCatalog.Glyph(WidgetTypes.Brightness).Should().Be("");
        WidgetCatalog.Glyph(WidgetTypes.Mic).Should().Be("");
    }

    [Fact]
    public void Monitor_names_internal_named_and_generic()
    {
        var monitors = new[] { Internal(), Ext("a", "VX2718-2KPC"), Ext("b", "Generic PnP Monitor"), Ext("c", null), Ext("d", "Monitor PnP genérico") };
        BrightnessText.MonitorNames(monitors, Lang.Es).Should().Equal("Pantalla integrada", "VX2718-2KPC", "Monitor 2", "Monitor 3", "Monitor 4");
        BrightnessText.MonitorNames(monitors, Lang.En).Should().Equal("Built-in display", "VX2718-2KPC", "Monitor 2", "Monitor 3", "Monitor 4");
    }

    [Fact]
    public void Monitor_names_number_the_externals_without_counting_the_internal_panel()
    {
        var monitors = new[] { Internal(), Ext("a", null) };
        BrightnessText.MonitorNames(monitors, Lang.Es).Should().Equal("Pantalla integrada", "Monitor 1");
    }

    [Fact]
    public void Identical_names_get_a_counter()
    {
        var monitors = new[] { Ext("a", "DELL U2720Q"), Ext("b", "dell u2720q"), Ext("c", "LG") };
        BrightnessText.MonitorNames(monitors, Lang.Es).Should().Equal("DELL U2720Q (1)", "dell u2720q (2)", "LG");
    }

    [Fact]
    public void Sort_puts_internal_first_then_by_name_and_id()
    {
        var sorted = BrightnessText.Sort([Ext("z", "Zeta"), Ext("b", "Alfa"), Internal("wmi:1"), Ext("a", "alfa")]);
        sorted.Select(m => m.Id).Should().Equal("wmi:1", "a", "b", "z");
    }

    [Fact]
    public void Unavailable_message_is_bilingual()
    {
        BrightnessText.UnavailableMessage(Lang.Es).Should().NotBeNullOrWhiteSpace();
        BrightnessText.UnavailableMessage(Lang.En).Should().NotBe(BrightnessText.UnavailableMessage(Lang.Es));
    }
}

public class BrightnessSnapshotTests
{
    [Fact]
    public void Equality_compares_the_monitor_lists_by_value()
    {
        var a = new BrightnessSnapshot(true, [new BrightnessMonitor("x", "n", 50, false)]);
        var b = new BrightnessSnapshot(true, [new BrightnessMonitor("x", "n", 50, false)]);
        a.Equals(b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
        a.Equals(a.WithPercent("x", 51)).Should().BeFalse();
        a.Equals(new BrightnessSnapshot(false, a.Monitors)).Should().BeFalse();
        BrightnessSnapshot.None.Equals(BrightnessSnapshot.Unknown).Should().BeFalse();
    }

    [Fact]
    public void With_percent_changes_only_that_monitor_and_clamps()
    {
        var snapshot = new BrightnessSnapshot(true, [new BrightnessMonitor("a", null, 10, true), new BrightnessMonitor("b", "n", 20, false)]);
        var next = snapshot.WithPercent("b", 150);
        next.Monitors.Select(m => m.Percent).Should().Equal(10, 100);
        snapshot.Monitors[1].Percent.Should().Be(20); // inmutable
        snapshot.WithPercent("nope", 5).Should().Be(snapshot);
    }

    [Fact]
    public void Primary_is_the_first_and_unavailable_needs_a_scan()
    {
        BrightnessSnapshot.None.Primary.Should().BeNull();
        BrightnessSnapshot.None.IsUnavailable.Should().BeTrue();
        BrightnessSnapshot.Unknown.IsUnavailable.Should().BeFalse();
    }
}

public class T15bWidgetRegistrationTests
{
    [Fact]
    public void Mic_and_brightness_are_known_catalog_types_with_names()
    {
        WidgetTypes.IsKnown("mic").Should().BeTrue();
        WidgetTypes.IsKnown("brightness").Should().BeTrue();
        WidgetTypes.All.Should().Contain([WidgetTypes.Mic, WidgetTypes.Brightness]);
        WidgetCatalog.Name(WidgetTypes.Mic).Should().NotBe("mic").And.NotBeNullOrWhiteSpace(); // el idioma es global: sin tocarlo
        WidgetCatalog.Name(WidgetTypes.Brightness).Should().NotBe("brightness").And.NotBeNullOrWhiteSpace();
    }
}
