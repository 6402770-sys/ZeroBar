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
            Left = [new() { Id = "a", Type = "clock" }, new() { Id = "b", Type = "CLOCK" }, new() { Id = "c", Type = "hologram" }],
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

    [Fact]
    public void MoveToSlot_counts_the_slot_before_the_widget_is_taken_out()
    {
        var z = ZoneLayout.CreateDefault(); // Right = tray, media, network, volume, battery, clock

        // Hacia abajo en la misma zona: el hueco 3 (antes de volume) deja a tray después de network.
        Types(ZoneLayout.MoveToSlot(z, "tray", BarZone.Right, 3).Right).Should().Equal("media", "network", "tray", "volume", "battery", "clock");
        // Hacia arriba: el hueco 0 es el principio.
        Types(ZoneLayout.MoveToSlot(z, "clock", BarZone.Right, 0).Right).Should().Equal("clock", "tray", "media", "network", "volume", "battery");
        // Al final (hueco n).
        Types(ZoneLayout.MoveToSlot(z, "tray", BarZone.Right, 6).Right).Should().Equal("media", "network", "volume", "battery", "clock", "tray");
        // Soltar justo antes o después de sí mismo no cambia el orden.
        Types(ZoneLayout.MoveToSlot(z, "media", BarZone.Right, 1).Right).Should().Equal(Types(z.Right));
        Types(ZoneLayout.MoveToSlot(z, "media", BarZone.Right, 2).Right).Should().Equal(Types(z.Right));
        // Entre zonas el hueco es el de la lista destino.
        var other = ZoneLayout.MoveToSlot(z, "media", BarZone.Center, 1);
        Types(other.Center).Should().Equal("start", "media", "tasks");
        Types(other.Right).Should().NotContain("media");
        // Una zona vacía.
        Types(ZoneLayout.MoveToSlot(z, "start", BarZone.Left, 0).Left).Should().Equal("start");
    }

    [Fact]
    public void IsPresent_looks_in_every_zone()
    {
        var z = ZoneLayout.CreateDefault();
        ZoneLayout.IsPresent(z, "clock").Should().BeTrue();
        ZoneLayout.IsPresent(z, "stats").Should().BeFalse();
        ZoneLayout.IsPresent(ZoneLayout.Add(z, BarZone.Left, "stats"), "stats").Should().BeTrue();
    }

    [Fact]
    public void SetWidgetSetting_changes_only_that_widget_and_leaves_the_input_untouched()
    {
        var z = ZoneLayout.CreateDefault();

        var changed = ZoneLayout.SetWidgetSetting(z, "media", "visualizer", "off");

        changed.Right.Single(w => w.Id == "media").Settings.Should().Equal(new Dictionary<string, string> { ["visualizer"] = "off" });
        changed.Right.Where(w => w.Id != "media").Should().OnlyContain(w => w.Settings.Count == 0);
        Types(changed.Right).Should().Equal(Types(z.Right));
        z.Right.Single(w => w.Id == "media").Settings.Should().BeEmpty();

        // Cambiar otra clave conserva las demás; el mismo valor no cambia nada; null la quita.
        var two = ZoneLayout.SetWidgetSetting(changed, "media", "other", "1");
        two.Right.Single(w => w.Id == "media").Settings.Should().HaveCount(2).And.ContainKey("visualizer");
        ZoneLayout.SetWidgetSetting(two, "media", "visualizer", "off").Should().BeSameAs(two);
        ZoneLayout.SetWidgetSetting(two, "media", "missing", null).Should().BeSameAs(two);
        var removed = ZoneLayout.SetWidgetSetting(two, "media", "visualizer", null);
        removed.Right.Single(w => w.Id == "media").Settings.Should().Equal(new Dictionary<string, string> { ["other"] = "1" });
        ZoneLayout.SetWidgetSetting(z, "nope", "visualizer", "off").Should().BeSameAs(z);
    }

    [Fact]
    public void SameWidgets_compares_settings_by_content_not_by_reference()
    {
        var a = ZoneLayout.SetWidgetSetting(ZoneLayout.CreateDefault(), "clock", "date", "always");
        var b = ZoneLayout.SetWidgetSetting(ZoneLayout.CreateDefault(), "clock", "date", "always");
        var c = ZoneLayout.SetWidgetSetting(ZoneLayout.CreateDefault(), "clock", "date", "never");

        ZoneLayout.SameWidgets(a.Right, b.Right).Should().BeTrue();
        ZoneLayout.SameWidgets(a.Right, c.Right).Should().BeFalse("cambió un ajuste");
        ZoneLayout.SameWidgets(a.Right, ZoneLayout.CreateDefault().Right).Should().BeFalse("uno tiene ajustes y el otro no");
        ZoneLayout.SameWidgets(a.Center, b.Center).Should().BeTrue();
        ZoneLayout.SameWidgets(a.Right, ZoneLayout.Move(a, "clock", BarZone.Right, 0).Right).Should().BeFalse("cambió el orden");
        ZoneLayout.SameWidgets(a.Right, ZoneLayout.Remove(a, "clock").Right).Should().BeFalse("falta un widget");
        ZoneLayout.SameWidgets(null, []).Should().BeTrue();
    }

    private static readonly TasksMeasure Tasks =new(Count: 10, LabeledWidth: 1200, IconCell: 40, OverflowButton: 24);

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
