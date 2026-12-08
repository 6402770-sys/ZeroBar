using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Core.Tests;

public class PreviewLayoutTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(6, false)]
    [InlineData(7, true)]
    [InlineData(20, true)]
    public void More_than_six_windows_use_the_list(int count, bool list) =>
        PreviewLayout.UseList(count).Should().Be(list);

    [Fact]
    public void A_wide_window_fills_the_width_and_is_centered_vertically()
    {
        PixelRect r = PreviewLayout.FitThumbnail(1920, 1080, 184, 104);
        r.Width.Should().Be(184);
        r.Height.Should().Be(104); // 184 / 1920 * 1080 = 103,5 -> 104, dentro del hueco
        r.X.Should().Be(0);
        r.Y.Should().Be(0);

        PixelRect ultra = PreviewLayout.FitThumbnail(3440, 1440, 184, 104);
        ultra.Width.Should().Be(184);
        ultra.Height.Should().Be(77);
        ultra.X.Should().Be(0);
        ultra.Y.Should().Be((104 - 77) / 2);
    }

    [Fact]
    public void A_tall_window_fills_the_height_and_is_centered_horizontally()
    {
        PixelRect r = PreviewLayout.FitThumbnail(500, 1000, 184, 104);
        r.Height.Should().Be(104);
        r.Width.Should().Be(52);
        r.Y.Should().Be(0);
        r.X.Should().Be((184 - 52) / 2);
    }

    [Fact]
    public void A_small_window_is_scaled_up_but_never_past_the_slot()
    {
        PixelRect r = PreviewLayout.FitThumbnail(100, 50, 184, 104);
        r.Width.Should().Be(184);
        r.Height.Should().Be(92);
        r.Right.Should().BeLessThanOrEqualTo(184);
        r.Bottom.Should().BeLessThanOrEqualTo(104);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 5000)]
    [InlineData(5000, 1)]
    [InlineData(184, 104)]
    [InlineData(7, 3)]
    public void The_result_always_fits_inside_the_slot_and_is_never_empty(int w, int h)
    {
        PixelRect r = PreviewLayout.FitThumbnail(w, h, 184, 104);
        r.Width.Should().BeGreaterThan(0);
        r.Height.Should().BeGreaterThan(0);
        new PixelRect(0, 0, 184, 104).Contains(r).Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 100, 184, 104)]
    [InlineData(100, 0, 184, 104)]
    [InlineData(-5, 100, 184, 104)]
    [InlineData(100, 100, 0, 104)]
    [InlineData(100, 100, 184, 0)]
    public void Zero_or_negative_sizes_give_an_empty_rect(int sw, int sh, int slotW, int slotH) =>
        PreviewLayout.FitThumbnail(sw, sh, slotW, slotH).IsEmpty.Should().BeTrue();

    // Pantalla de 1920 × 1080; la barra de 48 abajo (el área de trabajo termina donde empieza la barra).
    private static readonly PixelRect Work = new(0, 0, 1920, 1032);
    private static readonly PixelRect BarBottom = new(0, 1032, 1920, 48);
    private static readonly PixelRect BarTop = new(0, 0, 1920, 48);

    [Fact]
    public void The_panel_is_centered_on_the_button_and_above_a_bottom_bar()
    {
        PixelRect r = PreviewLayout.Place(500, BarBottom, 200, 150, Work, above: true);
        r.X.Should().Be(400);
        r.Width.Should().Be(200);
        r.Height.Should().Be(150);
        r.Bottom.Should().Be(1032 - PreviewLayout.Gap);
    }

    [Fact]
    public void The_panel_goes_below_a_top_bar()
    {
        PixelRect r = PreviewLayout.Place(500, BarTop, 200, 150, new PixelRect(0, 48, 1920, 1032), above: false);
        r.Y.Should().Be(48 + PreviewLayout.Gap);
        r.X.Should().Be(400);
    }

    [Fact]
    public void The_panel_is_clamped_to_the_work_area_horizontally()
    {
        PreviewLayout.Place(20, BarBottom, 200, 150, Work, above: true).X.Should().Be(0);
        PixelRect right = PreviewLayout.Place(1900, BarBottom, 200, 150, Work, above: true);
        right.Right.Should().Be(1920);
    }

    [Fact]
    public void A_panel_taller_than_the_space_is_pinned_to_the_top_of_the_work_area()
    {
        PixelRect r = PreviewLayout.Place(500, BarBottom, 200, 2000, Work, above: true);
        r.Y.Should().Be(0);
    }

    [Fact]
    public void A_panel_wider_than_the_work_area_is_pinned_to_its_left_edge()
    {
        PreviewLayout.Place(500, BarBottom, 3000, 150, Work, above: true).X.Should().Be(0);
    }

    [Fact]
    public void Placement_respects_a_work_area_that_does_not_start_at_the_origin()
    {
        var second = new PixelRect(1920, 0, 1920, 1032);
        PixelRect r = PreviewLayout.Place(1930, new PixelRect(1920, 1032, 1920, 48), 200, 150, second, above: true);
        r.X.Should().Be(1920);
        r.Y.Should().Be(1032 - PreviewLayout.Gap - 150);
    }

    [Fact]
    public void The_preview_option_defaults_to_on_and_round_trips()
    {
        var empty = new WidgetInstance { Id = "t", Type = "tasks" };
        WidgetOptions.TaskPreview(empty).Should().BeTrue();
        WidgetOptions.TaskPreview(new WidgetInstance { Id = "t", Type = "tasks", Settings = new Dictionary<string, string> { ["preview"] = "maybe" } }).Should().BeTrue();
        foreach (bool on in new[] { true, false })
        {
            var instance = new WidgetInstance { Id = "t", Type = "tasks", Settings = new Dictionary<string, string> { [WidgetOptions.PreviewKey] = WidgetOptions.PreviewValue(on) } };
            WidgetOptions.TaskPreview(instance).Should().Be(on);
        }
    }
}
