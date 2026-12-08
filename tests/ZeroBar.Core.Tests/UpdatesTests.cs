using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class WingetTableTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public void Parses_the_real_output_captured_in_the_spike()
    {
        IReadOnlyList<WingetPackage> rows = WingetTable.Parse(Fixture("winget-upgrade.txt"));
        rows.Should().HaveCount(8);
        rows[0].Should().Be(new WingetPackage("App Installer", "Microsoft.AppInstaller", "1.29.379.0", "1.29.380", "winget"));
        rows[1].Should().Be(new WingetPackage("Chromium", "Hibbiki.Chromium", "158.0.8127.37", "158.0.8127.108", "winget"));
        rows[5].Name.Should().Be("Microsoft Visual C++ v14 Redistributable (x64) - 14.50.35719");
        rows[5].Id.Should().Be("Microsoft.VCRedist.2015+.x64");
        rows[7].Should().Be(new WingetPackage("Terminal Windows", "Microsoft.WindowsTerminal", "1.24.11911.0", "1.25.3131.0", "winget"));
    }

    [Fact]
    public void Fixture_survives_either_line_ending_and_the_byte_order_mark()
    {
        string text = Fixture("winget-upgrade.txt");
        string lf = text.Replace("\r\n", "\n");
        WingetTable.Parse(lf).Should().HaveCount(8);
        WingetTable.Parse("﻿" + lf.TrimStart('﻿')).Should().HaveCount(8);
    }

    // Columnas de 26, 37, 12 y 12 caracteres, como las arma winget (cada una con su espacio de separación).
    private static string Line(string name, string id, string version, string available, string source) =>
        name.PadRight(26) + id.PadRight(37) + version.PadRight(12) + available.PadRight(12) + source + "\r\n";

    private static readonly string Table =
        Line("Name", "Id", "Version", "Available", "Source") +
        new string('-', 100) + "\r\n" +
        Line("Steam", "ARP\\Machine\\X64\\Steam App 431960", "< 1.2.3", "1.3.0", "winget") +
        Line("Una app con un nombre la…", "Vendor.Longer", "Unknown", "2.0", "msstore") +
        Line("Sin origen", "Vendor.NoSource", "1.0", "1.1", "") +
        "3 upgrades available.\r\n";

    [Fact]
    public void Cuts_by_column_position_so_ids_with_spaces_and_odd_versions_survive()
    {
        IReadOnlyList<WingetPackage> rows = WingetTable.Parse(Table);
        rows.Should().HaveCount(3);
        rows[0].Id.Should().Be("ARP\\Machine\\X64\\Steam App 431960");
        rows[0].Version.Should().Be("< 1.2.3");
        rows[0].Available.Should().Be("1.3.0");
        rows[1].Name.Should().Be("Una app con un nombre la…");
        rows[1].Version.Should().Be("Unknown");
        rows[1].Source.Should().Be("msstore");
        rows[2].Source.Should().BeEmpty();
    }

    [Fact]
    public void Header_text_is_never_compared_so_other_languages_parse_the_same()
    {
        string es = Table.Replace("Name   ", "Nombre ").Replace("Available   ", "Disponible  ").Replace("Source", "Origen").Replace("3 upgrades available.", "3 actualizaciones disponibles.");
        WingetTable.Parse(es).Should().HaveCount(3);
    }

    [Fact]
    public void Reads_a_second_table_for_packages_that_need_an_explicit_target()
    {
        string text = Table + "\r\nThe following packages have an upgrade available, but require explicit targeting for upgrade:\r\n" +
            "Name     Id            Version Available Source\r\n" +
            "---------------------------------------------\r\n" +
            "Pinned   Vendor.Pin    1.0     2.0       winget\r\n" +
            "1 package(s) require explicit targeting for upgrade.\r\n";
        IReadOnlyList<WingetPackage> rows = WingetTable.Parse(text);
        rows.Should().HaveCount(4);
        rows[3].Should().Be(new WingetPackage("Pinned", "Vendor.Pin", "1.0", "2.0", "winget"));
    }

    [Fact]
    public void Keeps_only_what_follows_the_last_carriage_return_of_a_line_spinner_rewrite()
    {
        string text = "   -\r   \\\r   |\r" + Table;
        WingetTable.Parse(text).Should().HaveCount(3);
        WingetTable.Parse("  - \r  \\ \r" + Table.Replace("Name  ", "\r  - \rName  ")).Should().HaveCount(3);
    }

    [Fact]
    public void Drops_a_row_whose_wide_name_shifted_the_columns()
    {
        string text =
            "Name                     Id                                  Version     Available   Source\r\n" +
            "-------------------------------------------------------------------------------------------\r\n" +
            "日本語のアプリケーション名前でございます Vendor.Wide                    1.0         1.1         winget\r\n" +
            "Normal                   Vendor.Normal                       1.0         1.1         winget\r\n";
        IReadOnlyList<WingetPackage> rows = WingetTable.Parse(text);
        rows.Should().ContainSingle().Which.Id.Should().Be("Vendor.Normal");
    }

    [Theory]
    [InlineData("")]
    [InlineData("No installed package found matching input criteria.")]
    [InlineData("Name Id\r\n--------------------\r\nA B\r\n")] // pocas columnas: no es la tabla de upgrade
    public void No_table_means_no_rows(string text) => WingetTable.Parse(text).Should().BeEmpty();

    [Fact]
    public void Null_is_empty() => WingetTable.Parse(null).Should().BeEmpty();
}

public class ScoopVersionTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.3", 0)]
    [InlineData("1.2.3", "1.2.4", -1)]
    [InlineData("1.10.0", "1.9.9", 1)]
    [InlineData("1.0", "1.0.0", 0)]
    [InlineData("1.0", "1.0.1", -1)]
    [InlineData("1.0-beta", "1.0", -1)]
    [InlineData("1.0", "1.0-beta", 1)]
    [InlineData("1.0-beta", "1.0-rc", -1)]
    [InlineData("1.0rc1", "1.0rc2", -1)]
    [InlineData("v2.0", "2.0", 0)]
    [InlineData("2024.05.01", "2024.5.1", 0)]
    [InlineData("10", "9", 1)]
    [InlineData("007", "7", 0)]
    [InlineData("1.2.3-BETA", "1.2.3-beta", 0)]
    public void Compare_orders_versions_by_segments(string a, string b, int expected)
    {
        ScoopVersions.Compare(a, b).Should().Be(expected);
        ScoopVersions.Compare(b, a).Should().Be(-expected);
    }

    [Theory]
    [InlineData("1.2.3", "1.2.4", true)]
    [InlineData("1.2.3", "1.2.3", false)]
    [InlineData("2.0", "1.9", true)]            // distinta (Scoop también la marca)
    [InlineData("1.0", "1.0.0", false)]
    [InlineData("nightly-20260101", "nightly-20260102", false)]
    [InlineData("1.2.3", "nightly", false)]
    [InlineData("", "1.0", false)]
    [InlineData("1.0", null, false)]
    [InlineData(null, null, false)]
    public void IsOutdated_means_a_different_comparable_version(string? installed, string? latest, bool expected) =>
        ScoopVersions.IsOutdated(installed, latest).Should().Be(expected);

    [Fact]
    public void ReadVersion_reads_the_version_field_tolerantly()
    {
        ScoopVersions.ReadVersion("{ \"version\": \"2.56.1\", \"homepage\": \"x\" }").Should().Be("2.56.1");
        ScoopVersions.ReadVersion("{ \"version\": 7 }").Should().Be("7");
        ScoopVersions.ReadVersion("{ // comentario\n \"version\": \"1.0\", }").Should().Be("1.0");
        ScoopVersions.ReadVersion("{ \"homepage\": \"x\" }").Should().BeNull();
        ScoopVersions.ReadVersion("{ \"version\": \"\" }").Should().BeNull();
        ScoopVersions.ReadVersion("[1,2]").Should().BeNull();
        ScoopVersions.ReadVersion("no es json").Should().BeNull();
        ScoopVersions.ReadVersion(null).Should().BeNull();
    }

    [Fact]
    public void ReadInstall_gives_bucket_and_hold()
    {
        ScoopVersions.ReadInstall("{ \"bucket\": \"main\", \"architecture\": \"64bit\" }").Should().Be(("main", false));
        ScoopVersions.ReadInstall("{ \"bucket\": \"extras\", \"hold\": true }").Should().Be(("extras", true));
        ScoopVersions.ReadInstall("{ \"url\": \"https://x/y.json\" }").Should().Be((null, false));
        ScoopVersions.ReadInstall("{ \"bucket\": 3, \"hold\": \"true\" }").Should().Be((null, false));
        ScoopVersions.ReadInstall("roto").Should().Be((null, false));
        ScoopVersions.ReadInstall(null).Should().Be((null, false));
    }

    [Theory]
    [InlineData("main", true)]
    [InlineData("scoop-extras", true)]
    [InlineData("..", false)]
    [InlineData("a\\b", false)]
    [InlineData("a/b", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Path_parts_cannot_escape_their_folder(string? name, bool expected) => ScoopVersions.IsSafePathPart(name).Should().Be(expected);
}

public class UpdatesStatusTests
{
    private static UpdateEntry Sw(UpdateSourceKind k, string name, string? from = null, string? to = null) => new(k, name, name, from, to);

    private static UpdateEntry Driver(string name) => new(UpdateSourceKind.Windows, name, name, Optional: true);

    private static UpdatesSnapshot Snap(params UpdateSourceResult[] sources) => new(sources, new DateTimeOffset(2026, 12, 7, 14, 5, 0, TimeSpan.FromHours(-3)), false);

    private static UpdateSourceResult Ok(UpdateSourceKind k, params UpdateEntry[] items) => UpdateSourceResult.Ok(k, items);

    private static UpdatesSnapshot Typical() => Snap(
        Ok(UpdateSourceKind.Windows, Sw(UpdateSourceKind.Windows, "2026-12 Cumulative Update"), Driver("ViewSonic - Monitor")),
        Ok(UpdateSourceKind.Winget, Sw(UpdateSourceKind.Winget, "Git", "2.56.1", "2.56.1.2"), Sw(UpdateSourceKind.Winget, "GitHub CLI", "2.106.0", "2.106.1"), Sw(UpdateSourceKind.Winget, "Chromium"), Sw(UpdateSourceKind.Winget, "IDM")),
        UpdateSourceResult.NotInstalled(UpdateSourceKind.Scoop));

    [Fact]
    public void Count_is_software_only_and_optional_drivers_are_listed_apart()
    {
        UpdatesSnapshot s = Typical();
        s.Count.Should().Be(5);
        s.CountOf(UpdateSourceKind.Windows).Should().Be(1);
        s.CountOf(UpdateSourceKind.Winget).Should().Be(4);
        s.CountOf(UpdateSourceKind.Scoop).Should().Be(0);
        s.OptionalItems.Should().ContainSingle().Which.Name.Should().Be("ViewSonic - Monitor");
        s.SoftwareOf(UpdateSourceKind.Windows).Should().ContainSingle().Which.Optional.Should().BeFalse();
    }

    [Fact]
    public void Tooltip_lists_the_sources_with_pending_updates()
    {
        UpdatesText.Tooltip(Typical(), Lang.Es).Should().Be("5 actualizaciones: Windows 1 · winget 4");
        UpdatesText.Tooltip(Typical(), Lang.En).Should().Be("5 updates: Windows 1 · winget 4");
        UpdatesText.Tooltip(Snap(Ok(UpdateSourceKind.Winget, Sw(UpdateSourceKind.Winget, "Git"))), Lang.Es).Should().Be("1 actualización: winget 1");
        UpdatesText.Tooltip(Snap(Ok(UpdateSourceKind.Winget, Sw(UpdateSourceKind.Winget, "Git"))), Lang.En).Should().Be("1 update: winget 1");
    }

    [Fact]
    public void Tooltip_when_up_to_date_mentions_optional_updates()
    {
        UpdatesText.Tooltip(Snap(Ok(UpdateSourceKind.Windows)), Lang.Es).Should().Be("Todo al día");
        UpdatesText.Tooltip(Snap(Ok(UpdateSourceKind.Windows)), Lang.En).Should().Be("Everything is up to date");
        UpdatesText.Tooltip(Snap(Ok(UpdateSourceKind.Windows, Driver("D"))), Lang.Es).Should().Be("Todo al día · 1 opcional");
        UpdatesText.Tooltip(Snap(Ok(UpdateSourceKind.Windows, Driver("D"), Driver("E"))), Lang.Es).Should().Be("Todo al día · 2 opcionales");
        UpdatesText.Tooltip(Snap(Ok(UpdateSourceKind.Windows, Driver("D"))), Lang.En).Should().Be("Everything is up to date · 1 optional");
    }

    [Fact]
    public void Count_text_is_empty_at_zero_and_caps_at_99()
    {
        UpdatesText.CountText(UpdatesSnapshot.Empty).Should().BeEmpty();
        UpdatesText.CountText(Snap(Ok(UpdateSourceKind.Windows, Driver("D")))).Should().BeEmpty(); // las opcionales no cuentan
        UpdatesText.CountText(Typical()).Should().Be("5");
        UpdateEntry[] many = [.. Enumerable.Range(0, 120).Select(i => Sw(UpdateSourceKind.Winget, "p" + i))];
        UpdatesText.CountText(Snap(Ok(UpdateSourceKind.Winget, many))).Should().Be("99+");
    }

    [Fact]
    public void Error_only_means_checked_and_no_source_answered()
    {
        UpdatesSnapshot failed = Snap(UpdateSourceResult.Failed(UpdateSourceKind.Windows), UpdateSourceResult.Failed(UpdateSourceKind.Winget), UpdateSourceResult.NotInstalled(UpdateSourceKind.Scoop));
        failed.ErrorOnly.Should().BeTrue();
        UpdatesText.IsDimmed(failed).Should().BeTrue();
        UpdatesText.Tooltip(failed, Lang.Es).Should().Be("No se pudieron comprobar las actualizaciones");
        UpdatesText.Tooltip(failed, Lang.En).Should().Be("Couldn't check for updates");
        UpdatesText.Tooltip(Snap(UpdateSourceResult.NotInstalled(UpdateSourceKind.Scoop)), Lang.En).Should().Be("No update sources available");

        UpdatesSnapshot partial = Snap(Ok(UpdateSourceKind.Windows), UpdateSourceResult.Failed(UpdateSourceKind.Winget));
        partial.ErrorOnly.Should().BeFalse();
        UpdatesText.IsDimmed(partial).Should().BeFalse();
        UpdatesText.IsDimmed(UpdatesSnapshot.Empty).Should().BeFalse(); // sin comprobar todavía no es un error
    }

    [Fact]
    public void Before_the_first_check_the_tooltip_is_the_name_or_says_it_is_searching()
    {
        UpdatesText.Tooltip(UpdatesSnapshot.Empty, Lang.Es).Should().Be("Actualizaciones");
        UpdatesText.Tooltip(UpdatesSnapshot.Empty, Lang.En).Should().Be("Updates");
        UpdatesText.Tooltip(UpdatesSnapshot.Empty with { Checking = true }, Lang.Es).Should().Be("Buscando actualizaciones…");
    }

    [Fact]
    public void Item_detail_shows_versions_or_kb_and_size()
    {
        UpdatesText.ItemDetail(Sw(UpdateSourceKind.Winget, "Git", "1.2", "1.3"), Lang.Es).Should().Be("1.2 → 1.3");
        UpdatesText.ItemDetail(Sw(UpdateSourceKind.Winget, "Git", null, "1.3"), Lang.Es).Should().Be("→ 1.3");
        UpdatesText.ItemDetail(new UpdateEntry(UpdateSourceKind.Windows, "t", "t", Kb: "5001234", SizeBytes: 120L * 1024 * 1024), Lang.En).Should().Be("KB5001234 · 120 MB");
        UpdatesText.ItemDetail(new UpdateEntry(UpdateSourceKind.Windows, "t", "t", Kb: "5001234"), Lang.Es).Should().Be("KB5001234");
        UpdatesText.ItemDetail(new UpdateEntry(UpdateSourceKind.Windows, "t", "t", SizeBytes: 5L * 1024 * 1024), Lang.Es).Should().Be("5 MB");
        UpdatesText.ItemDetail(new UpdateEntry(UpdateSourceKind.Windows, "t", "t"), Lang.Es).Should().BeEmpty();
    }

    [Fact]
    public void Checked_text_is_regional_and_bilingual()
    {
        var at = new DateTimeOffset(2026, 12, 7, 14, 5, 0, TimeSpan.Zero);
        UpdatesText.CheckedText(at, Lang.Es).Should().Be("Comprobado 14:05");
        UpdatesText.CheckedText(at, Lang.En).Should().Be("Checked 2:05 PM");
        UpdatesText.CheckedText(null, Lang.Es).Should().Be("Sin comprobar");
        UpdatesText.CheckedText(null, Lang.En).Should().Be("Not checked yet");
    }

    [Fact]
    public void Labels_are_bilingual()
    {
        UpdatesText.CheckNow(Lang.Es).Should().Be("Buscar ahora");
        UpdatesText.CheckNow(Lang.En).Should().Be("Check now");
        UpdatesText.CheckingNow(Lang.Es).Should().Be("Buscando…");
        UpdatesText.OptionalTitle(Lang.Es).Should().Be("Opcionales");
        UpdatesText.OptionalTitle(Lang.En).Should().Be("Optional");
        UpdatesText.UpToDate(Lang.Es).Should().Be("Todo al día");
        UpdatesText.ActionLabel(UpdateSourceKind.Windows, Lang.Es).Should().Be("Abrir Windows Update");
        UpdatesText.ActionLabel(UpdateSourceKind.Winget, Lang.Es).Should().Be("Actualizar todo");
        UpdatesText.ActionLabel(UpdateSourceKind.Scoop, Lang.En).Should().Be("Update all");
        UpdatesText.SectionTitle(UpdateSourceKind.Windows).Should().Be("Windows Update");
        UpdatesText.SectionTitle(UpdateSourceKind.Winget).Should().Be("winget");
    }

    [Fact]
    public void Widget_is_registered_with_name_unique_glyph_and_preview_width()
    {
        WidgetTypes.IsKnown("updates").Should().BeTrue();
        WidgetTypes.All.Should().Contain(WidgetTypes.Updates);
        WidgetCatalog.Name(WidgetTypes.Updates).Should().NotBe(WidgetTypes.Updates);
        WidgetCatalog.Glyph(WidgetTypes.Updates).Should().Be(UpdatesText.CatalogGlyph).And.NotBeEmpty();
        WidgetTypes.All.Where(t => WidgetCatalog.Glyph(t) == UpdatesText.CatalogGlyph).Should().Equal(WidgetTypes.Updates);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Updates, 48).Should().BeGreaterThan(0);
    }
}

public class UpdatesRefreshPolicyTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void First_check_is_two_minutes_after_startup()
    {
        UpdatesRefreshPolicy.NextDelay(Start, Start, null).Should().Be(TimeSpan.FromMinutes(2));
        UpdatesRefreshPolicy.NextDelay(Start.AddSeconds(30), Start, null).Should().Be(TimeSpan.FromSeconds(90));
    }

    [Fact]
    public void A_view_activated_after_the_first_window_without_a_previous_check_checks_now()
    {
        UpdatesRefreshPolicy.NextDelay(Start.AddMinutes(10), Start, null).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void After_a_check_the_next_one_is_six_hours_later()
    {
        DateTimeOffset last = Start.AddMinutes(2);
        UpdatesRefreshPolicy.NextDelay(last, Start, last).Should().Be(TimeSpan.FromHours(6));
        UpdatesRefreshPolicy.NextDelay(last.AddHours(5), Start, last).Should().Be(TimeSpan.FromHours(1));
    }

    [Fact]
    public void A_check_more_than_six_hours_old_is_due_on_activation()
    {
        DateTimeOffset last = Start.AddMinutes(2);
        UpdatesRefreshPolicy.NextDelay(last.AddHours(6), Start, last).Should().Be(TimeSpan.Zero);
        UpdatesRefreshPolicy.NextDelay(last.AddHours(30), Start, last).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void A_clock_set_back_never_leaves_the_check_further_than_six_hours()
    {
        UpdatesRefreshPolicy.NextDelay(Start.AddDays(-2), Start, Start).Should().Be(TimeSpan.FromHours(6));
    }

    [Fact]
    public void Timeouts_follow_the_budget()
    {
        UpdatesRefreshPolicy.WindowsTimeout(false).Should().Be(TimeSpan.FromSeconds(10));
        UpdatesRefreshPolicy.WindowsTimeout(true).Should().Be(TimeSpan.FromSeconds(60));
        UpdatesRefreshPolicy.Winget.Should().Be(TimeSpan.FromSeconds(30));
        UpdatesRefreshPolicy.Interval.Should().Be(TimeSpan.FromHours(6));
    }
}

public class UpdateCommandsTests
{
    [Theory]
    [InlineData("Git.Git", true)]
    [InlineData("Microsoft.VCRedist.2015+.x64", true)]
    [InlineData("ARP\\Machine\\X64\\Steam App 431960", true)]
    [InlineData("MSIX\\Microsoft.AV1VideoExtension_2.0.35.0_x64__8wekyb3d8bbwe", true)]
    [InlineData("", false)]
    [InlineData(" Git.Git", false)]
    [InlineData("a\"b", false)]
    [InlineData("a&calc", false)]
    [InlineData("a|b", false)]
    [InlineData("a>b", false)]
    [InlineData("%PATH%", false)]
    [InlineData("a^b", false)]
    [InlineData("a;b", false)]
    [InlineData("a\r\nb", false)]
    [InlineData(null, false)]
    public void Only_plain_ids_reach_a_command_line(string? id, bool expected) => UpdateCommands.IsSafeWingetId(id).Should().Be(expected);

    [Fact]
    public void Single_package_command_quotes_the_id_and_refuses_unsafe_ones()
    {
        UpdateCommands.WingetUpgradeOne("Git.Git").Should().Be("winget upgrade --id \"Git.Git\" --exact");
        UpdateCommands.WingetUpgradeOne("x & del *").Should().BeNull();
    }

    [Fact]
    public void Terminal_and_app_installer_updates_need_their_own_console()
    {
        UpdateCommands.NeedsOwnConsole(["Git.Git", "Microsoft.WindowsTerminal"]).Should().BeTrue();
        UpdateCommands.NeedsOwnConsole(["microsoft.appinstaller"]).Should().BeTrue();
        UpdateCommands.NeedsOwnConsole(["Git.Git", "Microsoft.PowerToys"]).Should().BeFalse();
    }

    [Fact]
    public void Cmd_launches_in_a_windows_terminal_tab_cmd_or_conhost()
    {
        UpdateCommands.Cmd(UpdateCommands.WingetUpgradeAll, windowsTerminal: true)
            .Should().Be(new TerminalLaunch("wt.exe", "new-tab --title ZeroBar cmd /k winget upgrade --all --include-unknown"));
        UpdateCommands.Cmd(UpdateCommands.WingetUpgradeAll, windowsTerminal: false)
            .Should().Be(new TerminalLaunch("cmd.exe", "/k winget upgrade --all --include-unknown"));
        UpdateCommands.Cmd(UpdateCommands.WingetUpgradeAll, windowsTerminal: true, ownConsole: true)
            .Should().Be(new TerminalLaunch("conhost.exe", "cmd.exe /k winget upgrade --all --include-unknown"));
    }

    [Fact]
    public void PowerShell_escapes_the_semicolon_only_for_windows_terminal()
    {
        UpdateCommands.PowerShell(UpdateCommands.ScoopUpgradeAll, windowsTerminal: false)
            .Should().Be(new TerminalLaunch("powershell.exe", "-NoExit -Command \"scoop update; scoop update *\""));
        UpdateCommands.PowerShell(UpdateCommands.ScoopUpgradeAll, windowsTerminal: true)
            .Should().Be(new TerminalLaunch("wt.exe", "new-tab --title ZeroBar powershell -NoExit -Command \"scoop update\\; scoop update *\""));
    }

    [Fact]
    public void Windows_update_page_is_the_settings_uri() => UpdateCommands.WindowsUpdateUri.Should().Be("ms-settings:windowsupdate");
}
