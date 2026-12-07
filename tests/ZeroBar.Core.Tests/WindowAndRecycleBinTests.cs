using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class ForegroundRulesTests
{
    private const long Visible = ForegroundRules.WsVisible;

    private static ForegroundWindowFacts Window(string cls = "Notepad", long style = Visible, long exStyle = 0, bool cloaked = false, bool own = false, bool ownedByOwn = false) =>
        new(cls, style, exStyle, cloaked, own, ownedByOwn);

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    [InlineData("shell_traywnd")]
    public void Desktop_and_taskbars_clear_the_target(string cls) =>
        ForegroundRules.Decide(Window(cls)).Should().Be(ForegroundDecision.Clear);

    [Fact]
    public void A_normal_visible_window_is_tracked() =>
        ForegroundRules.Decide(Window()).Should().Be(ForegroundDecision.Track);

    [Fact]
    public void Own_windows_and_windows_owned_by_us_are_ignored()
    {
        ForegroundRules.Decide(Window(own: true)).Should().Be(ForegroundDecision.Keep);
        ForegroundRules.Decide(Window(ownedByOwn: true)).Should().Be(ForegroundDecision.Keep);
    }

    [Fact]
    public void Invisible_cloaked_and_tool_windows_are_ignored()
    {
        ForegroundRules.Decide(Window(style: 0)).Should().Be(ForegroundDecision.Keep);
        ForegroundRules.Decide(Window(cloaked: true)).Should().Be(ForegroundDecision.Keep);
        ForegroundRules.Decide(Window(exStyle: ForegroundRules.WsExToolWindow)).Should().Be(ForegroundDecision.Keep);
    }

    [Fact]
    public void A_tool_window_that_asks_for_the_taskbar_still_counts()
    {
        ForegroundRules.IsToolWindow(ForegroundRules.WsExToolWindow | ForegroundRules.WsExAppWindow).Should().BeFalse();
        ForegroundRules.Decide(Window(exStyle: ForegroundRules.WsExToolWindow | ForegroundRules.WsExAppWindow)).Should().Be(ForegroundDecision.Track);
    }

    [Fact]
    public void Shell_class_wins_over_own_process()
    {
        // La barra de Windows no es nuestra, pero el orden de las reglas no depende de quién la creó.
        ForegroundRules.Decide(Window("Shell_TrayWnd", own: true)).Should().Be(ForegroundDecision.Clear);
    }

    [Fact]
    public void Style_helpers_read_the_caption_boxes()
    {
        ForegroundRules.HasMinimizeBox(ForegroundRules.WsMinimizeBox | Visible).Should().BeTrue();
        ForegroundRules.HasMinimizeBox(Visible).Should().BeFalse();
        ForegroundRules.HasMaximizeBox(ForegroundRules.WsMaximizeBox).Should().BeTrue();
        ForegroundRules.HasMaximizeBox(ForegroundRules.WsMinimizeBox).Should().BeFalse();
    }
}

public class WindowTitleTextTests
{
    private static ForegroundWindowSnapshot Win(string title) => new(0x1234, title, true, true, false);

    [Fact]
    public void Cell_shows_the_title_or_the_desktop_placeholder()
    {
        WindowTitleText.CellText(Win("Documento - Bloc de notas"), Lang.Es).Should().Be("Documento - Bloc de notas");
        WindowTitleText.CellText(ForegroundWindowSnapshot.None, Lang.Es).Should().Be("Escritorio");
        WindowTitleText.CellText(ForegroundWindowSnapshot.None, Lang.En).Should().Be("Desktop");
        WindowTitleText.IsPlaceholder(ForegroundWindowSnapshot.None).Should().BeTrue();
        WindowTitleText.IsPlaceholder(Win("x")).Should().BeFalse();
    }

    [Fact]
    public void Title_is_one_line_and_an_untitled_window_gets_a_dash()
    {
        WindowTitleText.Clean("  a\r\n  b\tc  ").Should().Be("a b c");
        WindowTitleText.Clean("   ").Should().BeEmpty();
        WindowTitleText.Clean(null).Should().BeEmpty();
        WindowTitleText.CellText(Win(""), Lang.En).Should().Be("—");
    }

    [Fact]
    public void Tooltip_is_the_full_title_without_trimming()
    {
        string long_ = new string('a', 300);
        WindowTitleText.Tooltip(Win(long_), Lang.Es).Should().Be(long_);
        WindowTitleText.Tooltip(ForegroundWindowSnapshot.None, Lang.En).Should().Be("Desktop");
    }

    [Fact]
    public void Width_option_accepts_only_the_offered_values_and_defaults_to_240()
    {
        WidgetInstance Make(string? value) => new() { Id = "a", Type = WidgetTypes.WinTitle, Settings = value is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["width"] = value } };
        WidgetOptions.TitleWidth(Make(null)).Should().Be(240);
        WidgetOptions.TitleWidth(Make("160")).Should().Be(160);
        WidgetOptions.TitleWidth(Make(" 320 ")).Should().Be(320);
        WidgetOptions.TitleWidth(Make("200")).Should().Be(240);
        WidgetOptions.TitleWidth(Make("-160")).Should().Be(240);
        WidgetOptions.TitleWidth(Make("abc")).Should().Be(240);
        WidgetOptions.TitleWidthValue(320).Should().Be("320");
        WidgetOptions.TitleWidthValue(999).Should().Be("240");
        WindowTitleText.Widths.Should().Equal(160, 240, 320);
    }
}

public class WindowControlsTextTests
{
    private static ForegroundWindowSnapshot Win(bool min = true, bool max = true, bool maximized = false) => new(1, "t", min, max, maximized);

    [Fact]
    public void Glyphs_follow_the_maximized_state()
    {
        WindowControlsText.Glyph(WindowControl.Minimize, false).Should().Be("");
        WindowControlsText.Glyph(WindowControl.Maximize, false).Should().Be("");
        WindowControlsText.Glyph(WindowControl.Maximize, true).Should().Be("");
        WindowControlsText.Glyph(WindowControl.Close, true).Should().Be("");
    }

    [Fact]
    public void Tooltips_are_bilingual_and_maximize_becomes_restore()
    {
        WindowControlsText.Tooltip(WindowControl.Minimize, false, Lang.Es).Should().Be("Minimizar");
        WindowControlsText.Tooltip(WindowControl.Maximize, false, Lang.Es).Should().Be("Maximizar");
        WindowControlsText.Tooltip(WindowControl.Maximize, true, Lang.Es).Should().Be("Restaurar");
        WindowControlsText.Tooltip(WindowControl.Close, false, Lang.Es).Should().Be("Cerrar");
        WindowControlsText.Tooltip(WindowControl.Minimize, false, Lang.En).Should().Be("Minimize");
        WindowControlsText.Tooltip(WindowControl.Maximize, true, Lang.En).Should().Be("Restore");
        WindowControlsText.Tooltip(WindowControl.Close, false, Lang.En).Should().Be("Close");
    }

    [Fact]
    public void Buttons_are_disabled_without_a_window_or_without_the_style_box()
    {
        foreach (WindowControl c in Enum.GetValues<WindowControl>()) WindowControlsText.IsEnabled(c, ForegroundWindowSnapshot.None).Should().BeFalse();
        WindowControlsText.IsEnabled(WindowControl.Minimize, Win(min: false)).Should().BeFalse();
        WindowControlsText.IsEnabled(WindowControl.Maximize, Win(max: false)).Should().BeFalse();
        WindowControlsText.IsEnabled(WindowControl.Close, Win(min: false, max: false)).Should().BeTrue();
        WindowControlsText.IsEnabled(WindowControl.Minimize, Win()).Should().BeTrue();
    }

    [Fact]
    public void Commands_are_the_syscommands_and_maximize_toggles()
    {
        WindowControlsText.Command(WindowControl.Minimize, false).Should().Be(0xF020);
        WindowControlsText.Command(WindowControl.Maximize, false).Should().Be(0xF030);
        WindowControlsText.Command(WindowControl.Maximize, true).Should().Be(0xF120);
        WindowControlsText.Command(WindowControl.Close, false).Should().Be(0xF060);
    }
}

public class RecycleBinTextTests
{
    [Fact]
    public void Tooltip_has_count_and_size_or_says_empty()
    {
        var full = new RecycleBinSnapshot(true, 12, 340UL * 1024 * 1024);
        RecycleBinText.Tooltip(full, Lang.Es).Should().Be("Papelera: 12 elementos · 340 MB");
        RecycleBinText.Tooltip(full, Lang.En).Should().Be("Recycle Bin: 12 items · 340 MB");
        RecycleBinText.Tooltip(new RecycleBinSnapshot(true, 1, 2048), Lang.Es).Should().Be("Papelera: 1 elemento · 2 KB");
        RecycleBinText.Tooltip(new RecycleBinSnapshot(true, 1, 2048), Lang.En).Should().Be("Recycle Bin: 1 item · 2 KB");
        RecycleBinText.Tooltip(new RecycleBinSnapshot(true, 0, 0), Lang.Es).Should().Be("Papelera vacía");
        RecycleBinText.Tooltip(new RecycleBinSnapshot(true, 0, 0), Lang.En).Should().Be("Recycle Bin is empty");
        RecycleBinText.Tooltip(RecycleBinSnapshot.Unknown, Lang.Es).Should().Be("Papelera");
    }

    [Fact]
    public void Cell_is_dimmed_when_empty_or_unknown()
    {
        RecycleBinText.IsDimmed(new RecycleBinSnapshot(true, 3, 10)).Should().BeFalse();
        RecycleBinText.IsDimmed(new RecycleBinSnapshot(true, 0, 0)).Should().BeTrue();
        RecycleBinText.IsDimmed(RecycleBinSnapshot.Unknown).Should().BeTrue();
        RecycleBinSnapshot.Unknown.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void Panel_lines_are_count_and_gray_size()
    {
        var snapshot = new RecycleBinSnapshot(true, 12, 340UL * 1024 * 1024);
        RecycleBinText.PanelCount(snapshot, Lang.Es).Should().Be("12 elementos");
        RecycleBinText.PanelSize(snapshot, Lang.Es).Should().Be("340 MB");
        RecycleBinText.PanelCount(new RecycleBinSnapshot(true, 0, 0), Lang.Es).Should().Be("Vacía");
        RecycleBinText.PanelCount(new RecycleBinSnapshot(true, 0, 0), Lang.En).Should().Be("Empty");
        RecycleBinText.PanelSize(new RecycleBinSnapshot(true, 0, 0), Lang.Es).Should().BeEmpty();
        RecycleBinText.Glyph.Should().Be("");
        RecycleBinText.CoalesceMs.Should().Be(500);
    }
}

public class T15c1RegistrationTests
{
    [Fact]
    public void New_types_are_known_catalog_types_with_names_and_glyphs()
    {
        foreach (string type in new[] { "wintitle", "wincontrols", "recyclebin" })
        {
            WidgetTypes.IsKnown(type).Should().BeTrue();
            WidgetTypes.All.Should().Contain(type);
            WidgetTypes.IsRepeatable(type).Should().BeFalse();
            WidgetCatalog.Name(type).Should().NotBeNullOrWhiteSpace().And.NotBe(type);
            WidgetCatalog.Glyph(type).Should().NotBeEmpty();
        }
        WidgetCatalog.Glyph(WidgetTypes.RecycleBin).Should().Be("");
    }

    [Fact]
    public void Preview_gives_the_new_types_a_width()
    {
        foreach (string type in new[] { WidgetTypes.WinTitle, WidgetTypes.WinControls, WidgetTypes.RecycleBin }) BarPreviewLayout.ApproxWidth(type, 48).Should().BeGreaterThan(0);
    }
}
