using System.Globalization;
using FluentAssertions;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class ClockTextTests
{
    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void Delay_just_before_the_minute_is_the_remainder_plus_margin()
    {
        var now = new DateTime(2026, 12, 5, 12, 0, 59, 990);
        ClockText.DelayToNextMinute(now).Should().Be(TimeSpan.FromMilliseconds(10) + ClockText.TickMargin);
        ClockText.DelayToNextMinute(now).TotalMilliseconds.Should().BeApproximately(30, 0.001);
    }

    [Fact]
    public void Delay_on_an_exact_minute_is_a_full_minute()
    {
        var now = new DateTime(2026, 12, 5, 12, 0, 0);
        ClockText.DelayToNextMinute(now).Should().Be(TimeSpan.FromMinutes(1) + ClockText.TickMargin);
    }
    [Theory]
    [InlineData(1, 59_000)]
    [InlineData(30, 30_000)]
    [InlineData(59, 1_000)]
    public void Delay_counts_the_rest_of_the_minute(int second, double remainingMs)
    {
        var now = new DateTime(2026, 12, 5, 23, 59, second);
        ClockText.DelayToNextMinute(now).TotalMilliseconds.Should().BeApproximately(remainingMs + 20, 0.001);
    }


    [Fact]
    public void Delay_never_is_zero_or_negative_and_never_exceeds_a_minute_plus_margin()
    {
        for (int ms = 0; ms < 60_000; ms += 997)
        {
            var now = new DateTime(2026, 1, 1, 8, 15, 0).AddMilliseconds(ms);
            TimeSpan delay = ClockText.DelayToNextMinute(now);
            delay.Should().BeGreaterThan(ClockText.TickMargin - TimeSpan.FromTicks(1));
            delay.Should().BeLessOrEqualTo(TimeSpan.FromMinutes(1) + ClockText.TickMargin);
            (now + delay).Second.Should().Be(0); // dispara ya en el minuto nuevo
        }
    }

    [Fact]
    public void Texts_follow_the_culture()
    {
        var now = new DateTime(2026, 12, 5, 23, 31, 0);
        ClockText.Time(now, EnUs).Should().Be("11:31 PM");
        ClockText.ShortDate(now, EnUs).Should().Be("12/5/2026");
        ClockText.LongDate(now, EnUs).Should().Contain("December").And.Contain("2026");
    }

    [Fact]
    public void Samples_cover_every_hour_and_month()
    {
        IReadOnlyList<string> times = ClockText.TimeSamples(EnUs);
        times.Should().HaveCount(24);
        times.Should().Contain("12:48 AM").And.Contain("1:48 AM").And.Contain("11:48 PM");
        ClockText.DateSamples(EnUs).Should().HaveCount(12).And.Contain("8/28/2088");
    }
}

public class VolumeStatusTests
{
    private static VolumeSnapshot Level(int level, bool muted = false, string? name = null) => new(true, level, muted, name);

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "")]
    [InlineData(33, "")]
    [InlineData(34, "")]
    [InlineData(66, "")]
    [InlineData(67, "")]
    [InlineData(100, "")]
    public void Glyph_by_level_ranges(int level, string glyph) => VolumeText.Glyph(Level(level)).Should().Be(glyph);

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void Muted_glyph_ignores_the_level(int level) => VolumeText.Glyph(Level(level, muted: true)).Should().Be("");

    [Fact]
    public void No_device_glyph_is_muted() => VolumeText.Glyph(VolumeSnapshot.NoDevice).Should().Be("");

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.45f, 45)]
    [InlineData(0.455f, 46)]
    [InlineData(1f, 100)]
    [InlineData(1.5f, 100)]
    [InlineData(-0.2f, 0)]
    [InlineData(float.NaN, 0)]
    public void Level_from_scalar_rounds_and_clamps(float scalar, int level) => VolumeSnapshot.LevelFromScalar(scalar).Should().Be(level);

    [Fact]
    public void Tooltip_texts()
    {
        VolumeText.Tooltip(Level(45, name: "Altavoces (Realtek)"), Lang.Es).Should().Be("Altavoces (Realtek): 45 %");
        VolumeText.Tooltip(Level(45, name: "Speakers"), Lang.En).Should().Be("Speakers: 45 %");
        VolumeText.Tooltip(Level(0, muted: true, name: "Altavoces"), Lang.Es).Should().Be("Altavoces: 0 % (silenciado)");
        VolumeText.Tooltip(Level(30, muted: true, name: "Speakers"), Lang.En).Should().Be("Speakers: 30 % (muted)");
        VolumeText.Tooltip(Level(30), Lang.Es).Should().Be("Volumen: 30 %");
        VolumeText.Tooltip(Level(30), Lang.En).Should().Be("Volume: 30 %");
        VolumeText.Tooltip(VolumeSnapshot.NoDevice, Lang.Es).Should().Be("Sin dispositivo de audio");
        VolumeText.Tooltip(VolumeSnapshot.NoDevice, Lang.En).Should().Be("No audio device");
    }

    [Theory]
    [InlineData(50, 1, 52)]
    [InlineData(50, -1, 48)]
    [InlineData(50, 3, 56)]
    [InlineData(99, 1, 100)]
    [InlineData(1, -1, 0)]
    [InlineData(0, -5, 0)]
    [InlineData(100, 2, 100)]
    public void Wheel_steps_two_per_notch_and_clamps(int level, int notches, int expected) => VolumeText.AfterWheel(level, notches).Should().Be(expected);

    [Fact]
    public void Snapshots_compare_by_value()
    {
        Level(40, false, "A").Should().Be(Level(40, false, "A"));
        Level(40, false, "A").Should().NotBe(Level(41, false, "A"));
        Level(40, false, "A").Should().NotBe(Level(40, true, "A"));
        Level(40, false, "A").Should().NotBe(Level(40, false, "B"));
        VolumeSnapshot.NoDevice.Should().Be(new VolumeSnapshot(false, 0, false, null));
    }
}

public class NetworkStatusTests
{
    private static NetworkSnapshot Wifi(int? bars, string? name = "MiRed", bool internet = true) => new(NetworkKind.WiFi, name, bars, internet);

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "")]
    [InlineData(2, "")]
    [InlineData(3, "")]
    [InlineData(4, "")]
    [InlineData(5, "")]
    public void Wifi_glyph_by_bars(int bars, string glyph) => NetworkText.Glyph(Wifi(bars)).Should().Be(glyph);

    [Fact]
    public void Wifi_glyph_with_unknown_bars_is_full() => NetworkText.Glyph(Wifi(null)).Should().Be("");

    [Fact]
    public void Other_kinds_glyphs()
    {
        NetworkText.Glyph(new NetworkSnapshot(NetworkKind.Wired, null, null, true)).Should().Be("");
        NetworkText.Glyph(NetworkSnapshot.Disconnected).Should().Be("");
        NetworkText.Glyph(new NetworkSnapshot(NetworkKind.Cellular, "Claro", 2, true)).Should().Be("");
        NetworkText.Glyph(new NetworkSnapshot(NetworkKind.Cellular, "Claro", null, true)).Should().Be("");
    }

    [Fact]
    public void Tooltip_texts()
    {
        NetworkText.Tooltip(Wifi(3), Lang.Es).Should().Be("Wi-Fi: MiRed\nAcceso a Internet");
        NetworkText.Tooltip(Wifi(3), Lang.En).Should().Be("Wi-Fi: MiRed\nInternet access");
        NetworkText.Tooltip(Wifi(3, internet: false), Lang.Es).Should().Be("Wi-Fi: MiRed\nSin acceso a Internet");
        NetworkText.Tooltip(Wifi(3, internet: false), Lang.En).Should().Be("Wi-Fi: MiRed\nNo Internet access");
        NetworkText.Tooltip(Wifi(3, name: null), Lang.Es).Should().Be("Wi-Fi\nAcceso a Internet");
        NetworkText.Tooltip(new NetworkSnapshot(NetworkKind.Wired, null, null, true), Lang.Es).Should().Be("Ethernet\nAcceso a Internet");
        NetworkText.Tooltip(new NetworkSnapshot(NetworkKind.Wired, null, null, false), Lang.En).Should().Be("Ethernet\nNo Internet access");
        NetworkText.Tooltip(new NetworkSnapshot(NetworkKind.Cellular, "Claro", 4, true), Lang.En).Should().Be("Mobile data: Claro\nInternet access");
        NetworkText.Tooltip(NetworkSnapshot.Disconnected, Lang.Es).Should().Be("Sin conexión");
        NetworkText.Tooltip(NetworkSnapshot.Disconnected, Lang.En).Should().Be("Not connected");
    }

    [Fact]
    public void Snapshots_compare_by_value()
    {
        Wifi(3).Should().Be(Wifi(3));
        Wifi(3).Should().NotBe(Wifi(4));
        Wifi(3).Should().NotBe(Wifi(3, "Otra"));
        Wifi(3).Should().NotBe(Wifi(3, internet: false));
        NetworkSnapshot.Disconnected.Should().Be(new NetworkSnapshot(NetworkKind.Disconnected, null, null, false));
    }
}

public class PowerStatusTests
{
    private static PowerSnapshot Battery(int pct, bool plugged = false, bool charging = false, bool saver = false, int? minutes = null)
        => new(true, pct, plugged, charging, saver, minutes);

    private static string Glyph(int code) => ((char)code).ToString();

    [Theory]
    [InlineData(0, 0xE850)]
    [InlineData(9, 0xE850)]
    [InlineData(10, 0xE851)]
    [InlineData(50, 0xE855)]
    [InlineData(89, 0xE858)]
    [InlineData(90, 0xE859)]
    [InlineData(94, 0xE859)]
    [InlineData(95, 0xE83F)]
    [InlineData(100, 0xE83F)]
    public void Discharging_glyph(int pct, int code) => PowerText.Glyph(Battery(pct)).Should().Be(Glyph(code));

    [Theory]
    [InlineData(0, 0xE85A)]
    [InlineData(10, 0xE85B)]
    [InlineData(79, 0xE861)]
    [InlineData(80, 0xE862)]
    [InlineData(94, 0xE862)]
    [InlineData(95, 0xE83E)]
    [InlineData(100, 0xE83E)]
    public void Plugged_glyph(int pct, int code) => PowerText.Glyph(Battery(pct, plugged: true, charging: true)).Should().Be(Glyph(code));

    [Theory]
    [InlineData(0, 0xE863)]
    [InlineData(55, 0xE868)]
    [InlineData(90, 0xE86C)]
    [InlineData(100, 0xE86C)]
    public void Energy_saver_glyph_wins_over_plugged(int pct, int code)
    {
        PowerText.Glyph(Battery(pct, saver: true)).Should().Be(Glyph(code));
        PowerText.Glyph(Battery(pct, plugged: true, saver: true)).Should().Be(Glyph(code));
    }

    [Fact]
    public void Glyph_clamps_a_wild_percentage()
    {
        PowerText.Glyph(Battery(-5)).Should().Be(Glyph(0xE850));
        PowerText.Glyph(Battery(500)).Should().Be(Glyph(0xE83F));
    }

    [Fact]
    public void Tooltip_texts()
    {
        PowerText.Tooltip(Battery(85), Lang.Es).Should().Be("85 % disponible");
        PowerText.Tooltip(Battery(85), Lang.En).Should().Be("85 % available");
        PowerText.Tooltip(Battery(85, minutes: 200), Lang.Es).Should().Be("85 % disponible\n≈ 3 h 20 min restantes");
        PowerText.Tooltip(Battery(85, minutes: 200), Lang.En).Should().Be("85 % available\n≈ 3 h 20 min remaining");
        PowerText.Tooltip(Battery(85, plugged: true), Lang.Es).Should().Be("85 % disponible (enchufado)");
        PowerText.Tooltip(Battery(85, plugged: true), Lang.En).Should().Be("85 % available (plugged in)");
        PowerText.Tooltip(Battery(40, plugged: true, charging: true), Lang.Es).Should().Be("40 % disponible (enchufado)\nCargando");
        PowerText.Tooltip(Battery(40, plugged: true, charging: true), Lang.En).Should().Be("40 % available (plugged in)\nCharging");
    }

    [Theory]
    [InlineData(200, "3 h 20 min")]
    [InlineData(180, "3 h")]
    [InlineData(45, "45 min")]
    [InlineData(5, "5 min")]
    public void Duration_text(int minutes, string text) => PowerText.Duration(minutes).Should().Be(text);

    [Fact]
    public void Minutes_from_remaining_time_ignores_unknowns()
    {
        PowerSnapshot.MinutesFrom(TimeSpan.Zero).Should().BeNull();
        PowerSnapshot.MinutesFrom(TimeSpan.MaxValue).Should().BeNull();
        PowerSnapshot.MinutesFrom(TimeSpan.FromHours(-1)).Should().BeNull();
        PowerSnapshot.MinutesFrom(TimeSpan.FromMinutes(200)).Should().Be(200);
        PowerSnapshot.MinutesFrom(TimeSpan.FromSeconds(200 * 60 + 40)).Should().Be(201);
    }

    [Fact]
    public void Snapshots_compare_by_value()
    {
        Battery(50, minutes: 100).Should().Be(Battery(50, minutes: 100));
        Battery(50).Should().NotBe(Battery(51));
        Battery(50).Should().NotBe(Battery(50, plugged: true));
        Battery(50).Should().NotBe(Battery(50, charging: true));
        Battery(50).Should().NotBe(Battery(50, saver: true));
        Battery(50, minutes: 100).Should().NotBe(Battery(50, minutes: 99));
        PowerSnapshot.NoBattery.Should().Be(new PowerSnapshot(false, 0, false, false, false, null));
    }
}
