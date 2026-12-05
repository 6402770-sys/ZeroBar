using FluentAssertions;
using ZeroBar.Core.Shell;

namespace ZeroBar.Core.Tests;

public sealed class SafeStepsTests
{
    [Fact]
    public void All_steps_run_in_order_and_none_fail()
    {
        var order = new List<string>();
        var failed = SafeSteps.Run([("a", () => order.Add("a")), ("b", () => order.Add("b")), ("c", () => order.Add("c"))]);
        order.Should().Equal("a", "b", "c");
        failed.Should().BeEmpty();
    }

    [Fact]
    public void A_failing_step_does_not_stop_the_next_ones()
    {
        var order = new List<string>();
        var boom = new InvalidOperationException("boom");
        var failed = SafeSteps.Run(
        [
            ("a", () => order.Add("a")),
            ("b", () => throw boom),
            ("c", () => order.Add("c")),
            ("d", () => throw new IOException("x")),
        ]);
        order.Should().Equal("a", "c");
        failed.Select(f => f.Name).Should().Equal("b", "d");
        failed[0].Error.Should().BeSameAs(boom);
    }

    [Fact]
    public void Failures_are_reported_to_the_callback_and_a_throwing_callback_is_ignored()
    {
        var seen = new List<string>();
        var failed = SafeSteps.Run(
            [("a", () => throw new Exception("1")), ("b", () => throw new Exception("2"))],
            f =>
            {
                seen.Add(f.Name);
                throw new Exception("callback");
            });
        seen.Should().Equal("a", "b");
        failed.Should().HaveCount(2);
    }

    [Fact]
    public void Empty_list_is_fine() => SafeSteps.Run([]).Should().BeEmpty();
}
