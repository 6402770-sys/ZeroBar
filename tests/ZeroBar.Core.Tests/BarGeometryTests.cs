using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class BarGeometryTests
{
    private static readonly PixelRect Monitor = new(0, 0, 1920, 1080);
    private static readonly ZoneWidths DefaultContent = new(0, 400, 300);

    private static BarLayout Compute(AppearanceSettings a, ZoneWidths? content = null, double scale = 1.0, PixelRect? monitor = null) =>
        BarGeometry.Compute(new BarGeometryInput(monitor ?? Monitor, scale, a, content ?? DefaultContent));

    public static TheoryData<BarMode, BarEdge> AllModesAndEdges()
    {
        var data = new TheoryData<BarMode, BarEdge>();
        foreach (var mode in Enum.GetValues<BarMode>())
            foreach (var edge in Enum.GetValues<BarEdge>())
                data.Add(mode, edge);
        return data;
    }

    [Theory]
    [MemberData(nameof(AllModesAndEdges))]
    public void Window_is_full_width_at_the_edge_and_surfaces_stay_inside(BarMode mode, BarEdge edge)
    {
        var a = new AppearanceSettings { Mode = mode, Position = edge };
        var layout = Compute(a, new ZoneWidths(200, 400, 300));

        bool docked = mode == BarMode.Docked;
        int height = docked ? 44 : 44 + 2 * 8;
        layout.Window.Should().Be(edge == BarEdge.Top
            ? new PixelRect(0, 0, 1920, height)
            : new PixelRect(0, 1080 - height, 1920, height));
        layout.Reserved.Should().Be(layout.Window, "con Reservar el margen se reserva la ventana entera");

        var bounds = new PixelRect(0, 0, layout.Window.Width, layout.Window.Height);
        layout.Surfaces.Should().NotBeEmpty();
        foreach (var s in layout.Surfaces)
        {
            bounds.Contains(s.Rect).Should().BeTrue();
            s.Rect.Height.Should().Be(44);
            s.Rect.Y.Should().Be(docked ? 0 : 8);
        }
        foreach (var h in layout.HitRegions) bounds.Contains(h.Rect).Should().BeTrue();
        foreach (var slot in layout.Slots)
            layout.Surfaces.Should().Contain(s => s.Rect.Contains(slot.Rect), "el contenido va dentro de su superficie");
    }

    [Theory]
    [InlineData(BarMode.Docked, 1)]
    [InlineData(BarMode.Floating, 1)]
    [InlineData(BarMode.Islands, 3)]
    [InlineData(BarMode.Dynamic, 1)]
    public void Surface_count_per_mode(BarMode mode, int expected) =>
        Compute(new AppearanceSettings { Mode = mode }, new ZoneWidths(200, 400, 300)).Surfaces.Should().HaveCount(expected);

    [Fact]
    public void Docked_ignores_radius_and_margins()
    {
        var layout = Compute(new AppearanceSettings { Mode = BarMode.Docked, CornerRadius = 24, SideMargin = 24, EdgeMargin = 24 });

        layout.Window.Should().Be(new PixelRect(0, 1080 - 44, 1920, 44));
        layout.Surfaces.Should().ContainSingle().Which.Should().Be(new BarSurface(null, new PixelRect(0, 0, 1920, 44), 0));
        layout.HitRegions.Should().ContainSingle().Which.Should().Be(new HitRegion(new PixelRect(0, 0, 1920, 44), 0));
    }

    [Fact]
    public void Floating_is_full_width_minus_side_margins_with_capped_radius()
    {
        var layout = Compute(new AppearanceSettings { Mode = BarMode.Floating, SideMargin = 10, EdgeMargin = 6, CornerRadius = 24, Height = 32 });

        layout.Surfaces.Should().ContainSingle().Which.Should().Be(new BarSurface(null, new PixelRect(10, 6, 1900, 32), 16));
    }

    [Fact]
    public void Hit_regions_are_one_pixel_outward_with_radius_plus_one()
    {
        var layout = Compute(new AppearanceSettings { Mode = BarMode.Islands }, new ZoneWidths(100, 200, 100));

        layout.HitRegions.Should().HaveCount(layout.Surfaces.Count);
        for (int i = 0; i < layout.Surfaces.Count; i++)
        {
            var s = layout.Surfaces[i];
            layout.HitRegions[i].Should().Be(new HitRegion(s.Rect.Inflate(2), s.Radius + 2));
        }
    }

    [Fact]
    public void Hit_region_is_clipped_to_the_window_when_there_is_no_margin()
    {
        var layout = Compute(new AppearanceSettings { Mode = BarMode.Floating, SideMargin = 0, EdgeMargin = 0, CornerRadius = 0 });

        layout.HitRegions.Should().ContainSingle().Which.Should().Be(new HitRegion(new PixelRect(0, 0, 1920, 44), 0));
    }

    [Fact]
    public void Islands_anchor_left_center_right_and_skip_empty_zones()
    {
        var a = new AppearanceSettings { Mode = BarMode.Islands, SideMargin = 8, IslandGap = 8 };
        var layout = Compute(a, new ZoneWidths(0, 400, 300));

        layout.Surfaces.Select(s => s.Zone).Should().Equal(BarZone.Center, BarZone.Right);
        var center = layout.Surfaces[0].Rect;
        var right = layout.Surfaces[1].Rect;
        center.Width.Should().Be(400 + 8);
        (center.X + center.Width / 2).Should().Be(960);
        right.Right.Should().Be(1920 - 8);
        right.Width.Should().Be(300 + 8);
        layout.Slots.Single(s => s.Zone == BarZone.Center).Rect.Should().Be(new PixelRect(center.X + 4, 8, 400, 44));
    }

    [Fact]
    public void Dynamic_is_one_centered_capsule_with_zones_in_sequence()
    {
        var layout = Compute(new AppearanceSettings { Mode = BarMode.Dynamic, IslandGap = 8 }, new ZoneWidths(100, 200, 300));

        var s = layout.Surfaces.Should().ContainSingle().Subject;
        s.Rect.Width.Should().Be(100 + 200 + 300 + 2 * 8 + 2 * 4);
        (s.Rect.X + s.Rect.Width / 2).Should().Be(960);
        layout.Slots.Select(z => z.Zone).Should().Equal(BarZone.Left, BarZone.Center, BarZone.Right);
        layout.Slots[1].Rect.X.Should().Be(layout.Slots[0].Rect.Right + 8);
        layout.Slots[2].Rect.Right.Should().Be(s.Rect.Right - 4);
    }

    [Fact]
    public void Dpi_150_scales_everything_to_physical_pixels()
    {
        var a = new AppearanceSettings { Mode = BarMode.Islands };
        var monitor = new PixelRect(0, 0, 2880, 1620);
        var at100 = Compute(a, new ZoneWidths(0, 400, 300), 1.0, monitor);
        var at150 = Compute(a, new ZoneWidths(0, 400, 300), 1.5, monitor);

        at100.Window.Height.Should().Be(44 + 16);
        at150.Window.Height.Should().Be(66 + 24);
        at150.Window.Bottom.Should().Be(1620);
        at150.Surfaces[0].Rect.Width.Should().Be(600 + 12);
        at150.Surfaces[0].Rect.Height.Should().Be(66);
        at150.Surfaces[0].Radius.Should().Be(18);
        at150.Surfaces[1].Rect.Right.Should().Be(2880 - 12);
    }

    [Fact]
    public void Monitor_offset_is_applied_to_window_and_reserved_only()
    {
        var monitor = new PixelRect(-1920, 200, 1920, 1080);
        var layout = Compute(new AppearanceSettings(), monitor: monitor);

        layout.Window.Should().Be(new PixelRect(-1920, 1280 - 60, 1920, 60));
        layout.Reserved.Should().Be(layout.Window);
        layout.Surfaces[0].Rect.X.Should().Be(8, "las superficies son relativas a la ventana");
    }

    [Theory]
    [InlineData(BarMode.Floating)]
    [InlineData(BarMode.Islands)]
    [InlineData(BarMode.Dynamic)]
    public void Content_that_does_not_fit_is_clipped_inside_the_monitor_without_overlaps(BarMode mode)
    {
        var layout = Compute(new AppearanceSettings { Mode = mode }, new ZoneWidths(900, 1500, 900), monitor: new PixelRect(0, 0, 1280, 720));

        var bounds = new PixelRect(8, 0, 1280 - 16, layout.Window.Height);
        foreach (var s in layout.Surfaces) bounds.Contains(s.Rect).Should().BeTrue();
        var slots = layout.Slots.OrderBy(s => s.Rect.X).ToList();
        for (int i = 1; i < slots.Count; i++)
            slots[i].Rect.X.Should().BeGreaterThanOrEqualTo(slots[i - 1].Rect.Right, "las zonas no se pisan");
        var islands = layout.Surfaces.OrderBy(s => s.Rect.X).ToList();
        for (int i = 1; i < islands.Count; i++)
            islands[i].Rect.X.Should().BeGreaterThanOrEqualTo(islands[i - 1].Rect.Right);
    }

    [Theory]
    [InlineData(BarMode.Docked)]
    [InlineData(BarMode.Floating)]
    [InlineData(BarMode.Islands)]
    [InlineData(BarMode.Dynamic)]
    public void Window_and_reserved_rect_do_not_change_with_content(BarMode mode)
    {
        var a = new AppearanceSettings { Mode = mode };
        var first = Compute(a, new ZoneWidths(0, 120, 300));
        foreach (var content in new[] { new ZoneWidths(0, 600, 300), new ZoneWidths(50, 0, 0), new ZoneWidths(0, 0, 0), new ZoneWidths(5000, 5000, 5000) })
        {
            var next = Compute(a, content);
            next.Window.Should().Be(first.Window);
            next.Reserved.Should().Be(first.Reserved);
        }
    }

    [Theory]
    [InlineData(BarEdge.Bottom)]
    [InlineData(BarEdge.Top)]
    public void Without_reserve_margin_only_the_bar_up_to_its_inner_edge_is_reserved(BarEdge edge)
    {
        var layout = Compute(new AppearanceSettings { Position = edge, ReserveMargin = false, Height = 40, EdgeMargin = 10 });

        layout.Window.Height.Should().Be(60);
        layout.Reserved.Height.Should().Be(50);
        if (edge == BarEdge.Top) layout.Reserved.Y.Should().Be(0);
        else layout.Reserved.Bottom.Should().Be(1080);
    }

    [Theory]
    [InlineData(AutoHideMode.Always)]
    [InlineData(AutoHideMode.WhenTouched)]
    public void Auto_hide_reserves_nothing(AutoHideMode autoHide) =>
        Compute(new AppearanceSettings { AutoHide = autoHide }).Reserved.Height.Should().Be(0);

    [Fact]
    public void Out_of_range_settings_are_clamped()
    {
        var layout = Compute(new AppearanceSettings { Mode = BarMode.Floating, Height = 500, EdgeMargin = -5, SideMargin = 99, CornerRadius = 99 });

        layout.Window.Height.Should().Be(64);
        layout.Surfaces[0].Rect.Should().Be(new PixelRect(24, 0, 1920 - 48, 64));
        layout.Surfaces[0].Radius.Should().Be(24);
    }

    [Theory]
    [InlineData(BarMode.Floating, BarZone.Center)]
    [InlineData(BarMode.Floating, BarZone.Left)]
    [InlineData(BarMode.Floating, BarZone.Right)]
    [InlineData(BarMode.Islands, BarZone.Center)]
    [InlineData(BarMode.Islands, BarZone.Left)]
    [InlineData(BarMode.Islands, BarZone.Right)]
    [InlineData(BarMode.Dynamic, BarZone.Center)]
    [InlineData(BarMode.Docked, BarZone.Center)]
    public void MaxZoneWidth_is_exactly_what_fits(BarMode mode, BarZone zone)
    {
        foreach (double scale in new[] { 1.0, 1.5 })
        {
            var input = new BarGeometryInput(new PixelRect(0, 0, 1280, 720), scale, new AppearanceSettings { Mode = mode }, new ZoneWidths(150, 300, 250));
            double max = BarGeometry.MaxZoneWidth(input, zone);
            max.Should().BePositive();

            var fits = BarGeometry.Compute(input with { Content = input.Content.With(zone, max) });
            fits.Slots.Single(s => s.Zone == zone).Rect.Width.Should().Be((int)Math.Round(max * scale));
            fits.Slots.Should().HaveCount(3, "las otras zonas no se recortan");

            // Pasado el máximo algo se recorta (la zona o el centro, que cede ante las laterales).
            var wider = input.Content.With(zone, max + 20);
            var tooWide = BarGeometry.Compute(input with { Content = wider });
            int requested = new[] { wider.Left, wider.Center, wider.Right }.Sum(w => (int)Math.Round(w * scale));
            tooWide.Slots.Sum(s => s.Rect.Width).Should().BeLessThan(requested);
        }
    }
}
