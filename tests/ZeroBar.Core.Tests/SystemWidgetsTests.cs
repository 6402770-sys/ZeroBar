using FluentAssertions;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class ByteFormatTests
{
    private const ulong GiB = 1024UL * 1024 * 1024;

    [Theory]
    [InlineData(0UL, "0 B")]
    [InlineData(512UL, "512 B")]
    [InlineData(1536UL, "1,5 KB")]
    [InlineData(5UL * 1024 * 1024, "5 MB")]
    [InlineData(120 * GiB, "120 GB")]
    [InlineData(476 * GiB + GiB * 9 / 10, "476 GB")]        // se trunca como el Explorador
    [InlineData(7 * GiB + GiB / 2, "7,5 GB")]
    [InlineData(1024 * GiB, "1 TB")]
    public void Size_uses_binary_units_and_spanish_decimals(ulong bytes, string expected)
        => ByteFormat.Size(bytes, Lang.Es).Should().Be(expected);

    [Fact]
    public void Size_uses_the_english_separator()
        => ByteFormat.Size(7 * GiB + GiB / 2, Lang.En).Should().Be("7.5 GB");

    [Fact]
    public void Gb_pair_has_one_fixed_decimal()
    {
        ByteFormat.GbPair(3 * GiB + GiB / 10, 8 * GiB, Lang.Es).Should().Be("3,1 / 8,0 GB");
        ByteFormat.GbPair(GiB, 8 * GiB, Lang.En).Should().Be("1.0 / 8.0 GB");
    }

    [Theory]
    [InlineData(0.0, "0 B/s")]
    [InlineData(512.0, "512 B/s")]
    [InlineData(999.0, "999 B/s")]
    [InlineData(999.6, "1,0 KB/s")]               // el redondeo alcanza 1000: pasa de unidad
    [InlineData(1000.0, "1,0 KB/s")]
    [InlineData(12_300.0, "12,3 KB/s")]
    [InlineData(99_949.0, "99,9 KB/s")]
    [InlineData(99_960.0, "100 KB/s")]
    [InlineData(123_456.0, "123 KB/s")]
    [InlineData(999_600.0, "1,0 MB/s")]
    [InlineData(1_200_000.0, "1,2 MB/s")]
    [InlineData(2_500_000_000.0, "2,5 GB/s")]
    [InlineData(-5.0, "0 B/s")]
    [InlineData(double.NaN, "0 B/s")]
    public void Rate_switches_unit_at_1000_with_at_most_four_digits(double bps, string expected)
        => ByteFormat.Rate(bps, Lang.Es).Should().Be(expected);

    [Fact]
    public void Rate_never_exceeds_four_characters_before_the_unit()
    {
        for (double v = 0; v < 5e11; v = v * 1.37 + 7)
        {
            string text = ByteFormat.Rate(v, Lang.Es);
            text[..text.IndexOf(' ')].Length.Should().BeLessOrEqualTo(4, text);
        }
    }

    [Theory]
    [InlineData(0UL, "")]
    [InlineData(ulong.MaxValue, "")]
    [InlineData(100_000_000UL, "100 Mbps")]
    [InlineData(866_700_000UL, "866,7 Mbps")]
    [InlineData(1_000_000_000UL, "1 Gbps")]
    [InlineData(2_500_000_000UL, "2,5 Gbps")]
    public void Link_speed(ulong bps, string expected) => ByteFormat.LinkSpeed(bps, Lang.Es).Should().Be(expected);
}

public class DiskTextTests
{
    private const ulong GiB = 1024UL * 1024 * 1024;
    private static readonly DiskInfo C = new("C:", null, 476 * GiB, 120 * GiB);
    private static readonly DiskInfo D = new("D:", "Datos", 1000 * GiB, 50 * GiB);

    [Fact]
    public void Percent_and_texts()
    {
        DiskText.UsedPercent(C).Should().Be(75);
        DiskText.Name(C, Lang.Es).Should().Be("Disco local (C:)");
        DiskText.Name(C, Lang.En).Should().Be("Local disk (C:)");
        DiskText.Name(D, Lang.Es).Should().Be("Datos (D:)");
        DiskText.Detail(C, Lang.Es).Should().Be("120 GB libres de 476 GB");
        DiskText.Detail(C, Lang.En).Should().Be("120 GB free of 476 GB");
        DiskText.Tooltip(C, Lang.Es).Should().Be("Disco local (C:) · 120 GB libres de 476 GB");
        DiskText.Cell(C, "C:").Should().Be(("C:", "75 %"));
    }

    [Fact]
    public void Critical_from_ninety_percent()
    {
        DiskText.IsCritical(C).Should().BeFalse();
        DiskText.IsCritical(D).Should().BeTrue();
        DiskText.IsCritical(new DiskInfo("E:", null, 100, 10)).Should().BeTrue();   // 90 %
        DiskText.IsCritical(new DiskInfo("E:", null, 100, 11)).Should().BeFalse();  // 89 %
    }

    [Fact]
    public void Empty_or_odd_sizes_do_not_throw()
    {
        DiskText.UsedPercent(new DiskInfo("C:", null, 0, 0)).Should().Be(0);
        DiskText.UsedPercent(new DiskInfo("C:", null, 100, 500)).Should().Be(0); // libre mayor que total
    }

    [Fact]
    public void Missing_drive_shows_a_dash()
        => DiskText.Cell(null, "Z:").Should().Be(("Z:", "—"));

    [Theory]
    [InlineData("c", "C:")]
    [InlineData("D:", "D:")]
    [InlineData(" e:\\ ", "E:")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("system", null)]
    [InlineData("1:", null)]
    [InlineData("CC:", null)]
    public void Normalize_drive(string? text, string? expected) => DiskText.NormalizeDrive(text).Should().Be(expected);

    [Fact]
    public void Pick_uses_the_configured_drive_or_the_system_one()
    {
        var disks = new[] { C, D };
        DiskText.Pick(disks, null, "C:").Should().BeSameAs(C);
        DiskText.Pick(disks, "d:", "C:").Should().BeSameAs(D);
        DiskText.Pick(disks, "Z:", "C:").Should().BeNull();
        DiskText.Pick(disks, "garbage", "D:").Should().BeSameAs(D);
        DiskText.SystemDrive(null).Should().Be("C:");
        DiskText.SystemDrive("d:").Should().Be("D:");
    }

    [Fact]
    public void Drive_option_parsing()
    {
        WidgetInstance With(string value) => new() { Id = "x", Type = WidgetTypes.Disk, Settings = new Dictionary<string, string> { [WidgetOptions.DriveKey] = value } };
        WidgetOptions.DiskDrive(new WidgetInstance { Id = "x", Type = WidgetTypes.Disk }).Should().BeNull();
        WidgetOptions.DiskDrive(With("system")).Should().BeNull();
        WidgetOptions.DiskDrive(With("nonsense")).Should().BeNull();
        WidgetOptions.DiskDrive(With("D:")).Should().Be("D:");
        WidgetOptions.DiskDrive(With("d")).Should().Be("D:");
        WidgetOptions.DriveValue(null).Should().Be("system");
        WidgetOptions.DriveValue("e:").Should().Be("E:");
        WidgetOptions.DiskDrive(With(WidgetOptions.DriveValue("E:"))).Should().Be("E:");
    }
}

public class GpuUsageTests
{
    private const string A = "luid_0x00000000_0x0000d2b5", B = "luid_0x00000000_0x0000e111";

    [Fact]
    public void Sums_instances_per_engine_type_then_takes_the_max_across_types()
    {
        GpuEngineSample[] samples =
        [
            new(A, "3D", 20), new(A, "3D", 15.4), new(A, "Copy", 30), new(A, "VideoDecode", 10),
        ];
        GpuUsage.PerAdapter(samples)[A].Should().Be(35);
    }

    [Fact]
    public void Clamps_and_ignores_bad_values()
    {
        GpuUsage.PerAdapter([new(A, "3D", 80), new(A, "3D", 70)])[A].Should().Be(100);
        GpuUsage.PerAdapter([new(A, "3D", double.NaN), new(A, "3D", -5), new(A, "Copy", 4.4)])[A].Should().Be(4);
        GpuUsage.PerAdapter([]).Should().BeEmpty();
    }

    [Fact]
    public void Engine_type_names_are_case_insensitive()
        => GpuUsage.PerAdapter([new(A, "3D", 10), new(A, "3d", 10)])[A].Should().Be(20);

    [Fact]
    public void Busiest_adapter_wins_and_ties_are_deterministic()
    {
        GpuUsage.Busiest([new(A, "3D", 10), new(B, "3D", 60)]).Should().Be((B, 60));
        GpuUsage.Busiest([new(B, "3D", 10), new(A, "3D", 10)]).Should().Be((A, 10));
        GpuUsage.Busiest([]).Should().BeNull();
    }

    [Fact]
    public void Parses_instance_names()
    {
        const string engine = "pid_1234_luid_0x00000000_0x0000D2B5_phys_0_eng_3_engtype_3D";
        GpuUsage.AdapterKey(engine).Should().Be(A);
        GpuUsage.EngineType(engine).Should().Be("3D");
        GpuUsage.AdapterKey("luid_0x00000000_0x0000D2B5_phys_0").Should().Be(A);
        GpuUsage.EngineType("pid_1_luid_0x0_0x1_phys_0_eng_9_engtype_Video Decode").Should().Be("Video Decode");
        GpuUsage.AdapterKey("_Total").Should().BeNull();
        GpuUsage.EngineType("luid_0x0_0x1_phys_0").Should().BeNull();
    }

    [Fact]
    public void Dedicated_memory_is_summed_for_one_adapter()
        => GpuUsage.DedicatedUsed([new(A, 100), new(A, 50), new(B, 999), new(A, double.NaN)], A).Should().Be(150UL);

    [Fact]
    public void Temperature_only_when_plausible()
    {
        GpuText.Temperature(0).Should().BeNull();
        GpuText.Temperature(545).Should().Be(55);
        GpuText.Temperature(65535).Should().BeNull();
    }

    [Fact]
    public void Texts()
    {
        const ulong gib = 1024UL * 1024 * 1024;
        GpuText.Value(null).Should().Be("—");
        GpuText.Value(45).Should().Be("45 %");
        var s = new GpuSnapshot("NVIDIA GeForce", 45, 3 * gib + gib / 10, 8 * gib, 61);
        GpuText.VramFraction(s).Should().BeApproximately(0.39, 0.01);
        GpuText.Vram(s, Lang.Es).Should().Be("3,1 / 8,0 GB");
        GpuText.Tooltip(s, Lang.Es).Should().Be("NVIDIA GeForce\nGPU: 45 %\nMemoria dedicada: 3,1 / 8,0 GB\nTemperatura: 61 °C");
        GpuText.Tooltip(GpuSnapshot.Empty, Lang.En).Should().Be("GPU: —");
        GpuText.VramFraction(GpuSnapshot.Empty).Should().Be(0);
    }
}

public class TrafficTests
{
    [Fact]
    public void Rate_from_two_snapshots()
    {
        var r = TrafficMath.Rate(new(1, 1000, 500), new(1, 3000, 700), 2);
        r.DownBps.Should().Be(1000);
        r.UpBps.Should().Be(100);
    }

    [Fact]
    public void Reset_or_zero_elapsed_gives_zero()
    {
        TrafficMath.Rate(new(1, 5000, 5000), new(1, 100, 6000), 1).Should().Be(new TrafficRate(0, 1000));
        TrafficMath.Rate(new(1, 0, 0), new(1, 10, 10), 0).Should().Be(default(TrafficRate));
        TrafficMath.Rate(new(1, 0, 0), new(1, 10, 10), -1).Should().Be(default(TrafficRate));
    }

    [Fact]
    public void Meter_first_reading_only_sets_the_baseline()
    {
        var meter = new TrafficMeter();
        TrafficSample first = meter.Update([new(1, 5000, 100)], 2);
        first.HasRate.Should().BeFalse();
        first.TotalIn.Should().Be(0);
        TrafficSample second = meter.Update([new(1, 7000, 300)], 2);
        second.HasRate.Should().BeTrue();
        second.Rate.Should().Be(new TrafficRate(1000, 100));
        second.TotalIn.Should().Be(2000);
        second.TotalOut.Should().Be(200);
    }

    [Fact]
    public void Meter_does_not_jump_when_an_interface_appears_or_disappears()
    {
        var meter = new TrafficMeter();
        meter.Update([new(1, 1000, 0)], 2);
        TrafficSample withNew = meter.Update([new(1, 2000, 0), new(2, 9_000_000_000, 0)], 1);   // la 2 recién aparece: solo fija su base
        withNew.Rate.DownBps.Should().Be(1000);
        TrafficSample gone = meter.Update([new(2, 9_000_000_500, 0)], 1);                         // la 1 desaparece: sin salto negativo
        gone.Rate.DownBps.Should().Be(500);
        gone.TotalIn.Should().Be(1500);
    }

    [Fact]
    public void Meter_ignores_counter_resets_and_zero_elapsed()
    {
        var meter = new TrafficMeter();
        meter.Update([new(1, 5000, 5000)], 1);
        TrafficSample reset = meter.Update([new(1, 100, 100)], 1);
        reset.Rate.Should().Be(default(TrafficRate));
        reset.TotalIn.Should().Be(0);
        TrafficSample zero = meter.Update([new(1, 600, 600)], 0);
        zero.HasRate.Should().BeFalse();
        zero.TotalIn.Should().Be(500);
    }

    [Fact]
    public void Texts()
    {
        var rate = new TrafficRate(1_200_000, 40_000);
        TrafficText.Down(rate, Lang.Es).Should().Be("↓ 1,2 MB/s");
        TrafficText.Up(rate, Lang.Es).Should().Be("↑ 40,0 KB/s");
        TrafficText.OneLine(rate, Lang.En).Should().Be("↓ 1.2 MB/s  ↑ 40.0 KB/s");
        TrafficText.Down(null, Lang.Es).Should().Be("↓ —");
        TrafficText.Tooltip(new TrafficSample(default, true, 5UL * 1024 * 1024, 2048), Lang.Es)
            .Should().Be("Recibido en esta sesión: 5 MB\nEnviado en esta sesión: 2 KB");
        TrafficText.Link(new NetAdapterInfo("Ethernet", 1_000_000_000), Lang.Es).Should().Be("1 Gbps");
    }
}
