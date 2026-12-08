using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class VsCodeTests
{
    private static string Fixture() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "vscode-recents.json"));

    [Fact]
    public void Parses_the_fixture_in_order_and_skips_malformed_entries()
    {
        IReadOnlyList<VsCodeRecent> items = VsCodeText.Parse(Fixture(), 50);
        items.Select(i => i.Name).Should().Equal("x", "notas de prueba.md", "mi-app", "api", "site", "docs", "ultimo");
    }

    [Fact]
    public void Local_folder_file_and_workspace()
    {
        IReadOnlyList<VsCodeRecent> items = VsCodeText.Parse(Fixture(), 50);
        items[0].Should().Be(new VsCodeRecent(VsCodeKind.Folder, "file:///c%3A/proj/x", "x", @"C:\proj\x", false));
        items[1].Should().Be(new VsCodeRecent(VsCodeKind.File, "file:///c%3A/Users/ana/Documents/notas%20de%20prueba.md", "notas de prueba.md", @"C:\Users\ana\Documents\notas de prueba.md", false));
        items[2].Should().Be(new VsCodeRecent(VsCodeKind.Workspace, "file:///d%3A/work/mi-app.code-workspace", "mi-app", @"D:\work\mi-app.code-workspace", false));
    }

    [Fact]
    public void Remote_entries_show_the_authority_and_the_remote_path()
    {
        IReadOnlyList<VsCodeRecent> items = VsCodeText.Parse(Fixture(), 50);
        items[3].Should().Be(new VsCodeRecent(VsCodeKind.Folder, "vscode-remote://ssh-remote%2Bdev-box/home/ana/api", "api", "ssh-remote+dev-box · /home/ana/api", true));
        items[4].Detail.Should().Be("wsl+Ubuntu · /home/ana/site"); // sin remoteAuthority: sale de la URI
        items[4].Remote.Should().BeTrue();
    }

    [Fact]
    public void Network_share_and_trailing_slash()
    {
        IReadOnlyList<VsCodeRecent> items = VsCodeText.Parse(Fixture(), 50);
        items[5].Detail.Should().Be(@"\\server\share\docs");
        items[6].Name.Should().Be("ultimo");
        items[6].Detail.Should().Be(@"C:\proj\ultimo\");
    }

    [Fact]
    public void Max_caps_the_list()
    {
        VsCodeText.Parse(Fixture(), 3).Select(i => i.Name).Should().Equal("x", "notas de prueba.md", "mi-app");
        VsCodeText.Parse(Fixture(), 0).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"entries\": 3}")]
    [InlineData("{\"entries\": []}")]
    public void Bad_or_empty_json_gives_no_recents(string? json) => VsCodeText.Parse(json, 15).Should().BeEmpty();

    [Fact]
    public void Launch_arguments_are_a_list_per_kind()
    {
        IReadOnlyList<VsCodeRecent> items = VsCodeText.Parse(Fixture(), 50);
        VsCodeText.LaunchArguments(items[0]).Should().Equal("--folder-uri", "file:///c%3A/proj/x");
        VsCodeText.LaunchArguments(items[1]).Should().Equal("--file-uri", "file:///c%3A/Users/ana/Documents/notas%20de%20prueba.md");
        VsCodeText.LaunchArguments(items[2]).Should().Equal("--file-uri", "file:///d%3A/work/mi-app.code-workspace");
        VsCodeText.NewWindowArguments.Should().Equal("--new-window");
    }

    [Fact]
    public void Glyph_by_kind_and_remote()
    {
        IReadOnlyList<VsCodeRecent> items = VsCodeText.Parse(Fixture(), 50);
        VsCodeText.Glyph(items[0]).Should().Be(VsCodeText.FolderGlyph);
        VsCodeText.Glyph(items[1]).Should().Be(VsCodeText.FileGlyph);
        VsCodeText.Glyph(items[2]).Should().Be(VsCodeText.WorkspaceGlyph);
        VsCodeText.Glyph(items[3]).Should().Be(VsCodeText.RemoteGlyph);
        new[] { VsCodeText.FolderGlyph, VsCodeText.FileGlyph, VsCodeText.WorkspaceGlyph, VsCodeText.RemoteGlyph }.Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(null, 15)]
    [InlineData("10", 10)]
    [InlineData("15", 15)]
    [InlineData("25", 25)]
    [InlineData("50", 50)]
    [InlineData("20", 15)]
    [InlineData("-1", 15)]
    [InlineData("x", 15)]
    public void Max_accepts_only_the_choices(string? value, int expected) => VsCodeText.ParseMax(value).Should().Be(expected);

    [Fact]
    public void Option_is_read_from_the_widget_settings()
    {
        WidgetOptions.VsCodeMax(new WidgetInstance { Id = "v1", Type = WidgetTypes.VsCode }).Should().Be(15);
        WidgetOptions.VsCodeMax(new WidgetInstance { Id = "v2", Type = WidgetTypes.VsCode, Settings = new Dictionary<string, string> { [VsCodeText.MaxKey] = "25" } }).Should().Be(25);
    }

    [Fact]
    public void Texts_are_bilingual()
    {
        VsCodeText.CellTip(Lang.Es).Should().Be("VS Code: recientes");
        VsCodeText.NotFoundTip(Lang.Es).Should().Be("No se encontró VS Code");
        VsCodeText.EmptyText(Lang.Es).Should().Be("Sin recientes");
        VsCodeText.EmptyText(Lang.En).Should().NotBe(VsCodeText.EmptyText(Lang.Es));
    }

    [Fact]
    public void Widget_is_registered_with_a_unique_glyph()
    {
        WidgetTypes.All.Should().Contain(WidgetTypes.VsCode);
        WidgetCatalog.Name(WidgetTypes.VsCode).Should().NotBeNullOrWhiteSpace();
        WidgetCatalog.Glyph(WidgetTypes.VsCode).Should().Be(VsCodeText.CatalogGlyph).And.NotBeEmpty();
        WidgetTypes.All.Where(t => WidgetCatalog.Glyph(t) == VsCodeText.CatalogGlyph).Should().Equal(WidgetTypes.VsCode);
        BarPreviewLayout.ApproxWidth(WidgetTypes.VsCode, 48).Should().BeGreaterThan(0);
    }
}
