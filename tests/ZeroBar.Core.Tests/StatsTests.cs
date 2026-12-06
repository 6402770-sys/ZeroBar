using FluentAssertions;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class CpuUsageTests
{
    [Fact]
    public void Fully_idle_is_zero()
        => CpuUsage.FromTimes(new(0, 0, 0), new(100, 100, 0)).Should().Be(0);

    [Fact]
    public void Kernel_includes_idle_so_half_idle_is_fifty()
        => CpuUsage.FromTimes(new(0, 0, 0), new(50, 80, 20)).Should().Be(50);

    [Fact]
    public void No_idle_is_one_hundred()
        => CpuUsage.FromTimes(new(10, 10, 10), new(10, 60, 60)).Should().Be(100);

    [Fact]
    public void Zero_delta_is_zero()
        => CpuUsage.FromTimes(new(5, 9, 3), new(5, 9, 3)).Should().Be(0);

    [Fact]
    public void Rounds_to_nearest_integer()
        => CpuUsage.FromTimes(new(0, 0, 0), new(875, 1000, 0)).Should().Be(13); // 12,5 -> 13

    [Fact]
    public void Idle_larger_than_total_is_clamped_to_zero()
        => CpuUsage.FromTimes(new(0, 0, 0), new(200, 100, 0)).Should().Be(0);

    [Fact]
    public void Counters_going_backwards_give_zero()
        => CpuUsage.FromTimes(new(100, 100, 100), new(50, 50, 50)).Should().Be(0);
}

public class StatsTextTests
{
    private const ulong Gb = 1024UL * 1024 * 1024;

    private static StatsSnapshot Sample => new(12, 48, 7 * Gb + Gb * 4 / 5, 16 * Gb); // 7,8 GB

    [Fact]
    public void Percent_uses_a_space_and_clamps()
    {
        StatsText.Percent(7).Should().Be("7 %");
        StatsText.Percent(150).Should().Be("100 %");
        StatsText.Percent(-3).Should().Be("0 %");
        StatsText.WorstCase.Should().Be("100 %");
    }

    [Fact]
    public void Tooltip_in_spanish_uses_comma_decimals()
        => StatsText.Tooltip(Sample, Lang.Es).Should().Be("CPU: 12 %\nMemoria: 7,8 de 16 GB (48 %)");

    [Fact]
    public void Tooltip_in_english_uses_point_decimals()
        => StatsText.Tooltip(Sample, Lang.En).Should().Be("CPU: 12%\nMemory: 7.8 of 16 GB (48%)");
}
