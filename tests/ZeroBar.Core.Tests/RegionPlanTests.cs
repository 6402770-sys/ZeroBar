using ZeroBar.Core.Geometry;

namespace ZeroBar.Core.Tests;

public class RegionPlanTests
{
    private static HitRegion R(int x, int w) => new(new PixelRect(x, 0, w, 44), 13);

    [Fact]
    public void Not_animated_applies_the_new_region_only()
    {
        var plan = RegionPlan.Create([R(0, 100)], [R(0, 50)], animated: false);
        Assert.Equal([R(0, 50)], plan.Start);
        Assert.Null(plan.End);
    }

    [Fact]
    public void Animated_shrink_starts_with_the_union_and_ends_with_the_new_region()
    {
        var plan = RegionPlan.Create([R(100, 200)], [R(150, 100)], animated: true);
        Assert.Equal([R(100, 200), R(150, 100)], plan.Start);
        Assert.Equal([R(150, 100)], plan.End);
    }

    [Fact]
    public void Animated_grow_starts_with_old_and_new_and_ends_with_the_new_region()
    {
        var plan = RegionPlan.Create([R(150, 100)], [R(100, 200)], animated: true);
        Assert.Equal([R(150, 100), R(100, 200)], plan.Start);
        Assert.Equal([R(100, 200)], plan.End);
    }

    [Fact]
    public void Animated_but_identical_needs_no_second_step()
    {
        var plan = RegionPlan.Create([R(0, 100), R(200, 50)], [R(200, 50), R(0, 100)], animated: true);
        Assert.Equal([R(200, 50), R(0, 100)], plan.Start);
        Assert.Null(plan.End);
    }

    [Fact]
    public void Animated_appear_of_a_new_island_applies_the_union_then_the_new_set()
    {
        var plan = RegionPlan.Create([R(0, 100)], [R(0, 100), R(300, 80)], animated: true);
        // la unión es exactamente la nueva: un solo paso
        Assert.Equal([R(0, 100), R(300, 80)], plan.Start);
        Assert.Null(plan.End);
    }

    [Fact]
    public void Animated_disappear_of_an_island_keeps_it_until_the_end()
    {
        var plan = RegionPlan.Create([R(0, 100), R(300, 80)], [R(0, 100)], animated: true);
        Assert.Equal([R(0, 100), R(300, 80)], plan.Start);
        Assert.Equal([R(0, 100)], plan.End);
    }

    [Fact]
    public void Interrupted_animation_unions_the_still_applied_region_with_the_next_one()
    {
        // La región aplicada todavía es la unión del primer cambio (end pendiente): el segundo la incluye.
        var first = RegionPlan.Create([R(100, 200)], [R(150, 100)], animated: true);
        var second = RegionPlan.Create(first.Start, [R(120, 150)], animated: true);
        Assert.Equal([R(100, 200), R(150, 100), R(120, 150)], second.Start);
        Assert.Equal([R(120, 150)], second.End);
    }

    [Fact]
    public void Empty_regions_are_fine()
    {
        var plan = RegionPlan.Create([], [], animated: true);
        Assert.Empty(plan.Start);
        Assert.Null(plan.End);
    }
}
