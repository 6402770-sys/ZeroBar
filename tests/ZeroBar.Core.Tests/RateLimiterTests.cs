using FluentAssertions;
using ZeroBar.Core.Shell;

namespace ZeroBar.Core.Tests;

public sealed class RateLimiterTests
{
    [Fact]
    public void Allows_up_to_max_events_inside_the_window_then_refuses()
    {
        var rl = new RateLimiter(10, TimeSpan.FromSeconds(5));
        for (int i = 0; i < 10; i++) rl.TryAcquire(i * 100).Should().BeTrue($"event {i}");
        rl.TryAcquire(1000).Should().BeFalse();
        rl.TryAcquire(4999).Should().BeFalse();
    }

    [Fact]
    public void Old_events_leave_the_window()
    {
        var rl = new RateLimiter(2, TimeSpan.FromSeconds(5));
        rl.TryAcquire(0).Should().BeTrue();
        rl.TryAcquire(1000).Should().BeTrue();
        rl.TryAcquire(2000).Should().BeFalse();
        rl.TryAcquire(5000).Should().BeTrue();   // el de t=0 ya salió
        rl.TryAcquire(5500).Should().BeFalse();  // quedan t=1000 y t=5000
        rl.TryAcquire(6000).Should().BeTrue();
    }

    [Fact]
    public void Refused_events_are_not_counted()
    {
        var rl = new RateLimiter(1, TimeSpan.FromSeconds(1));
        rl.TryAcquire(0).Should().BeTrue();
        for (int t = 100; t < 1000; t += 100) rl.TryAcquire(t).Should().BeFalse();
        rl.TryAcquire(1000).Should().BeTrue();
    }

    [Fact]
    public void Reset_clears_the_history()
    {
        var rl = new RateLimiter(1, TimeSpan.FromSeconds(5));
        rl.TryAcquire(0).Should().BeTrue();
        rl.Reset();
        rl.TryAcquire(1).Should().BeTrue();
    }
}
