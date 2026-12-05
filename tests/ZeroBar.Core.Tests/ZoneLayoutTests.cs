using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class ZoneLayoutTests
{
    private static IEnumerable<string> Types(IReadOnlyList<WidgetInstance> zone) => zone.Select(w => w.Type);

    [Fact]
    public void Default_layout_matches_spec()
    {
        var z = ZoneLayout.CreateDefault();
        z.Left.Should().BeEmpty();
        Types(z.Center).Should().Equal("start", "tasks");
        Types(z.Right).Should().Equal("tray", "media", "network", "volume", "battery", "clock");
    }

    [Fact]
    public void Normalize_drops_unknown_and_repeated_types_and_fixes_ids()
    {
        var z = new ZoneSettings
        {
            Left = [new() { Id = "a", Type = "clock" }, new() { Id = "b", Type = "CLOCK" }, new() { Id = "c", Type = "weather" }],
            Center = [new() { Id = "a", Type = "tasks" }, new() { Id = "", Type = "separator" }, new() { Id = "s", Type = "separator" }],
            Right = null!,
        };

        var n = ZoneLayout.Normalize(z);

        Types(n.Left).Should().Equal("clock");
        Types(n.Center).Should().Equal("tasks", "separator", "separator");
        n.Right.Should().BeEmpty();
        var ids = n.Left.Concat(n.Center).Select(w => w.Id).ToList();
        ids.Should().OnlyHaveUniqueItems().And.NotContain("");
        ids.Should().Contain("a").And.Contain("s");
    }

    [Fact]
    public void Normalize_null_gives_default() =>
        Types(ZoneLayout.Normalize(null).Center).Should().Equal("start", "tasks");

    [Fact]
    public void Add_enforces_one_per_zone_except_spacers_and_separators()
    {
        var z = ZoneLayout.CreateDefault();

        ZoneLayout.Add(z, BarZone.Right, "clock").Should().BeSameAs(z);
        ZoneLayout.Add(z, BarZone.Right, "unknown").Should().BeSameAs(z);

        var withClock = ZoneLayout.Add(z, BarZone.Left, "clock", index: 0);
        Types(withClock.Left).Should().Equal("clock");
        withClock.Left[0].Id.Should().Be("clock-2", "el id 'clock' ya existe en la zona derecha");

        var twoSeparators = ZoneLayout.Add(ZoneLayout.Add(z, BarZone.Center, "separator", 1), BarZone.Center, "separator");
        Types(twoSeparators.Center).Should().Equal("start", "separator", "tasks", "separator");
        twoSeparators.Center.Select(w => w.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Move_reorders_and_changes_zone_but_respects_the_rule()
    {
        var z = ZoneLayout.CreateDefault();

        Types(ZoneLayout.Move(z, "clock", BarZone.Right, 0).Right).Should().Equal("clock", "tray", "media", "network", "volume", "battery");

        var moved = ZoneLayout.Move(z, "start", BarZone.Left, 0);
        Types(moved.Left).Should().Equal("start");
        Types(moved.Center).Should().Equal("tasks");

        var withClockLeft = ZoneLayout.Add(z, BarZone.Left, "clock");
        ZoneLayout.Move(withClockLeft, "clock", BarZone.Left, 0).Should().BeSameAs(withClockLeft);
        ZoneLayout.Move(z, "missing", BarZone.Left, 0).Should().BeSameAs(z);
    }

    [Fact]
    public void Remove_takes_the_widget_out_of_its_zone()
    {
        var z = ZoneLayout.Remove(ZoneLayout.CreateDefault(), "media");
        Types(z.Right).Should().NotContain("media");
        Types(z.Center).Should().Equal("start", "tasks");
    }

    private static readonly TasksMeasure Tasks = new(Count: 10, LabeledWidth: 1200, IconCell: 40, OverflowButton: 24);

    [Theory]
    [InlineData(2000, TasksDisplay.Labeled, 10, 1200)]
    [InlineData(1200, TasksDisplay.Labeled, 10, 1200)]
    [InlineData(500, TasksDisplay.IconsOnly, 10, 400)]
    [InlineData(400, TasksDisplay.IconsOnly, 10, 400)]
    [InlineData(399, TasksDisplay.Overflow, 9, 384)]
    [InlineData(200, TasksDisplay.Overflow, 4, 184)]
    [InlineData(10, TasksDisplay.Overflow, 0, 24)]
    public void Tasks_compress_to_icons_then_overflow(double available, TasksDisplay display, int visible, double width) =>
        ZoneLayout.FitTasks(Tasks, available).Should().Be(new TasksFit(display, visible, width));

    [Fact]
    public void Tasks_that_do_not_fit_in_the_bar_overflow_and_the_layout_is_not_clipped()
    {
        var input = new BarGeometryInput(new PixelRect(0, 0, 1280, 720), 1.0,
            new AppearanceSettings { Mode = BarMode.Islands }, new ZoneWidths(0, 0, 300));
        var many = new TasksMeasure(40, 40 * 40, 40, 24);

        var (fit, ready) = ZoneLayout.FitTasks(input, BarZone.Center, restOfZone: 40, many);

        fit.Display.Should().Be(TasksDisplay.Overflow);
        fit.VisibleCount.Should().BeInRange(1, 39);
        ready.Content.Center.Should().Be(40 + fit.Width);
        var layout = BarGeometry.Compute(ready);
        layout.Slots.Single(s => s.Zone == BarZone.Center).Rect.Width.Should().Be((int)ready.Content.Center, "entra sin recorte");
        layout.Slots.Single(s => s.Zone == BarZone.Right).Rect.Width.Should().Be(300);
    }

    [Fact]
    public void Tasks_that_fit_keep_their_labels()
    {
        var input = new BarGeometryInput(new PixelRect(0, 0, 1920, 1080), 1.0, new AppearanceSettings(), new ZoneWidths(0, 0, 300));
        var (fit, ready) = ZoneLayout.FitTasks(input, BarZone.Center, 40, new TasksMeasure(5, 200, 40, 24));

        fit.Should().Be(new TasksFit(TasksDisplay.Labeled, 5, 200));
        ready.Content.Center.Should().Be(240);
    }
}
