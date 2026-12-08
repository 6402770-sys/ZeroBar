using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class WallpaperTests
{
    private static readonly string[] Images = [@"C:\p\a.jpg", @"C:\p\b.png", @"C:\p\c.bmp"];

    [Theory]
    [InlineData(@"C:\p\a.jpg", true)]
    [InlineData(@"C:\p\A.JPEG", true)]
    [InlineData(@"C:\p\a.png", true)]
    [InlineData(@"C:\p\a.bmp", true)]
    [InlineData(@"C:\p\a.jfif", true)]
    [InlineData(@"C:\p\a.gif", false)]
    [InlineData(@"C:\p\a.webp", false)]
    [InlineData(@"C:\p\jpg", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_the_listed_extensions_are_images(string? path, bool expected) => WallpaperText.IsImage(path).Should().Be(expected);

    [Fact]
    public void Filter_keeps_images_sorted_by_name_ignoring_case()
    {
        WallpaperText.FilterImages([@"C:\p\b.png", @"C:\p\notes.txt", @"C:\p\B2.jpg", @"C:\p\a.jpeg"])
            .Should().Equal(@"C:\p\a.jpeg", @"C:\p\b.png", @"C:\p\B2.jpg");
    }

    [Fact]
    public void Filter_caps_at_500()
    {
        var many = Enumerable.Range(0, 700).Select(i => $@"C:\p\{i:D4}.jpg");
        WallpaperText.FilterImages(many).Should().HaveCount(500).And.StartWith(@"C:\p\0000.jpg");
    }

    [Fact]
    public void Sequential_goes_to_the_next_by_name_and_wraps()
    {
        WallpaperText.NextPick(Images, @"C:\p\a.jpg", WallpaperOrder.Sequential, _ => 0).Should().Be(@"C:\p\b.png");
        WallpaperText.NextPick(Images, @"c:\P\C.BMP", WallpaperOrder.Sequential, _ => 0).Should().Be(@"C:\p\a.jpg");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\elsewhere\z.jpg")]
    public void Sequential_with_an_unknown_current_starts_at_the_first(string? current) =>
        WallpaperText.NextPick(Images, current, WallpaperOrder.Sequential, _ => 2).Should().Be(@"C:\p\a.jpg");

    [Fact]
    public void Random_never_repeats_the_current_one()
    {
        for (int at = 0; at < Images.Length; at++)
            for (int r = 0; r < Images.Length - 1; r++)
                WallpaperText.NextPick(Images, Images[at], WallpaperOrder.Random, max => { max.Should().Be(Images.Length - 1); return r; })
                    .Should().NotBe(Images[at]);
    }

    [Fact]
    public void Random_covers_every_other_image()
    {
        var seen = Enumerable.Range(0, 2).Select(r => WallpaperText.NextPick(Images, @"C:\p\b.png", WallpaperOrder.Random, _ => r)).ToList();
        seen.Should().BeEquivalentTo([@"C:\p\a.jpg", @"C:\p\c.bmp"]);
    }

    [Fact]
    public void Random_with_an_unknown_current_uses_the_whole_list()
    {
        WallpaperText.NextPick(Images, null, WallpaperOrder.Random, max => { max.Should().Be(3); return 2; }).Should().Be(@"C:\p\c.bmp");
    }

    [Fact]
    public void A_single_image_is_always_the_pick_and_an_empty_list_has_none()
    {
        WallpaperText.NextPick([@"C:\p\a.jpg"], @"C:\p\a.jpg", WallpaperOrder.Random, _ => 0).Should().Be(@"C:\p\a.jpg");
        WallpaperText.NextPick([@"C:\p\a.jpg"], @"C:\p\a.jpg", WallpaperOrder.Sequential, _ => 0).Should().Be(@"C:\p\a.jpg");
        WallpaperText.NextPick([], null, WallpaperOrder.Random, _ => 0).Should().BeNull();
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("0", 0)]
    [InlineData("15", 15)]
    [InlineData("30", 30)]
    [InlineData("60", 60)]
    [InlineData("180", 180)]
    [InlineData("1440", 1440)]
    [InlineData("7", 0)]
    [InlineData("-15", 0)]
    [InlineData("abc", 0)]
    public void Interval_accepts_only_the_choices(string? value, int expected) => WallpaperText.ParseInterval(value).Should().Be(expected);

    [Fact]
    public void Interval_labels()
    {
        WallpaperText.IntervalChoices.Select(m => WallpaperText.IntervalLabel(m, Lang.Es)).Should().Equal("Nunca", "15 min", "30 min", "1 h", "3 h", "24 h");
        WallpaperText.IntervalLabel(0, Lang.En).Should().Be("Never");
    }

    [Theory]
    [InlineData(null, WallpaperOrder.Random)]
    [InlineData("random", WallpaperOrder.Random)]
    [InlineData("nonsense", WallpaperOrder.Random)]
    [InlineData("sequential", WallpaperOrder.Sequential)]
    [InlineData(" Sequential ", WallpaperOrder.Sequential)]
    public void Order_defaults_to_random(string? value, WallpaperOrder expected) => WallpaperText.ParseOrder(value).Should().Be(expected);

    [Fact]
    public void Order_round_trips()
    {
        foreach (WallpaperOrder o in Enum.GetValues<WallpaperOrder>()) WallpaperText.ParseOrder(WallpaperText.OrderValue(o)).Should().Be(o);
    }

    [Fact]
    public void Tooltip_shows_the_file_name_and_the_hint()
    {
        WallpaperText.Tooltip(WallpaperFolderState.Ok, @"C:\p\playa.jpg", Lang.Es).Should().Be("Fondo: playa.jpg\nClic: elegir · Rueda: siguiente");
        WallpaperText.Tooltip(WallpaperFolderState.Ok, @"C:\p\playa.jpg", Lang.En).Should().Be("Wallpaper: playa.jpg\nClick: choose · Wheel: next");
        WallpaperText.Tooltip(WallpaperFolderState.Ok, null, Lang.Es).Should().StartWith("Fondo: desconocido");
    }

    [Fact]
    public void Tooltip_and_panel_say_when_the_folder_is_missing_or_empty()
    {
        WallpaperText.Tooltip(WallpaperFolderState.Missing, null, Lang.Es).Should().Contain("no existe");
        WallpaperText.Tooltip(WallpaperFolderState.Empty, null, Lang.En).Should().Contain("No images");
        WallpaperText.PanelMessage(WallpaperFolderState.Missing, Lang.Es).Should().NotBeEmpty();
        WallpaperText.PanelMessage(WallpaperFolderState.Empty, Lang.En).Should().NotBeEmpty();
        WallpaperText.PanelMessage(WallpaperFolderState.Ok, Lang.En).Should().BeEmpty();
    }

    [Fact]
    public void Options_read_from_the_widget_settings_with_defaults()
    {
        var bare = new WidgetInstance { Id = "w1", Type = WidgetTypes.Wallpaper };
        WidgetOptions.WallpaperFolder(bare).Should().Be(WallpaperText.DefaultFolder());
        WidgetOptions.WallpaperInterval(bare).Should().Be(0);
        WidgetOptions.WallpaperOrderOf(bare).Should().Be(WallpaperOrder.Random);

        var set = new WidgetInstance
        {
            Id = "w2",
            Type = WidgetTypes.Wallpaper,
            Settings = new Dictionary<string, string> { [WallpaperText.FolderKey] = @" D:\fondos ", [WallpaperText.IntervalKey] = "60", [WallpaperText.OrderKey] = "sequential" },
        };
        WidgetOptions.WallpaperFolder(set).Should().Be(@"D:\fondos");
        WidgetOptions.WallpaperInterval(set).Should().Be(60);
        WidgetOptions.WallpaperOrderOf(set).Should().Be(WallpaperOrder.Sequential);
    }

    [Fact]
    public void Widget_is_registered_with_a_unique_glyph()
    {
        WidgetTypes.All.Should().Contain(WidgetTypes.Wallpaper);
        WidgetCatalog.Name(WidgetTypes.Wallpaper).Should().NotBe(WidgetTypes.Wallpaper);
        WidgetCatalog.Glyph(WidgetTypes.Wallpaper).Should().Be(WallpaperText.CatalogGlyph).And.NotBeEmpty();
        WidgetTypes.All.Where(t => WidgetCatalog.Glyph(t) == WallpaperText.CatalogGlyph).Should().Equal(WidgetTypes.Wallpaper);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Wallpaper, 48).Should().BeGreaterThan(0);
    }
}
