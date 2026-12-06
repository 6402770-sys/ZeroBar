using FluentAssertions;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Core.Tests;

public sealed class StallTrackerTests
{
    [Fact]
    public void Reports_a_task_that_reaches_the_threshold()
    {
        var t = new StallTracker(200);
        var op = new object();
        t.Begin(op, 1000);
        t.End(op, 1250).Should().Be(250);
        t.Depth.Should().Be(0);
    }

    [Fact]
    public void Ignores_a_fast_task()
    {
        var t = new StallTracker(200);
        var op = new object();
        t.Begin(op, 1000);
        t.End(op, 1199).Should().BeNull();
    }

    [Fact]
    public void A_task_that_runs_others_inside_pumped_and_is_not_reported()
    {
        var t = new StallTracker(200);
        object outer = new(), inner = new();
        t.Begin(outer, 0);
        t.Begin(inner, 10);
        t.End(inner, 20).Should().BeNull();
        t.End(outer, 5000).Should().BeNull();
    }

    [Fact]
    public void A_slow_nested_task_is_reported_but_not_its_container()
    {
        var t = new StallTracker(200);
        object outer = new(), inner = new();
        t.Begin(outer, 0);
        t.Begin(inner, 10);
        t.End(inner, 400).Should().Be(390);
        t.End(outer, 410).Should().BeNull();
    }

    [Fact]
    public void Ending_a_task_that_never_started_does_nothing()
    {
        var t = new StallTracker(200);
        var running = new object();
        t.Begin(running, 0);
        t.End(new object(), 500).Should().BeNull(); // abortada antes de correr
        t.Depth.Should().Be(1);
        t.End(running, 300).Should().Be(300);
    }

    [Fact]
    public void Tasks_left_open_above_the_one_that_ends_are_dropped()
    {
        var t = new StallTracker(200);
        object outer = new(), lost = new();
        t.Begin(outer, 0);
        t.Begin(lost, 10); // nunca avisa que terminó (excepción)
        t.End(outer, 50).Should().BeNull();
        t.Depth.Should().Be(0);
    }

    [Fact]
    public void Open_tasks_are_capped()
    {
        var t = new StallTracker(200);
        for (int i = 0; i < StallTracker.MaxDepth + 10; i++) t.Begin(new object(), i);
        t.Depth.Should().BeLessThanOrEqualTo(StallTracker.MaxDepth);
    }
}

public sealed class BurstDetectorTests
{
    [Fact]
    public void Reports_once_when_more_than_max_events_fall_inside_the_window()
    {
        var b = new BurstDetector(3, TimeSpan.FromSeconds(2));
        b.Record(0).Should().BeFalse();
        b.Record(100).Should().BeFalse();
        b.Record(200).Should().BeFalse();
        b.Record(300).Should().BeTrue();
        b.Record(400).Should().BeFalse();
        b.Record(500).Should().BeFalse();
    }

    [Fact]
    public void Spread_out_events_are_not_a_burst()
    {
        var b = new BurstDetector(3, TimeSpan.FromSeconds(2));
        for (int i = 0; i < 20; i++) b.Record(i * 1000L).Should().BeFalse($"event {i}");
    }

    [Fact]
    public void Rearms_only_after_a_quiet_window()
    {
        var b = new BurstDetector(2, TimeSpan.FromSeconds(1));
        b.Record(0);
        b.Record(10);
        b.Record(20).Should().BeTrue();
        // La pelea sigue sin calma de 1 s: no se vuelve a avisar.
        for (long now = 500; now <= 5000; now += 500) b.Record(now).Should().BeFalse($"t={now}");
        // Calma de 1 s y otra ráfaga: se avisa de nuevo.
        b.Record(6000).Should().BeFalse();
        b.Record(6010).Should().BeFalse();
        b.Record(6020).Should().BeTrue();
    }
}
