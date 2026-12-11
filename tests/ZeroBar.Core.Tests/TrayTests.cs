using ZeroBar.Core.Settings;
using ZeroBar.Core.Tray;

namespace ZeroBar.Core.Tests;

public class TrayTests
{
    private static readonly Guid ProgramFilesX64 = new("6D809377-6AF0-444B-8957-A3773F02200E");
    private static readonly Guid ProgramFilesX86 = new("7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E");
    private static readonly Guid Windows = new("F38BF404-1D43-42F2-9305-67DE0B28FC23");
    private static readonly Guid System32 = new("1AC14E77-02E7-4E5D-B744-2EB1AE5198B7");

    private static string? Known(Guid id) =>
        id == ProgramFilesX64 ? @"C:\Program Files"
        : id == ProgramFilesX86 ? @"C:\Program Files (x86)"
        : id == Windows ? @"C:\Windows"
        : id == System32 ? @"C:\Windows\System32"
        : null;

    private static NotifyIconSetting Promoted(string path, Guid? guid = null) => new(guid ?? Guid.Empty, path, IsPromoted: true);

    // ---- Normalización de rutas ----

    [Theory]
    [InlineData(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Raycast\Raycast.exe", @"C:\Program Files\Raycast\Raycast.exe")]
    [InlineData(@"{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}\Steam\steam.exe", @"C:\Program Files (x86)\Steam\steam.exe")]
    [InlineData(@"{F38BF404-1D43-42F2-9305-67DE0B28FC23}\explorer.exe", @"C:\Windows\explorer.exe")]
    [InlineData(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\Taskmgr.exe", @"C:\Windows\System32\Taskmgr.exe")]
    public void Normalize_resolves_known_folder_prefixes(string raw, string expected)
        => Assert.Equal(expected, TrayPaths.Normalize(raw, Known));

    [Fact]
    public void Normalize_keeps_an_unknown_folder_prefix_as_is()
        => Assert.Equal(@"{AAAAAAAA-0000-0000-0000-000000000000}\a\b.exe",
            TrayPaths.Normalize(@"{AAAAAAAA-0000-0000-0000-000000000000}\a\b.exe", Known));

    [Fact]
    public void Normalize_does_not_resolve_a_brace_that_is_not_a_guid()
        => Assert.Equal(@"{nope}\a.exe", TrayPaths.Normalize(@"{nope}\a.exe", Known));

    [Fact]
    public void Normalize_unifies_separators_dots_quotes_and_the_long_path_prefix()
    {
        Assert.Equal(@"C:\Apps\app.exe", TrayPaths.Normalize("C:/Apps/./sub/../app.exe", Known));
        Assert.Equal(@"C:\Apps\app.exe", TrayPaths.Normalize("\"C:\\Apps\\\\app.exe\"", Known));
        Assert.Equal(@"C:\Apps\app.exe", TrayPaths.Normalize(@"\\?\C:\Apps\app.exe", Known));
        Assert.Equal(@"C:\Apps", TrayPaths.Normalize(@"C:\Apps\", Known));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_of_nothing_is_empty(string? raw) => Assert.Equal("", TrayPaths.Normalize(raw, Known));

    [Fact]
    public void Same_ignores_case_and_never_matches_empty()
    {
        Assert.True(TrayPaths.Same(@"C:\Program Files\App\APP.EXE", @"c:\program files\app\app.exe"));
        Assert.False(TrayPaths.Same(@"C:\a.exe", @"C:\b.exe"));
        Assert.False(TrayPaths.Same("", ""));
        Assert.False(TrayPaths.Same(null, @"C:\a.exe"));
    }

    // ---- Emparejamiento ----

    [Fact]
    public void Matches_by_path_with_a_known_folder_prefix_ignoring_case()
    {
        var set = PromotedIcons.From([Promoted(@"{6D809377-6AF0-444B-8957-A3773F02200E}\LGHUB\system_tray\lghub_system_tray.exe")], Known);
        Assert.True(set.IsPromoted(Guid.Empty, @"c:\program files\lghub\SYSTEM_TRAY\lghub_system_tray.exe"));
        Assert.False(set.IsPromoted(Guid.Empty, @"C:\Program Files\LGHUB\other.exe"));
    }

    [Fact]
    public void Matches_by_guid_when_both_have_one_even_if_the_paths_differ()
    {
        var id = Guid.NewGuid();
        var set = PromotedIcons.From([Promoted(@"{6D809377-6AF0-444B-8957-A3773F02200E}\app\app.exe", id)], Known);
        Assert.True(set.IsPromoted(id, @"D:\moved\app.exe"));
    }

    [Fact]
    public void Does_not_match_by_path_when_both_have_a_guid_and_they_differ()
    {
        var set = PromotedIcons.From([Promoted(@"C:\Apps\app.exe", Guid.NewGuid())], Known);
        Assert.False(set.IsPromoted(Guid.NewGuid(), @"C:\Apps\app.exe"));
    }

    [Fact]
    public void Falls_back_to_the_path_when_only_one_side_has_a_guid()
    {
        var withGuid = PromotedIcons.From([Promoted(@"C:\Apps\app.exe", Guid.NewGuid())], Known);
        Assert.True(withGuid.IsPromoted(Guid.Empty, @"C:\Apps\app.exe")); // el ícono vivo no trae GUID
        var withoutGuid = PromotedIcons.From([Promoted(@"C:\Apps\app.exe")], Known);
        Assert.True(withoutGuid.IsPromoted(Guid.NewGuid(), @"C:\Apps\app.exe")); // la entrada no trae GUID
    }

    [Fact]
    public void An_icon_without_a_match_is_not_promoted()
    {
        var set = PromotedIcons.From([Promoted(@"C:\Apps\a.exe"), Promoted("", Guid.NewGuid())], Known);
        Assert.False(set.IsPromoted(Guid.NewGuid(), @"C:\Apps\other.exe"));
        Assert.False(set.IsPromoted(Guid.Empty, null));
        Assert.False(set.IsPromoted(Guid.Empty, ""));
        Assert.False(PromotedIcons.None.IsPromoted(Guid.NewGuid(), @"C:\Apps\a.exe"));
    }

    [Fact]
    public void Entries_that_are_not_promoted_or_have_nothing_to_match_are_dropped()
    {
        var set = PromotedIcons.From(
        [
            new NotifyIconSetting(Guid.Empty, @"C:\Apps\a.exe", IsPromoted: false),
            Promoted(""),
        ], Known);
        Assert.Equal(0, set.Count);
        Assert.False(set.IsPromoted(Guid.Empty, @"C:\Apps\a.exe"));
    }

    [Fact]
    public void SameAs_compares_entries_not_identity()
    {
        var a = PromotedIcons.From([Promoted(@"{6D809377-6AF0-444B-8957-A3773F02200E}\x\x.exe")], Known);
        var b = PromotedIcons.From([Promoted(@"c:\program files\X\x.exe")], Known);
        var c = PromotedIcons.From([Promoted(@"c:\program files\x\y.exe")], Known);
        Assert.True(a.SameAs(b));
        Assert.False(a.SameAs(c));
        Assert.False(a.SameAs(PromotedIcons.None));
    }

    // ---- Filtro y medidas ----

    [Theory]
    [InlineData("7820ae73-23e3-4229-82c1-e41cb67d5b9c", true)] // volumen
    [InlineData("7820ae74-23e3-4229-82c1-e41cb67d5b9c", true)] // red
    [InlineData("7820ae75-23e3-4229-82c1-e41cb67d5b9c", true)] // energía
    [InlineData("7820ae78-23e3-4229-82c1-e41cb67d5b9c", false)] // quitar hardware de forma segura: se muestra
    [InlineData("00000000-0000-0000-0000-000000000000", false)]
    public void System_widget_icons_are_filtered(string guid, bool replaced)
        => Assert.Equal(replaced, TrayFilter.IsReplacedBySystemWidget(Guid.Parse(guid)));

    [Fact]
    public void ShouldShow_drops_hidden_and_system_widget_icons()
    {
        Assert.True(TrayFilter.ShouldShow(isHidden: false, Guid.Empty));
        Assert.False(TrayFilter.ShouldShow(isHidden: true, Guid.Empty));
        Assert.False(TrayFilter.ShouldShow(isHidden: false, TrayFilter.Volume));
        Assert.False(TrayFilter.ShouldShow(isHidden: false, TrayFilter.Network));
        Assert.False(TrayFilter.ShouldShow(isHidden: false, TrayFilter.Power));
    }

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(3, false, 96)]
    [InlineData(0, true, 24)]
    [InlineData(3, true, 120)]
    public void ViewWidth_is_chevron_plus_cells(int promoted, bool overflow, double expected)
        => Assert.Equal(expected, TrayMetrics.ViewWidth(promoted, overflow));

    [Theory]
    [InlineData(1, 1, 50)]
    [InlineData(5, 5, 210)]
    [InlineData(6, 5, 210)]
    [InlineData(12, 5, 210)]
    public void Popup_has_at_most_five_columns(int count, int columns, double width)
    {
        Assert.Equal(columns, TrayMetrics.PopupColumnsFor(count));
        Assert.Equal(width, TrayMetrics.PopupWidth(count));
    }

    // ---- Claves de ícono ----

    private static readonly Guid SomeGuid = new("ABCDEF01-2345-6789-ABCD-EF0123456789");

    [Fact]
    public void Key_uses_the_guid_when_there_is_one_and_ignores_the_path()
        => Assert.Equal("guid:abcdef01-2345-6789-abcd-ef0123456789", TrayPlacement.Key(SomeGuid, @"C:\a\b.exe"));

    [Theory]
    [InlineData(@"C:\Program Files\Raycast\Raycast.exe", @"path:c:\program files\raycast\raycast.exe")]
    [InlineData(@"""C:\A\B.EXE""", @"path:c:\a\b.exe")]
    [InlineData(@"C:\a\..\b\C.exe", @"path:c:\b\c.exe")]
    public void Key_without_guid_is_the_normalized_lowercase_path(string path, string expected)
        => Assert.Equal(expected, TrayPlacement.Key(Guid.Empty, path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Key_is_empty_without_guid_and_path(string? path)
        => Assert.Equal("", TrayPlacement.Key(Guid.Empty, path));

    [Fact]
    public void Key_is_the_same_for_two_icons_of_one_executable()
        => Assert.Equal(TrayPlacement.Key(Guid.Empty, @"C:\x\App.exe"), TrayPlacement.Key(Guid.Empty, @"c:\X\app.EXE"));

    // ---- Reparto ----

    private static TraySettings Cfg(string[]? shown = null, string[]? hidden = null, string[]? flyout = null) =>
        new() { Shown = shown ?? [], Hidden = hidden ?? [], FlyoutOrder = flyout ?? [] };

    private static (string, bool)[] Items(params (string Key, bool Reg)[] items) => items;

    [Fact]
    public void Split_without_user_choices_follows_the_registry()
    {
        var split = TrayPlacement.Split(Items(("a", true), ("b", false), ("c", true), ("d", false)), Cfg());
        Assert.Equal([0, 2], split.Bar);
        Assert.Equal([1, 3], split.Flyout);
    }

    [Fact]
    public void Split_shown_goes_to_the_bar_even_if_windows_does_not_promote_it()
    {
        var split = TrayPlacement.Split(Items(("a", false), ("b", false)), Cfg(shown: ["b"]));
        Assert.Equal([1], split.Bar);
        Assert.Equal([0], split.Flyout);
    }

    [Fact]
    public void Split_hidden_goes_to_the_flyout_even_if_windows_promotes_it()
    {
        var split = TrayPlacement.Split(Items(("a", true), ("b", true)), Cfg(hidden: ["a"]));
        Assert.Equal([1], split.Bar);
        Assert.Equal([0], split.Flyout);
    }

    [Fact]
    public void Split_shown_wins_over_hidden()
    {
        var split = TrayPlacement.Split(Items(("a", false)), Cfg(shown: ["a"], hidden: ["a"]));
        Assert.Equal([0], split.Bar);
    }

    [Fact]
    public void Split_bar_order_is_shown_order_first_then_the_rest_in_incoming_order()
    {
        // Entrada: a(reg) b(reg) c d e(reg). Shown = [d, b]. Barra: d, b, y después a, e.
        var split = TrayPlacement.Split(Items(("a", true), ("b", true), ("c", false), ("d", false), ("e", true)), Cfg(shown: ["d", "b"]));
        Assert.Equal([3, 1, 0, 4], split.Bar);
        Assert.Equal([2], split.Flyout);
    }

    [Fact]
    public void Split_flyout_keeps_incoming_order()
    {
        var split = TrayPlacement.Split(Items(("a", false), ("b", true), ("c", false), ("d", false)), Cfg(hidden: ["b"]));
        Assert.Equal([0, 1, 2, 3], split.Flyout);
        Assert.Empty(split.Bar);
    }

    [Fact]
    public void Split_icons_sharing_a_key_move_together_in_incoming_order()
    {
        // Dos íconos de la misma app (misma clave) y uno de otra.
        var items = Items(("x", false), ("y", false), ("x", false));
        var toBar = TrayPlacement.Split(items, Cfg(shown: ["x"]));
        Assert.Equal([0, 2], toBar.Bar);
        Assert.Equal([1], toBar.Flyout);

        var toFlyout = TrayPlacement.Split(Items(("x", true), ("y", true), ("x", true)), Cfg(hidden: ["x"]));
        Assert.Equal([1], toFlyout.Bar);
        Assert.Equal([0, 2], toFlyout.Flyout);
    }

    [Fact]
    public void Split_matches_keys_ignoring_case()
    {
        var split = TrayPlacement.Split(Items(("path:c:\\a.exe", false)), Cfg(shown: ["PATH:C:\\A.EXE"]));
        Assert.Equal([0], split.Bar);
    }

    [Fact]
    public void Split_empty_key_is_in_the_bar_only_if_the_registry_says_so()
    {
        var split = TrayPlacement.Split(Items(("", false), ("", true)), Cfg(shown: [""], hidden: [""]));
        Assert.Equal([1], split.Bar);
        Assert.Equal([0], split.Flyout);
    }

    [Fact]
    public void Split_of_nothing_is_empty()
    {
        var split = TrayPlacement.Split([], Cfg(shown: ["a"]));
        Assert.Empty(split.Bar);
        Assert.Empty(split.Flyout);
    }

    // ---- Mover ----

    [Fact]
    public void MoveToBar_inserts_the_key_at_the_index_among_the_current_bar()
    {
        var s = TrayPlacement.MoveToBar(Cfg(hidden: ["z"]), ["a", "b"], "z", 1);
        Assert.Equal(["a", "z", "b"], s.Shown);
        Assert.Empty(s.Hidden);
    }

    [Theory]
    [InlineData(-5, new[] { "z", "a", "b" })]
    [InlineData(0, new[] { "z", "a", "b" })]
    [InlineData(2, new[] { "a", "b", "z" })]
    [InlineData(99, new[] { "a", "b", "z" })]
    public void MoveToBar_clamps_the_index(int index, string[] expected)
        => Assert.Equal(expected, TrayPlacement.MoveToBar(Cfg(), ["a", "b"], "z", index).Shown);

    [Fact]
    public void MoveToBar_reorders_inside_the_bar_with_the_index_over_the_list_without_the_key()
    {
        // a b c; mover a al final: sin a quedan b c (2 celdas) → índice 2.
        Assert.Equal(["b", "c", "a"], TrayPlacement.MoveToBar(Cfg(), ["a", "b", "c"], "a", 2).Shown);
        // mover c al principio.
        Assert.Equal(["c", "a", "b"], TrayPlacement.MoveToBar(Cfg(), ["a", "b", "c"], "c", 0).Shown);
    }

    [Fact]
    public void MoveToBar_dedupes_cells_that_share_a_key()
    {
        // Dos celdas de la misma app ("x"): un solo lugar en Shown (el primero).
        var s = TrayPlacement.MoveToBar(Cfg(), ["a", "x", "b", "x"], "z", 1);
        Assert.Equal(["a", "z", "x", "b"], s.Shown);
    }

    [Fact]
    public void MoveToBar_moves_all_cells_of_the_key_together()
    {
        // Barra: x a x b; mover x al final → x sale de sus dos lugares y queda una sola vez, al final.
        Assert.Equal(["a", "b", "x"], TrayPlacement.MoveToBar(Cfg(), ["x", "a", "x", "b"], "x", 99).Shown);
    }

    [Fact]
    public void MoveToBar_removes_the_key_from_hidden_and_ignores_empty_keys()
    {
        var s = TrayPlacement.MoveToBar(Cfg(hidden: ["z", "q"]), ["a", "", "  "], "z", 0);
        Assert.Equal(["z", "a"], s.Shown);
        Assert.Equal(["q"], s.Hidden);

        var same = Cfg(shown: ["a"]);
        Assert.Same(same, TrayPlacement.MoveToBar(same, ["a"], "", 0));
    }

    [Fact]
    public void MoveToFlyout_takes_the_key_out_of_shown_and_adds_it_to_hidden()
    {
        var s = TrayPlacement.MoveToFlyout(Cfg(shown: ["a", "b", "c"], hidden: ["q"]), [], "b", int.MaxValue);
        Assert.Equal(["a", "c"], s.Shown);
        Assert.Equal(["q", "b"], s.Hidden);
    }

    [Fact]
    public void MoveToFlyout_twice_does_not_repeat_the_key_and_ignores_empty_keys()
    {
        var once = TrayPlacement.MoveToFlyout(Cfg(), [], "b", 0);
        var twice = TrayPlacement.MoveToFlyout(once, ["b"], "B", 0);
        Assert.Equal(["b"], twice.Hidden);

        var same = Cfg(shown: ["a"]);
        Assert.Same(same, TrayPlacement.MoveToFlyout(same, [], "", 0));
    }

    [Fact]
    public void Moving_to_the_bar_then_the_flyout_then_the_bar_round_trips_through_split()
    {
        var items = Items(("a", true), ("b", false));
        var s = TrayPlacement.MoveToBar(Cfg(), ["a"], "b", 0);
        Assert.Equal([1, 0], TrayPlacement.Split(items, s).Bar);
        s = TrayPlacement.MoveToFlyout(s, [], "a", 0);
        Assert.Equal([1], TrayPlacement.Split(items, s).Bar);
        s = TrayPlacement.MoveToBar(s, ["b"], "a", 1);
        Assert.Equal([1, 0], TrayPlacement.Split(items, s).Bar);
    }

    // ---- Hueco de soltado ----

    [Theory]
    [InlineData(-20, 32, 5, 0)]
    [InlineData(0, 32, 5, 0)]
    [InlineData(15, 32, 5, 0)]   // menos de media celda: antes de la primera
    [InlineData(16, 32, 5, 1)]   // media celda justa: redondea hacia arriba
    [InlineData(47, 32, 5, 1)]
    [InlineData(80, 32, 5, 3)]   // 2,5 → 3
    [InlineData(160, 32, 5, 5)]
    [InlineData(500, 32, 5, 5)]
    [InlineData(100, 32, 0, 0)]
    [InlineData(100, 0, 5, 0)]
    [InlineData(double.NaN, 32, 5, 0)]
    public void DropIndex_rounds_to_the_nearest_gap_and_clamps(double x, double cell, int count, int expected)
        => Assert.Equal(expected, TrayPlacement.DropIndex(x, cell, count));

    [Theory]
    [InlineData(0, 0)]   // antes de todo
    [InlineData(1, 1)]   // a b x c d: el hueco 1 queda entre a y b
    [InlineData(2, 2)]   // justo antes de x
    [InlineData(3, 2)]   // justo después de x: es el mismo lugar
    [InlineData(4, 3)]
    [InlineData(5, 4)]
    [InlineData(99, 4)]
    public void InsertIndex_discounts_the_cells_of_the_dragged_key_before_the_gap(int gap, int expected)
        => Assert.Equal(expected, TrayPlacement.InsertIndex(gap, ["a", "b", "x", "c", "d"], "x"));

    [Fact]
    public void InsertIndex_discounts_every_cell_of_a_shared_key()
        => Assert.Equal(1, TrayPlacement.InsertIndex(4, ["x", "a", "x", "x"], "x"));

    // ---- Settings ----

    [Fact]
    public void TraySettings_normalizes_nulls_blanks_duplicates_and_overlap()
    {
        var s = new TraySettings
        {
            Shown = [" a ", "", null!, "A", "b"],
            Hidden = ["b", "c", " C ", "  ", null!],
        }.Normalized();
        Assert.Equal(["a", "b"], s.Shown);
        Assert.Equal(["c"], s.Hidden);
    }

    [Fact]
    public void TraySettings_null_lists_normalize_to_empty()
    {
        var s = new TraySettings { Shown = null!, Hidden = null! }.Normalized();
        Assert.Empty(s.Shown);
        Assert.Empty(s.Hidden);
    }

    [Fact]
    public void BarSettings_normalizes_a_null_tray_section()
    {
        var s = new BarSettings { Tray = null! }.Normalized();
        Assert.NotNull(s.Tray);
        Assert.Empty(s.Tray.Shown);
    }

    [Fact]
    public void SameAs_compares_both_lists_in_order()
    {
        Assert.True(Cfg(["a", "b"], ["c"]).SameAs(Cfg(["A", "b"], ["c"])));
        Assert.False(Cfg(["a", "b"]).SameAs(Cfg(["b", "a"])));
        Assert.False(Cfg(["a"], ["c"]).SameAs(Cfg(["a"])));
    }

    [Fact]
    public void A_settings_file_without_tray_loads_with_defaults_and_a_saved_tray_round_trips()
    {
        string dir = Path.Combine(Path.GetTempPath(), "zb-tray-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "settings.json");
            File.WriteAllText(file, """{ "version": 1, "general": { "language": "es" } }""");
            var store = new SettingsStore(file);
            var loaded = store.Load();
            Assert.Empty(loaded.Tray.Shown);
            Assert.Empty(loaded.Tray.Hidden);

            store.Update(s => s with { Tray = new TraySettings { Shown = ["guid:1", "path:c:\\a.exe"], Hidden = ["guid:2"] } });
            Assert.Contains("\"tray\"", File.ReadAllText(file));

            var reloaded = new SettingsStore(file).Load();
            Assert.Equal(["guid:1", "path:c:\\a.exe"], reloaded.Tray.Shown);
            Assert.Equal(["guid:2"], reloaded.Tray.Hidden);

            // null explícito, o listas null: defaults.
            File.WriteAllText(file, """{ "tray": null }""");
            Assert.Empty(new SettingsStore(file).Load().Tray.Shown);
            File.WriteAllText(file, """{ "tray": { "shown": null, "hidden": ["x", "x"] } }""");
            var partial = new SettingsStore(file).Load();
            Assert.Empty(partial.Tray.Shown);
            Assert.Equal(["x"], partial.Tray.Hidden);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // ---- Orden del desplegable ----

    [Fact]
    public void Split_flyout_order_puts_the_ordered_keys_first_then_the_rest_in_incoming_order()
    {
        // Entrada: a b c d e (todo al desplegable). FlyoutOrder = [d, b]: d, b y después a, c, e.
        var split = TrayPlacement.Split(Items(("a", false), ("b", false), ("c", false), ("d", false), ("e", false)), Cfg(flyout: ["d", "b"]));
        Assert.Equal([3, 1, 0, 2, 4], split.Flyout);
        Assert.Empty(split.Bar);
    }

    [Fact]
    public void Split_flyout_order_ignores_keys_that_are_not_in_the_flyout_and_keeps_shared_keys_together()
    {
        // "z" no está; "x" tiene dos íconos (van juntos y en su orden de entrada); "s" está en la barra por Shown.
        var split = TrayPlacement.Split(Items(("a", false), ("x", false), ("s", false), ("x", false)), Cfg(shown: ["s"], flyout: ["z", "x", "s"]));
        Assert.Equal([2], split.Bar);
        Assert.Equal([1, 3, 0], split.Flyout);
    }

    [Fact]
    public void Split_flyout_order_does_not_move_icons_to_the_bar_nor_hide_registry_promoted_ones()
    {
        var split = TrayPlacement.Split(Items(("a", true), ("b", false)), Cfg(flyout: ["a", "b"]));
        Assert.Equal([0], split.Bar);
        Assert.Equal([1], split.Flyout);
    }

    [Fact]
    public void MoveToFlyout_inserts_at_the_index_among_the_current_flyout_without_the_key()
    {
        var s = TrayPlacement.MoveToFlyout(Cfg(shown: ["z", "a"], hidden: ["q"]), ["b", "c"], "z", 1);
        Assert.Equal(["b", "z", "c"], s.FlyoutOrder);
        Assert.Equal(["a"], s.Shown);
        Assert.Equal(["q", "z"], s.Hidden);
    }

    [Theory]
    [InlineData(-3, new[] { "z", "b", "c" })]
    [InlineData(0, new[] { "z", "b", "c" })]
    [InlineData(2, new[] { "b", "c", "z" })]
    [InlineData(int.MaxValue, new[] { "b", "c", "z" })]
    public void MoveToFlyout_clamps_the_index(int index, string[] expected)
        => Assert.Equal(expected, TrayPlacement.MoveToFlyout(Cfg(), ["b", "c"], "z", index).FlyoutOrder);

    [Fact]
    public void MoveToFlyout_reorders_inside_the_flyout()
    {
        // a b c; mover a al final: sin a quedan b c → índice 2.
        Assert.Equal(["b", "c", "a"], TrayPlacement.MoveToFlyout(Cfg(), ["a", "b", "c"], "a", 2).FlyoutOrder);
        Assert.Equal(["c", "a", "b"], TrayPlacement.MoveToFlyout(Cfg(), ["a", "b", "c"], "c", 0).FlyoutOrder);
    }

    [Fact]
    public void MoveToFlyout_counts_icons_without_key_in_the_index_but_does_not_store_them()
    {
        // Flyout: a, (sin clave), b; poner z entre la sin-clave y b (índice 2) → queda después de a.
        var s = TrayPlacement.MoveToFlyout(Cfg(), ["a", "", "b"], "z", 2);
        Assert.Equal(["a", "z", "b"], s.FlyoutOrder);
        // y antes de la sin-clave (índice 1): también después de a.
        Assert.Equal(["a", "z", "b"], TrayPlacement.MoveToFlyout(Cfg(), ["a", "", "b"], "z", 1).FlyoutOrder);
        // al principio.
        Assert.Equal(["z", "a", "b"], TrayPlacement.MoveToFlyout(Cfg(), ["a", "", "b"], "z", 0).FlyoutOrder);
    }

    [Fact]
    public void MoveToFlyout_is_stable_when_nothing_changes()
    {
        var once = TrayPlacement.MoveToFlyout(Cfg(), ["a", "b"], "a", 0);
        var again = TrayPlacement.MoveToFlyout(once, ["a", "b"], "a", 0);
        Assert.True(again.SameAs(once));
    }

    [Fact]
    public void MoveToBar_removes_the_key_from_the_flyout_order()
    {
        var s = TrayPlacement.MoveToBar(Cfg(hidden: ["z"], flyout: ["a", "z", "b"]), ["c"], "z", 0);
        Assert.Equal(["a", "b"], s.FlyoutOrder);
        Assert.Equal(["z", "c"], s.Shown);
        Assert.Empty(s.Hidden);
    }

    [Fact]
    public void Split_follows_a_flyout_reorder_end_to_end()
    {
        var items = Items(("a", false), ("b", false), ("c", false));
        var s = TrayPlacement.MoveToFlyout(Cfg(), ["a", "b", "c"], "c", 0);
        Assert.Equal([2, 0, 1], TrayPlacement.Split(items, s).Flyout);
        s = TrayPlacement.MoveToBar(s, [], "c", 0);
        var split = TrayPlacement.Split(items, s);
        Assert.Equal([2], split.Bar);
        Assert.Equal([0, 1], split.Flyout);
    }

    // ---- Hueco del desplegable (grilla de 40 con 5 columnas) ----

    [Theory]
    [InlineData(0, 0, 12, 0)]
    [InlineData(19, 10, 12, 0)]
    [InlineData(21, 10, 12, 1)]       // pasada media celda: después de la primera
    [InlineData(100, 39, 12, 3)]
    [InlineData(200, 10, 12, 5)]      // borde derecho de la fila 0: hueco 5 (= inicio de la fila siguiente)
    [InlineData(10, 45, 12, 5)]       // fila 1
    [InlineData(130, 85, 12, 12)]  // fila 2, hueco 13: tope en 12
    [InlineData(-30, -30, 12, 0)]     // sobre el relleno: arriba a la izquierda
    [InlineData(999, 999, 12, 12)]    // sobre el relleno: abajo a la derecha
    [InlineData(100, 500, 3, 3)]      // una sola fila (3 de 5 columnas ocupadas): se acota a la cantidad
    [InlineData(100, 10, 0, 0)]
    public void FlyoutGap_is_row_times_columns_plus_the_gap_inside_the_row_clamped_to_the_count(double x, double y, int count, int expected)
        => Assert.Equal(expected, TrayPlacement.FlyoutGap(x, y, 40, TrayMetrics.PopupColumnsFor(count), count));

    [Fact]
    public void FlyoutGap_with_fewer_columns_than_five_uses_the_real_column_count()
    {
        // 3 íconos = 3 columnas, 1 fila.
        Assert.Equal(3, TrayPlacement.FlyoutGap(119, 10, 40, TrayMetrics.PopupColumnsFor(3), 3));
        Assert.Equal(0, TrayPlacement.FlyoutGap(5, 10, 40, TrayMetrics.PopupColumnsFor(3), 3));
    }

    // ---- Settings: orden del desplegable ----

    [Fact]
    public void TraySettings_flyout_order_is_normalized_and_loses_keys_that_are_shown()
    {
        var s = new TraySettings { Shown = ["s"], FlyoutOrder = [" a ", "", null!, "A", "S", "b"] }.Normalized();
        Assert.Equal(["a", "b"], s.FlyoutOrder);
        Assert.Empty(new TraySettings { FlyoutOrder = null! }.Normalized().FlyoutOrder);
    }

    [Fact]
    public void SameAs_also_compares_the_flyout_order()
        => Assert.False(Cfg(flyout: ["a", "b"]).SameAs(Cfg(flyout: ["b", "a"])));

    [Fact]
    public void A_settings_file_without_flyout_order_loads_empty_and_a_saved_one_round_trips()
    {
        string dir = Path.Combine(Path.GetTempPath(), "zb-tray-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "settings.json");
            File.WriteAllText(file, """{ "tray": { "shown": ["a"], "hidden": ["h"] } }""");
            var loaded = new SettingsStore(file).Load();
            Assert.Empty(loaded.Tray.FlyoutOrder);
            Assert.Equal(["a"], loaded.Tray.Shown);

            var store = new SettingsStore(file);
            store.Load();
            store.Update(s => s with { Tray = s.Tray with { FlyoutOrder = ["x", "y"] } });
            Assert.Contains("\"flyoutOrder\"", File.ReadAllText(file));
            Assert.Equal(["x", "y"], new SettingsStore(file).Load().Tray.FlyoutOrder);

            File.WriteAllText(file, """{ "tray": { "flyoutOrder": null } }""");
            Assert.Empty(new SettingsStore(file).Load().Tray.FlyoutOrder);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // ---- Modo menú del desplegable ----

    private const uint Owner = 100, Own = 1, Third = 300;

    [Fact]
    public void Menu_session_reclaims_when_the_owner_menu_closes()
    {
        var s = new TrayMenuSession(Owner, Own);
        Assert.Equal(TrayMenuAction.None, s.OnMenuPopupStart(Owner));
        Assert.Equal(TrayMenuAction.Reclaim, s.OnMenuPopupEnd(Owner));
        Assert.True(s.Finished);
    }

    [Fact]
    public void Menu_session_waits_for_the_outermost_menu_when_submenus_nest()
    {
        var s = new TrayMenuSession(Owner, Own);
        s.OnMenuPopupStart(Owner);
        s.OnMenuPopupStart(Owner); // submenú
        Assert.Equal(TrayMenuAction.None, s.OnMenuPopupEnd(Owner)); // cierra el submenú
        s.OnMenuPopupStart(Owner); // otro submenú
        Assert.Equal(TrayMenuAction.None, s.OnMenuPopupEnd(Owner));
        Assert.Equal(TrayMenuAction.Reclaim, s.OnMenuPopupEnd(Owner)); // cierra el menú
    }

    [Fact]
    public void Menu_session_ignores_menu_events_of_other_processes()
    {
        var s = new TrayMenuSession(Owner, Own);
        Assert.Equal(TrayMenuAction.None, s.OnMenuPopupStart(Third));
        Assert.Equal(TrayMenuAction.None, s.OnMenuPopupEnd(Third));
        s.OnMenuPopupStart(Owner);
        Assert.Equal(TrayMenuAction.None, s.OnMenuPopupEnd(Third)); // no baja la profundidad de la dueña
        Assert.Equal(TrayMenuAction.Reclaim, s.OnMenuPopupEnd(Owner));
    }

    [Fact]
    public void Menu_session_ignores_an_end_without_a_start()
    {
        var s = new TrayMenuSession(Owner, Own);
        Assert.Equal(TrayMenuAction.None, s.OnMenuPopupEnd(Owner));
        Assert.False(s.Finished);
        s.OnMenuPopupStart(Owner); // la profundidad no quedó negativa
        Assert.Equal(TrayMenuAction.Reclaim, s.OnMenuPopupEnd(Owner));
    }

    [Theory]
    [InlineData(Owner)]
    [InlineData(Own)]
    [InlineData(0u)]
    public void Menu_session_foreground_to_owner_self_or_nobody_changes_nothing(uint pid)
    {
        var s = new TrayMenuSession(Owner, Own);
        Assert.Equal(TrayMenuAction.None, s.OnForeground(pid));
        Assert.False(s.Finished);
    }

    [Fact]
    public void Menu_session_closes_when_the_foreground_goes_to_a_third_process_even_mid_menu()
    {
        var s = new TrayMenuSession(Owner, Own);
        s.OnMenuPopupStart(Owner);
        Assert.Equal(TrayMenuAction.Close, s.OnForeground(Third));
        Assert.True(s.Finished);
    }

    [Fact]
    public void Menu_session_is_inert_once_finished()
    {
        var closed = new TrayMenuSession(Owner, Own);
        closed.OnForeground(Third);
        Assert.Equal(TrayMenuAction.None, closed.OnForeground(Third));
        closed.OnMenuPopupStart(Owner);
        Assert.Equal(TrayMenuAction.None, closed.OnMenuPopupEnd(Owner));

        var reclaimed = new TrayMenuSession(Owner, Own);
        reclaimed.OnMenuPopupStart(Owner);
        reclaimed.OnMenuPopupEnd(Owner);
        Assert.Equal(TrayMenuAction.None, reclaimed.OnForeground(Third));
        reclaimed.OnMenuPopupStart(Owner);
        Assert.Equal(TrayMenuAction.None, reclaimed.OnMenuPopupEnd(Owner));
    }
}
