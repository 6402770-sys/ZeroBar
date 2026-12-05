using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class SurfaceTransitionsTests
{
    private static BarSurface S(BarZone? zone, int x, int w, int y = 8, int h = 44, int r = 12) => new(zone, new PixelRect(x, y, w, h), r);

    [Theory]
    [InlineData(true, true, 150)]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    [InlineData(false, false, 0)]
    public void Duration_needs_both_switches(bool setting, bool system, int expected)
        => Assert.Equal(expected, SurfaceTransitions.DurationMs(setting, system));

    [Fact]
    public void First_layout_snaps_everything()
    {
        var diff = SurfaceTransitions.Diff([], [S(BarZone.Left, 8, 100)], animate: false);
        var c = Assert.Single(diff);
        Assert.Equal(SurfaceChangeKind.Snap, c.Kind);
        Assert.Null(c.From);
    }

    [Fact]
    public void Width_change_resizes_when_animating()
    {
        var diff = SurfaceTransitions.Diff([S(BarZone.Center, 300, 200)], [S(BarZone.Center, 280, 240)], animate: true);
        var c = Assert.Single(diff);
        Assert.Equal(SurfaceChangeKind.Resize, c.Kind);
        Assert.Equal(200, c.From!.Rect.Width);
        Assert.Equal(240, c.To!.Rect.Width);
    }

    [Fact]
    public void Same_surface_is_none()
    {
        var diff = SurfaceTransitions.Diff([S(null, 300, 200)], [S(null, 300, 200)], animate: true);
        Assert.Equal(SurfaceChangeKind.None, Assert.Single(diff).Kind);
    }

    [Fact]
    public void Width_change_snaps_when_not_animating()
    {
        var diff = SurfaceTransitions.Diff([S(null, 300, 200)], [S(null, 280, 240)], animate: false);
        Assert.Equal(SurfaceChangeKind.Snap, Assert.Single(diff).Kind);
    }

    [Fact]
    public void Only_radius_change_snaps_even_when_animating()
    {
        var diff = SurfaceTransitions.Diff([S(null, 300, 200, r: 12)], [S(null, 300, 200, r: 8)], animate: true);
        Assert.Equal(SurfaceChangeKind.Snap, Assert.Single(diff).Kind);
    }

    [Fact]
    public void Height_change_snaps_even_when_animating()
    {
        var diff = SurfaceTransitions.Diff([S(null, 300, 200, h: 44)], [S(null, 280, 240, h: 52)], animate: true);
        Assert.Equal(SurfaceChangeKind.Snap, Assert.Single(diff).Kind);
    }

    [Fact]
    public void New_and_gone_islands_appear_and_disappear_when_animating()
    {
        var prev = new[] { S(BarZone.Left, 8, 100), S(BarZone.Center, 300, 200) };
        var next = new[] { S(BarZone.Left, 8, 100), S(BarZone.Right, 900, 150) };
        var diff = SurfaceTransitions.Diff(prev, next, animate: true);

        Assert.Collection(diff,
            c => { Assert.Equal(BarZone.Left, c.Zone); Assert.Equal(SurfaceChangeKind.None, c.Kind); },
            c => { Assert.Equal(BarZone.Right, c.Zone); Assert.Equal(SurfaceChangeKind.Appear, c.Kind); Assert.Null(c.From); },
            c => { Assert.Equal(BarZone.Center, c.Zone); Assert.Equal(SurfaceChangeKind.Disappear, c.Kind); Assert.Null(c.To); });
    }

    [Fact]
    public void New_and_gone_islands_snap_when_not_animating()
    {
        var diff = SurfaceTransitions.Diff([S(BarZone.Center, 300, 200)], [S(BarZone.Right, 900, 150)], animate: false);
        Assert.All(diff, c => Assert.Equal(SurfaceChangeKind.Snap, c.Kind));
        Assert.Equal(2, diff.Count);
    }

    [Fact]
    public void Mode_change_between_single_and_islands_is_a_snap_swap()
    {
        var diff = SurfaceTransitions.Diff([S(null, 8, 1000)], [S(BarZone.Left, 8, 100), S(BarZone.Right, 900, 100)], animate: false);
        Assert.Equal(3, diff.Count);
        Assert.All(diff, c => Assert.Equal(SurfaceChangeKind.Snap, c.Kind));
        Assert.Contains(diff, c => c.Zone is null && c.To is null);
    }
}
