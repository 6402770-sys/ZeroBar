using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class AutoHidePolicyTests
{
    private static readonly PixelRect Monitor = new(0, 0, 2560, 1440);

    private static BarLayout Compute(BarMode mode, BarEdge edge, ZoneWidths? content = null) =>
        BarGeometry.Compute(new BarGeometryInput(Monitor, 1.0,
            new AppearanceSettings { Mode = mode, Position = edge, AutoHide = AutoHideMode.Always }, content ?? new ZoneWidths(200, 400, 300)));

    private static WindowFacts Window(PixelRect bounds, string cls = "Chrome_WidgetWin_1") =>
        new(bounds, Visible: true, Minimized: false, Cloaked: false, OwnProcess: false, Child: false, ToolWindow: false,
            NoActivate: false, ClickThrough: false, Topmost: false, ClassName: cls);

    // ---- Cuándo ocultar ----

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void Never_never_hides(bool pointer, bool held, bool touched) =>
        AutoHidePolicy.ShouldHide(AutoHideMode.Never, pointer, held, touched).Should().BeFalse();

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    public void Always_hides_unless_the_pointer_is_over_or_something_holds_it(bool pointer, bool held, bool touched, bool expected) =>
        AutoHidePolicy.ShouldHide(AutoHideMode.Always, pointer, held, touched).Should().Be(expected);

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, false)]
    public void WhenTouched_hides_only_while_touched_and_not_hovered(bool pointer, bool held, bool touched, bool expected) =>
        AutoHidePolicy.ShouldHide(AutoHideMode.WhenTouched, pointer, held, touched).Should().Be(expected);

    // ---- Región por fase ----

    [Theory]
    [InlineData(AutoHidePhase.Hidden, AutoHideMode.Always, false, AutoHideRegion.Strip)]
    [InlineData(AutoHidePhase.Hidden, AutoHideMode.WhenTouched, true, AutoHideRegion.Strip)]
    [InlineData(AutoHidePhase.Hidden, AutoHideMode.Never, false, AutoHideRegion.Layout)]
    [InlineData(AutoHidePhase.Hiding, AutoHideMode.Always, false, AutoHideRegion.Band)]
    [InlineData(AutoHidePhase.Showing, AutoHideMode.Never, false, AutoHideRegion.Band)]
    [InlineData(AutoHidePhase.Shown, AutoHideMode.Always, false, AutoHideRegion.Band)]
    [InlineData(AutoHidePhase.Shown, AutoHideMode.WhenTouched, true, AutoHideRegion.Band)]
    [InlineData(AutoHidePhase.Shown, AutoHideMode.WhenTouched, false, AutoHideRegion.Layout)]
    [InlineData(AutoHidePhase.Shown, AutoHideMode.Never, false, AutoHideRegion.Layout)]
    public void Region_follows_the_phase(AutoHidePhase phase, AutoHideMode mode, bool touched, AutoHideRegion expected) =>
        AutoHidePolicy.RegionFor(phase, mode, touched).Should().Be(expected);

    [Fact]
    public void Strip_sits_on_the_screen_edge_side_of_the_window()
    {
        var window = new PixelRect(0, 1380, 2560, 60);
        AutoHidePolicy.RevealStrip(window, BarEdge.Bottom).Should().Be(new PixelRect(0, 58, 2560, 2));
        AutoHidePolicy.RevealStrip(window, BarEdge.Top).Should().Be(new PixelRect(0, 0, 2560, 2));
    }

    [Fact]
    public void Region_kinds_map_to_hit_regions()
    {
        var window = new PixelRect(0, 1380, 2560, 60);
        IReadOnlyList<HitRegion> layout = [new HitRegion(new PixelRect(7, 7, 100, 46), 13)];

        AutoHidePolicy.Region(AutoHideRegion.Layout, layout, window, BarEdge.Bottom).Should().BeSameAs(layout);
        AutoHidePolicy.Region(AutoHideRegion.Band, layout, window, BarEdge.Bottom)
            .Should().Equal(new HitRegion(new PixelRect(0, 0, 2560, 60), 0));
        AutoHidePolicy.Region(AutoHideRegion.Strip, layout, window, BarEdge.Top)
            .Should().Equal(new HitRegion(new PixelRect(0, 0, 2560, 2), 0));
    }

    // ---- Deslizamiento ----

    [Theory]
    [InlineData(BarEdge.Bottom, false, 0)]
    [InlineData(BarEdge.Top, false, 0)]
    [InlineData(BarEdge.Bottom, true, 60)]
    [InlineData(BarEdge.Top, true, -60)]
    public void Hidden_content_slides_out_through_the_screen_edge(BarEdge edge, bool hidden, int expected) =>
        AutoHidePolicy.SlideOffset(edge, 60, hidden).Should().Be(expected);

    // ---- Tocar la barra ----

    [Theory]
    [InlineData(BarEdge.Bottom)]
    [InlineData(BarEdge.Top)]
    public void Full_width_modes_touch_zone_is_the_whole_window(BarEdge edge)
    {
        var layout = Compute(BarMode.Floating, edge);
        AutoHidePolicy.TouchZone(layout).Should().Be(layout.Window);
    }

    [Fact]
    public void Dynamic_touch_zone_is_the_capsule_plus_the_edge_margin_across_the_band()
    {
        var layout = Compute(BarMode.Dynamic, BarEdge.Bottom);
        var s = layout.Surfaces.Single().Rect;
        AutoHidePolicy.TouchZone(layout).Should().Be(
            new PixelRect(s.X - 8, layout.Window.Y, s.Width + 16, layout.Window.Height));
    }

    [Fact]
    public void Maximized_window_touches_the_bar_and_one_above_the_band_does_not()
    {
        var layout = Compute(BarMode.Floating, BarEdge.Bottom); // ventana 1380..1440
        var zone = AutoHidePolicy.TouchZone(layout);

        AutoHidePolicy.Touches(Window(new PixelRect(0, 0, 2560, 1440)), zone).Should().BeTrue("maximizada sin reserva llega al borde");
        AutoHidePolicy.Touches(Window(new PixelRect(400, 900, 800, 485)), zone).Should().BeTrue("cercana: pisa 5 px de la banda");
        AutoHidePolicy.Touches(Window(new PixelRect(400, 900, 800, 480)), zone).Should().BeFalse("termina justo donde empieza la banda");
    }

    [Fact]
    public void Top_bar_is_touched_by_a_window_reaching_the_top_band()
    {
        var zone = AutoHidePolicy.TouchZone(Compute(BarMode.Floating, BarEdge.Top)); // 0..60
        AutoHidePolicy.Touches(Window(new PixelRect(100, 59, 500, 500)), zone).Should().BeTrue();
        AutoHidePolicy.Touches(Window(new PixelRect(100, 60, 500, 500)), zone).Should().BeFalse();
    }

    [Fact]
    public void Corner_window_does_not_touch_a_centered_dynamic_capsule()
    {
        var zone = AutoHidePolicy.TouchZone(Compute(BarMode.Dynamic, BarEdge.Bottom));
        AutoHidePolicy.Touches(Window(new PixelRect(0, 1000, 300, 440)), zone).Should().BeFalse();
    }

    [Fact]
    public void Shell_overlay_and_hidden_windows_never_touch()
    {
        var zone = AutoHidePolicy.TouchZone(Compute(BarMode.Floating, BarEdge.Bottom));
        var full = new PixelRect(0, 0, 2560, 1440);
        var w = Window(full);

        AutoHidePolicy.Touches(w with { ClassName = "Progman" }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { ClassName = "WorkerW" }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { ClassName = "Shell_TrayWnd" }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { Visible = false }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { Minimized = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { Cloaked = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { OwnProcess = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { Child = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { ToolWindow = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { NoActivate = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { ClickThrough = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { Topmost = true }, zone).Should().BeFalse();
        AutoHidePolicy.Touches(w with { Bounds = new PixelRect(0, 1400, 0, 40) }, zone).Should().BeFalse();
    }

    [Fact]
    public void Window_on_another_monitor_does_not_touch()
    {
        var zone = AutoHidePolicy.TouchZone(Compute(BarMode.Floating, BarEdge.Bottom));
        AutoHidePolicy.Touches(Window(new PixelRect(2560, 0, 1920, 1440)), zone).Should().BeFalse();
    }

    [Fact]
    public void Contains_is_exclusive_on_the_right_and_bottom()
    {
        var r = new PixelRect(0, 1380, 2560, 60);
        AutoHidePolicy.Contains(r, 0, 1380).Should().BeTrue();
        AutoHidePolicy.Contains(r, 2559, 1439).Should().BeTrue();
        AutoHidePolicy.Contains(r, 2560, 1400).Should().BeFalse();
        AutoHidePolicy.Contains(r, 10, 1379).Should().BeFalse();
    }
}
