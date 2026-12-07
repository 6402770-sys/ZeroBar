using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class AppLauncherTests
{
    private static LauncherItem Item(string n) => new(n, @"C:\x\" + n + ".exe", "");

    [Theory]
    [InlineData("https://example.com", LauncherKind.Url)]
    [InlineData("mailto:a@b.c", LauncherKind.Url)]
    [InlineData("ms-settings:display", LauncherKind.Url)]
    [InlineData(@"C:\Windows\notepad.exe", LauncherKind.Program)]
    [InlineData(@"D:\x\y.LNK", LauncherKind.Program)]
    [InlineData(@"\\srv\share\t.cmd", LauncherKind.Program)]
    [InlineData("notepad", LauncherKind.Command)]
    [InlineData("wt -d .", LauncherKind.Command)]
    [InlineData("", LauncherKind.Command)]
    public void Kind_is_derived_from_the_target(string target, LauncherKind kind) =>
        AppLauncherText.KindOf(target).Should().Be(kind);

    [Fact]
    public void An_existing_file_with_another_extension_is_a_program()
    {
        AppLauncherText.KindOf(@"C:\docs\a.pdf", _ => true).Should().Be(LauncherKind.Program);
        AppLauncherText.KindOf(@"C:\docs\a.pdf", _ => false).Should().Be(LauncherKind.Command);
    }

    [Theory]
    [InlineData(@"C:\Program Files\App\Tool.exe", "Tool")]
    [InlineData("https://www.example.com/path?q=1", "example.com")]
    [InlineData("https://docs.example.com", "docs.example.com")]
    [InlineData("ms-settings:display", "ms-settings")]
    [InlineData("calc.exe", "calc")]
    [InlineData("wt -d .", "wt")]
    public void Default_name_comes_from_the_target(string target, string expected) =>
        AppLauncherText.DefaultName(target).Should().Be(expected);

    [Fact]
    public void Serialize_and_parse_round_trip()
    {
        var items = new[] { new LauncherItem("A", @"C:\a.exe", "-x"), new LauncherItem("B", "https://b.com", "") };
        string json = AppLauncherText.Serialize(items);
        json.Should().Contain("\"name\":\"A\"").And.Contain("\"target\"").And.Contain("\"args\":\"-x\"");
        AppLauncherText.Parse(json).Should().Equal(items);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"a\":1}")]
    public void Parse_of_garbage_is_empty(string? json) => AppLauncherText.Parse(json).Should().BeEmpty();

    [Fact]
    public void Parse_skips_bad_entries_and_limits_lengths()
    {
        string json = $"[1, null, {{\"name\":\"x\"}}, {{\"name\":\"{new string('n', 100)}\",\"target\":\"{new string('t', 2000)}\"}}, {{\"target\":\"https://www.a.com\"}}]";
        var items = AppLauncherText.Parse(json);
        items.Should().HaveCount(2);
        items[0].Name.Should().HaveLength(AppLauncherText.MaxName);
        items[0].Target.Should().HaveLength(AppLauncherText.MaxTarget);
        items[1].Name.Should().Be("a.com");
    }

    [Fact]
    public void Parse_keeps_at_most_twelve()
    {
        string json = "[" + string.Join(",", Enumerable.Range(0, 20).Select(i => $"{{\"name\":\"n{i}\",\"target\":\"t{i}\"}}")) + "]";
        AppLauncherText.Parse(json).Should().HaveCount(AppLauncherText.MaxItems);
    }

    [Fact]
    public void Add_uses_default_name_ignores_empty_target_and_respects_the_maximum()
    {
        var one = AppLauncherText.Add([], "", @"C:\a\b.exe");
        one.Should().ContainSingle().Which.Name.Should().Be("b");
        AppLauncherText.Add(one, "x", "  ").Should().BeSameAs(one);
        var full = Enumerable.Range(0, 12).Select(i => Item("n" + i)).ToList();
        AppLauncherText.IsFull(full).Should().BeTrue();
        AppLauncherText.Add(full, "z", "t").Should().BeSameAs(full);
    }

    [Fact]
    public void Remove_and_move_edit_the_list()
    {
        var items = new[] { Item("a"), Item("b"), Item("c") };
        AppLauncherText.Remove(items, 1).Select(i => i.Name).Should().Equal("a", "c");
        AppLauncherText.Remove(items, 5).Should().BeSameAs(items);
        AppLauncherText.Move(items, 0, 1).Select(i => i.Name).Should().Equal("b", "a", "c");
        AppLauncherText.Move(items, 2, -2).Select(i => i.Name).Should().Equal("c", "a", "b");
        AppLauncherText.Move(items, 0, -1).Should().BeSameAs(items);
        AppLauncherText.Move(items, 2, 1).Should().BeSameAs(items);
    }

    [Fact]
    public void SplitCommand_separates_program_and_arguments()
    {
        AppLauncherText.SplitCommand("notepad", "").Should().Be(("notepad", ""));
        AppLauncherText.SplitCommand("wt -d .", "").Should().Be(("wt", "-d ."));
        AppLauncherText.SplitCommand("\"C:\\a b\\x.exe\" /s", "").Should().Be((@"C:\a b\x.exe", "/s"));
        AppLauncherText.SplitCommand("wt -d .", "-x").Should().Be(("wt -d .", "-x"));
    }

    [Fact]
    public void Widget_reads_items_from_its_settings_and_is_registered()
    {
        var items = new[] { Item("a") };
        var widget = new WidgetInstance { Id = "apps", Type = WidgetTypes.Apps, Settings = new Dictionary<string, string> { [AppLauncherText.ItemsKey] = WidgetOptions.LauncherItemsValue(items) } };
        WidgetOptions.LauncherItems(widget).Should().Equal(items);
        WidgetOptions.LauncherItems(new WidgetInstance { Id = "x", Type = WidgetTypes.Apps }).Should().BeEmpty();
        WidgetTypes.All.Should().Contain(WidgetTypes.Apps);
        WidgetCatalog.Name(WidgetTypes.Apps).Should().NotBeNullOrEmpty();
        WidgetCatalog.Glyph(WidgetTypes.Apps).Should().Be(AppLauncherText.CatalogGlyph);
    }

    [Fact]
    public void Empty_tip_is_bilingual()
    {
        AppLauncherText.EmptyTip(ZeroBar.Core.Localization.Lang.Es).Should().Contain("Configuración");
        AppLauncherText.EmptyTip(ZeroBar.Core.Localization.Lang.En).Should().Contain("Settings");
    }
}
