using FluentAssertions;
using ZeroBar.Core.Shell;

namespace ZeroBar.Core.Tests;

public sealed class RehideThrottleTests
{
    private static readonly RehideDecision Rehide = new(RehideKind.Rehide);
    private static readonly RehideDecision Ignore = new(RehideKind.Ignore);

    /// <summary>Un throttle ya fuera de la gracia (enganchado en t=0, se usa desde t=5000).</summary>
    private static RehideThrottle AfterGrace()
    {
        var t = new RehideThrottle();
        t.Attached(0);
        return t;
    }

    /// <summary>Consume los 10 re-ocultados permitidos a partir de <paramref name="start"/> (cada 10 ms).</summary>
    private static void Exhaust(RehideThrottle t, long start)
    {
        for (int i = 0; i < 10; i++) t.OnShow(start + i * 10).Should().Be(Rehide, $"show {i}");
    }

    [Fact]
    public void Grace_period_rehides_without_counting()
    {
        var t = new RehideThrottle();
        t.Attached(1000);
        for (int i = 0; i < 50; i++) t.OnShow(1000 + i * 10).Should().Be(Rehide, $"show {i}");
        // pasada la gracia, el límite empieza de cero
        Exhaust(t, 6000);
        t.OnShow(6200).Kind.Should().Be(RehideKind.Pause);
    }

    [Fact]
    public void Eleventh_show_in_the_window_pauses_two_seconds()
    {
        var t = AfterGrace();
        Exhaust(t, 5000);
        t.OnShow(5200).Should().Be(new RehideDecision(RehideKind.Pause, 2000));
        t.IsPaused(5200).Should().BeTrue();
    }

    [Fact]
    public void Shows_during_a_pause_are_ignored()
    {
        var t = AfterGrace();
        Exhaust(t, 5000);
        t.OnShow(5200).Kind.Should().Be(RehideKind.Pause);
        t.OnShow(5300).Should().Be(Ignore);
        t.OnShow(7199).Should().Be(Ignore);
    }

    [Fact]
    public void Resume_starts_counting_from_zero_again()
    {
        var t = AfterGrace();
        Exhaust(t, 5000);
        t.OnShow(5200).Kind.Should().Be(RehideKind.Pause);
        t.Resume(7200);
        t.IsPaused(7200).Should().BeFalse();
        Exhaust(t, 7200);
        t.OnShow(7400).Kind.Should().Be(RehideKind.Pause);
    }

    [Fact]
    public void Consecutive_pauses_climb_the_ladder_and_cap_at_thirty_seconds()
    {
        var t = AfterGrace();
        long now = 5000;
        long[] expected = [2000, 5000, 15000, 30000, 30000, 30000];
        foreach (long ms in expected)
        {
            Exhaust(t, now);
            now += 200;
            t.OnShow(now).Should().Be(new RehideDecision(RehideKind.Pause, ms));
            now += ms;
            t.Resume(now);
        }
    }

    [Fact]
    public void Calm_for_more_than_sixty_seconds_resets_the_ladder()
    {
        var t = AfterGrace();
        long now = 5000;
        foreach (long ms in new long[] { 2000, 5000 })
        {
            Exhaust(t, now);
            now += 200;
            t.OnShow(now).Should().Be(new RehideDecision(RehideKind.Pause, ms));
            now += ms;
            t.Resume(now);
        }

        now += 61_000; // calma
        Exhaust(t, now);
        t.OnShow(now + 200).Should().Be(new RehideDecision(RehideKind.Pause, 2000));
    }

    [Fact]
    public void Less_than_sixty_seconds_of_calm_keeps_climbing()
    {
        var t = AfterGrace();
        Exhaust(t, 5000);
        t.OnShow(5200).Should().Be(new RehideDecision(RehideKind.Pause, 2000));
        t.Resume(7200);
        Exhaust(t, 40_000);
        t.OnShow(40_200).Should().Be(new RehideDecision(RehideKind.Pause, 5000));
    }

    [Fact]
    public void Attached_resets_everything()
    {
        var t = AfterGrace();
        Exhaust(t, 5000);
        t.OnShow(5200).Kind.Should().Be(RehideKind.Pause);

        t.Attached(5300);

        t.IsPaused(5300).Should().BeFalse();
        // gracia nueva: no cuenta
        for (int i = 0; i < 20; i++) t.OnShow(5300 + i * 10).Should().Be(Rehide);
        // y la escalera volvió al primer escalón
        Exhaust(t, 10_400);
        t.OnShow(10_600).Should().Be(new RehideDecision(RehideKind.Pause, 2000));
    }

    [Fact]
    public void Old_rehides_leave_the_window_so_a_slow_trickle_never_pauses()
    {
        var t = AfterGrace();
        for (int i = 0; i < 100; i++) t.OnShow(5000 + i * 1000L).Should().Be(Rehide, $"show {i}");
    }
}
