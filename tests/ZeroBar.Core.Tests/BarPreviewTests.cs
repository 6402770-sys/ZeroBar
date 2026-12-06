using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class BarPreviewTests
{
    private static readonly PixelRect Monitor = new(0, 0, 1920, 1080);
    private static readonly ZoneSettings Defaults = ZoneLayout.CreateDefault();

    private static BarPreview Compute(AppearanceSettings a, ZoneSettings? zones = null, double scale = 1.0, PixelRect? monitor = null, double previewScale = 0.5) =>
        BarPreviewLayout.Compute(monitor ?? Monitor, scale, a, zones ?? Defaults, previewScale);

    [Fact]
    public void ScaleFor_fits_the_monitor_width_to_the_card_and_survives_bad_input()
    {
        BarPreviewLayout.ScaleFor(1920, 480).Should().Be(0.25);
        BarPreviewLayout.ScaleFor(0, 480).Should().Be(1);
        BarPreviewLayout.ScaleFor(1920, 0).Should().Be(1);
        BarPreviewLayout.ScaleFor(1920, double.NaN).Should().Be(1);
    }

    [Theory]
    [InlineData(BarMode.Docked, BarEdge.Bottom)]
    [InlineData(BarMode.Floating, BarEdge.Bottom)]
    [InlineData(BarMode.Islands, BarEdge.Top)]
    [InlineData(BarMode.Dynamic, BarEdge.Top)]
    public void Surfaces_are_BarGeometry_surfaces_scaled_into_the_monitor(BarMode mode, BarEdge edge)
    {
        var a = new AppearanceSettings { Mode = mode, Position = edge };
        const double s = 0.5;
        var preview = Compute(a, previewScale: s);
        var real = BarGeometry.Compute(new BarGeometryInput(Monitor, 1.0, a, MeasuredLike(a)));

        preview.Monitor.Should().Be(new PreviewRect(0, 0, 960, 540));
        preview.Window.Should().Be(new PreviewRect(real.Window.X * s, real.Window.Y * s, real.Window.Width * s, real.Window.Height * s));
        preview.Surfaces.Should().HaveCount(real.Surfaces.Count);
        for (int i = 0; i < real.Surfaces.Count; i++)
        {
            var r = real.Surfaces[i];
            preview.Surfaces[i].Rect.Should().Be(new PreviewRect((real.Window.X + r.Rect.X) * s, (real.Window.Y + r.Rect.Y) * s, r.Rect.Width * s, r.Rect.Height * s));
            preview.Surfaces[i].Radius.Should().Be(r.Radius * s);
        }
        preview.Window.Bottom.Should().BeLessThanOrEqualTo(preview.Monitor.Bottom);
        if (edge == BarEdge.Top) preview.Window.Y.Should().Be(0);
        else preview.Window.Bottom.Should().Be(preview.Monitor.Bottom);
    }

    // Mismo cálculo que la vista previa pero a mano: anchos aproximados por zona sin comprimir (entran de sobra en 1920).
    private static ZoneWidths MeasuredLike(AppearanceSettings a)
    {
        double W(ZoneSettings z, BarZone zone) => z[zone].Sum(w => BarPreviewLayout.ApproxWidth(w.Type, a.Height));
        return new ZoneWidths(W(Defaults, BarZone.Left), W(Defaults, BarZone.Center), W(Defaults, BarZone.Right));
    }

    [Fact]
    public void Islands_make_three_surfaces_and_dynamic_one_with_default_zones()
    {
        // Left vacía en el layout por defecto: Islas = centro y derecha; Dinámica = una sola.
        Compute(new AppearanceSettings { Mode = BarMode.Islands }).Surfaces.Should().HaveCount(2);
        Compute(new AppearanceSettings { Mode = BarMode.Dynamic }).Surfaces.Should().HaveCount(1);
        var three = new ZoneSettings
        {
            Left = [new WidgetInstance { Id = "clock", Type = WidgetTypes.Clock }],
            Center = Defaults.Center,
            Right = Defaults.Right,
        };
        Compute(new AppearanceSettings { Mode = BarMode.Islands }, three).Surfaces.Should().HaveCount(3);
    }

    [Fact]
    public void Docked_has_no_radius_and_no_margins()
    {
        var p = Compute(new AppearanceSettings { Mode = BarMode.Docked, CornerRadius = 20, SideMargin = 20, EdgeMargin = 20 });
        p.Surfaces.Should().ContainSingle().Which.Radius.Should().Be(0);
        p.Surfaces[0].Rect.X.Should().Be(0);
        p.Surfaces[0].Rect.Width.Should().Be(p.Monitor.Width);
        p.Window.Bottom.Should().Be(p.Monitor.Bottom);
    }

    [Fact]
    public void Markers_stay_inside_their_surface_and_cover_the_widget_kinds()
    {
        foreach (var mode in Enum.GetValues<BarMode>())
        {
            var p = Compute(new AppearanceSettings { Mode = mode });
            p.Markers.Should().NotBeEmpty();
            foreach (var m in p.Markers)
            {
                p.Surfaces.Should().Contain(sf => Contains(sf.Rect, m.Rect), $"el marcador {m.Type} cae dentro de una superficie en {mode}");
                m.Rect.Width.Should().BeGreaterThan(0);
            }
        }

        var all = Compute(new AppearanceSettings { Mode = BarMode.Floating }).Markers;
        all.Should().Contain(m => m.Type == WidgetTypes.Start && m.Kind == PreviewMarkerKind.Icon);
        all.Should().Contain(m => m.Type == WidgetTypes.Tasks && m.Kind == PreviewMarkerKind.Tasks);
        all.Should().Contain(m => m.Type == WidgetTypes.Clock && m.Kind == PreviewMarkerKind.Block);
        all.Where(m => m.Type == WidgetTypes.Tray).Should().HaveCount(2);
    }

    private static bool Contains(PreviewRect outer, PreviewRect inner) =>
        inner.X >= outer.X - 1e-6 && inner.Y >= outer.Y - 1e-6 && inner.Right <= outer.Right + 1e-6 && inner.Bottom <= outer.Bottom + 1e-6;

    [Fact]
    public void Tasks_marker_shrinks_when_the_monitor_is_narrow()
    {
        var wide = Compute(new AppearanceSettings { Mode = BarMode.Floating });
        var narrow = Compute(new AppearanceSettings { Mode = BarMode.Floating }, monitor: new PixelRect(0, 0, 1000, 800));
        double Tasks(BarPreview p) => p.Markers.Single(m => m.Type == WidgetTypes.Tasks).Rect.Width / 0.5;
        Tasks(narrow).Should().BeLessThan(Tasks(wide));
    }

    [Fact]
    public void Markers_follow_zone_alignment_and_bar_edge()
    {
        var zones = new ZoneSettings
        {
            Left = [new WidgetInstance { Id = "start", Type = WidgetTypes.Start }],
            Center = [new WidgetInstance { Id = "clock", Type = WidgetTypes.Clock }],
            Right = [new WidgetInstance { Id = "volume", Type = WidgetTypes.Volume }],
        };
        foreach (var edge in new[] { BarEdge.Bottom, BarEdge.Top })
        {
            var p = Compute(new AppearanceSettings { Mode = BarMode.Docked, Position = edge }, zones);
            var left = p.Markers.Single(m => m.Type == WidgetTypes.Start).Rect;
            var center = p.Markers.Single(m => m.Type == WidgetTypes.Clock).Rect;
            var right = p.Markers.Single(m => m.Type == WidgetTypes.Volume).Rect;
            left.X.Should().BeLessThan(center.X);
            center.X.Should().BeLessThan(right.X);
            ((center.X + center.Right) / 2).Should().BeApproximately(p.Monitor.Width / 2, 1.0);
            right.Right.Should().BeLessThanOrEqualTo(p.Monitor.Width);
            // Centrados verticalmente en la barra.
            ((left.Y + left.Bottom) / 2).Should().BeApproximately((p.Window.Y + p.Window.Bottom) / 2, 0.01);
        }
    }

    [Fact]
    public void Outline_thickness_is_zero_without_outline_and_at_least_one_otherwise()
    {
        Compute(new AppearanceSettings { OutlineWidth = 0 }).OutlineThickness.Should().Be(0);
        Compute(new AppearanceSettings { OutlineWidth = 1 }, previewScale: 0.2).OutlineThickness.Should().Be(1);
        Compute(new AppearanceSettings { OutlineWidth = 2 }, scale: 2.0, previewScale: 0.6).OutlineThickness.Should().BeApproximately(2.4, 1e-9);
    }

    [Fact]
    public void Dpi_scale_makes_the_bar_taller_in_the_preview()
    {
        var one = Compute(new AppearanceSettings { Mode = BarMode.Docked });
        var two = Compute(new AppearanceSettings { Mode = BarMode.Docked }, scale: 2.0);
        two.Surfaces[0].Rect.Height.Should().Be(one.Surfaces[0].Rect.Height * 2);
    }

    [Fact]
    public void Empty_zones_and_degenerate_input_do_not_throw()
    {
        var empty = new ZoneSettings();
        Compute(new AppearanceSettings { Mode = BarMode.Dynamic }, empty).Surfaces.Should().BeEmpty();
        Compute(new AppearanceSettings { Mode = BarMode.Islands }, empty).Markers.Should().BeEmpty();
        var act = () => BarPreviewLayout.Compute(new PixelRect(0, 0, 0, 0), double.NaN, new AppearanceSettings(), Defaults, double.NaN);
        act.Should().NotThrow();
    }

    [Fact]
    public void Spacer_and_separator_take_room_but_only_the_separator_draws()
    {
        var zones = new ZoneSettings
        {
            Center = [new WidgetInstance { Id = "a", Type = WidgetTypes.Spacer }, new WidgetInstance { Id = "b", Type = WidgetTypes.Separator }],
        };
        var p = Compute(new AppearanceSettings { Mode = BarMode.Dynamic }, zones);
        p.Markers.Should().ContainSingle().Which.Kind.Should().Be(PreviewMarkerKind.Separator);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Spacer, 44).Should().BeGreaterThan(0);
    }

    [Fact]
    public void Clock_is_wider_with_the_date_height()
    {
        BarPreviewLayout.ApproxWidth(WidgetTypes.Clock, 44).Should().BeGreaterThan(BarPreviewLayout.ApproxWidth(WidgetTypes.Clock, 36));
    }
}

public class DesktopPreviewTests
{
    [Fact]
    public void Gradient_goes_from_a_darker_to_a_lighter_opaque_color()
    {
        var accent = Theme.Argb.Opaque(0x00, 0x78, 0xD4);
        var (start, end) = Theme.DesktopPreview.Gradient(accent);
        start.Should().Be(Theme.Argb.Opaque(0x00, 0x42, 0x75)); // 0x78 * .55 = 66, 0xD4 * .55 = 116.6
        end.Should().Be(Theme.Argb.Opaque(0x40, 0x9A, 0xDF));   // 255 * .25 = 63.75, 120 + 135 * .25 = 153.75, 212 + 43 * .25 = 222.75
        start.A.Should().Be(255);
        end.A.Should().Be(255);
    }

    [Fact]
    public void Gradient_of_black_and_white_stays_in_range()
    {
        var (s1, e1) = Theme.DesktopPreview.Gradient(Theme.Argb.Opaque(0, 0, 0));
        s1.Should().Be(Theme.Argb.Opaque(0, 0, 0));
        e1.R.Should().BeGreaterThan(0);
        var (s2, e2) = Theme.DesktopPreview.Gradient(Theme.Argb.Opaque(255, 255, 255));
        e2.Should().Be(Theme.Argb.Opaque(255, 255, 255));
        s2.R.Should().BeLessThan(255);
    }
}

public class AppearanceChoicesTests
{
    [Theory]
    [InlineData(BarMode.Docked, false, false)]
    [InlineData(BarMode.Floating, true, false)]
    [InlineData(BarMode.Islands, true, true)]
    [InlineData(BarMode.Dynamic, true, true)]
    public void Which_settings_apply_in_each_mode(BarMode mode, bool cornersAndMargins, bool gap)
    {
        AppearanceChoices.UsesCornersAndMargins(mode).Should().Be(cornersAndMargins);
        AppearanceChoices.UsesIslandGap(mode).Should().Be(gap);
    }

    [Theory]
    [InlineData("#FFFFFF", OutlineChoice.White)]
    [InlineData("#ffffff", OutlineChoice.White)]
    [InlineData("#000000", OutlineChoice.Black)]
    [InlineData("Accent", OutlineChoice.Accent)]
    [InlineData("accent", OutlineChoice.Accent)]
    [InlineData("#123456", OutlineChoice.Custom)]
    [InlineData("basura", OutlineChoice.White)]
    [InlineData(null, OutlineChoice.White)]
    public void Outline_value_maps_to_a_choice(string? value, OutlineChoice expected) =>
        AppearanceChoices.OutlineOf(value).Should().Be(expected);

    [Theory]
    [InlineData(OutlineChoice.White)]
    [InlineData(OutlineChoice.Black)]
    [InlineData(OutlineChoice.Accent)]
    public void Outline_choice_round_trips_through_the_setting_and_its_normalization(OutlineChoice choice)
    {
        string value = AppearanceChoices.OutlineValue(choice);
        new AppearanceSettings { OutlineColor = value }.Normalized().OutlineColor.Should().Be(value);
        AppearanceChoices.OutlineOf(value).Should().Be(choice);
    }

    [Fact]
    public void Accent_presets_are_valid_unique_hex_and_found_by_index()
    {
        AppearanceChoices.AccentPresets.Should().OnlyHaveUniqueItems();
        for (int i = 0; i < AppearanceChoices.AccentPresets.Count; i++)
        {
            Theme.ZeroTheme.TryNormalizeHexColor(AppearanceChoices.AccentPresets[i], out _).Should().BeTrue();
            AppearanceChoices.AccentPresetIndex(AppearanceChoices.AccentPresets[i].ToLowerInvariant()).Should().Be(i);
        }
        AppearanceChoices.AccentPresetIndex("System").Should().Be(-1);
        AppearanceChoices.AccentPresetIndex("#010203").Should().Be(-1);
        AppearanceChoices.AccentPresetIndex(null).Should().Be(-1);
    }
}
