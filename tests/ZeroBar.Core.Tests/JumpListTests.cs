using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Core.Tests;

public class JumpListTests
{
    // ---- Bytes armados a mano ----

    private const uint HasIdList = 0x1, HasLinkInfo = 0x2, HasName = 0x4, HasWorkingDir = 0x10, HasArguments = 0x20, IsUnicode = 0x80;

    /// <summary>Un ShellLink serializado (MS-SHLLINK) con las partes pedidas y bloques extra de los largos dados.</summary>
    private static byte[] Link(string? name = null, string? args = null, string? dir = null, int idListBytes = 0, int linkInfoBytes = 0,
        int[]? extraBlocks = null, bool unicode = true)
    {
        var b = new List<byte>();
        uint flags = (unicode ? IsUnicode : 0) | (name is null ? 0 : HasName) | (args is null ? 0 : HasArguments) | (dir is null ? 0 : HasWorkingDir)
            | (idListBytes > 0 ? HasIdList : 0) | (linkInfoBytes > 0 ? HasLinkInfo : 0);
        var header = new byte[0x4C];
        BinaryPrimitives.WriteUInt32LittleEndian(header, 0x4C);
        JumpListFile.ShellLinkClsid.TryWriteBytes(header.AsSpan(4));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x14), flags);
        b.AddRange(header);
        if (idListBytes > 0) { U16(b, (ushort)idListBytes); b.AddRange(Enumerable.Repeat((byte)0x11, idListBytes)); }
        if (linkInfoBytes > 0) { U32(b, (uint)linkInfoBytes); b.AddRange(Enumerable.Repeat((byte)0x22, linkInfoBytes - 4)); }
        foreach (string? s in new[] { name, dir, args })
        {
            if (s is null) continue;
            U16(b, (ushort)s.Length);
            b.AddRange(unicode ? Encoding.Unicode.GetBytes(s) : Encoding.ASCII.GetBytes(s));
        }
        foreach (int size in extraBlocks ?? []) { U32(b, (uint)size); b.AddRange(Enumerable.Repeat((byte)0x33, size - 4)); }
        U32(b, 0); // bloque terminal
        return [.. b];
    }

    private static void U16(List<byte> b, ushort v) { b.Add((byte)v); b.Add((byte)(v >> 8)); }
    private static void U32(List<byte> b, uint v) { for (int i = 0; i < 4; i++) b.Add((byte)(v >> (8 * i))); }

    private static void Entry(List<byte> b, byte[] link, Guid? clsid = null)
    {
        b.AddRange((clsid ?? JumpListFile.ShellLinkClsid).ToByteArray());
        b.AddRange(link);
    }

    private static List<byte> Header(uint categories)
    {
        var b = new List<byte>();
        U32(b, 2); U32(b, categories); U32(b, 0);
        return b;
    }

    private static void Footer(List<byte> b) => U32(b, JumpListFile.CategoryFooter);

    // ---- ShellLinkSize ----

    [Fact]
    public void Shell_link_size_covers_every_part()
    {
        byte[] link = Link(name: "Nueva ventana", args: "--new-window", dir: @"C:\x", idListBytes: 40, linkInfoBytes: 28, extraBlocks: [0x10, 0x30]);
        JumpListFile.ShellLinkSize(link).Should().Be(link.Length);
        // Con bytes después (la entrada siguiente), mide solo el link.
        JumpListFile.ShellLinkSize([.. link, 1, 2, 3, 4, 5]).Should().Be(link.Length);
    }

    [Fact]
    public void Shell_link_size_handles_ansi_strings()
    {
        byte[] link = Link(name: "abc", args: "-x", unicode: false);
        JumpListFile.ShellLinkSize(link).Should().Be(link.Length);
    }

    [Fact]
    public void Shell_link_size_rejects_garbage_and_truncation()
    {
        byte[] link = Link(args: "--x", extraBlocks: [0x20]);
        JumpListFile.ShellLinkSize(link.AsSpan(0, link.Length - 1)).Should().Be(0); // sin bloque terminal completo
        JumpListFile.ShellLinkSize(link.AsSpan(0, 0x30)).Should().Be(0);
        JumpListFile.ShellLinkSize([]).Should().Be(0);
        byte[] wrongClsid = (byte[])link.Clone();
        wrongClsid[4] ^= 0xFF;
        JumpListFile.ShellLinkSize(wrongClsid).Should().Be(0);
        byte[] wrongHeader = (byte[])link.Clone();
        wrongHeader[0] = 0x50;
        JumpListFile.ShellLinkSize(wrongHeader).Should().Be(0);
    }

    // ---- Parse ----

    [Fact]
    public void Parses_custom_known_and_tasks_categories_in_order()
    {
        byte[] a = Link(name: "a"), b2 = Link(args: "--b", idListBytes: 10), t = Link(args: "--new-window");
        var file = Header(3);
        U32(file, 0); U16(file, 7); file.AddRange(Encoding.Unicode.GetBytes("Fijadas")); U32(file, 2); Entry(file, a); Entry(file, b2); Footer(file);
        U32(file, 1); U32(file, unchecked((uint)-1)); Footer(file);
        U32(file, 2); U32(file, 1); Entry(file, t); Footer(file);

        JumpListFileContents c = JumpListFile.Parse(file.ToArray());

        c.Complete.Should().BeTrue();
        c.Categories.Select(x => x.Kind).Should().Equal(JumpListFileCategoryKind.Custom, JumpListFileCategoryKind.Known, JumpListFileCategoryKind.Tasks);
        c.Categories[0].Name.Should().Be("Fijadas");
        c.Categories[0].Entries.Select(e => e.Data).Should().BeEquivalentTo(new[] { a, b2 }, o => o.WithStrictOrdering());
        c.Categories[1].KnownId.Should().Be(-1);
        c.Categories[1].Entries.Should().BeEmpty();
        c.Categories[2].Entries.Should().ContainSingle().Which.Data.Should().Equal(t);
        c.Categories[2].Entries[0].Clsid.Should().Be(JumpListFile.ShellLinkClsid);
    }

    [Fact]
    public void Empty_file_has_no_categories()
    {
        JumpListFileContents c = JumpListFile.Parse(Header(0).ToArray());
        c.Complete.Should().BeTrue();
        c.Categories.Should().BeEmpty();
    }

    [Fact]
    public void Truncated_file_keeps_the_complete_categories()
    {
        var file = Header(2);
        U32(file, 2); U32(file, 1); Entry(file, Link(args: "--ok")); Footer(file);
        U32(file, 2); U32(file, 2); Entry(file, Link(args: "--cut"));
        byte[] bytes = file.ToArray();

        JumpListFileContents c = JumpListFile.Parse(bytes.AsSpan(0, bytes.Length - 3));

        c.Complete.Should().BeFalse();
        c.Problem.Should().NotBeEmpty();
        c.Categories.Should().ContainSingle().Which.Entries.Should().ContainSingle();
    }

    [Fact]
    public void Unknown_clsid_stops_the_walk()
    {
        var file = Header(1);
        U32(file, 2); U32(file, 1); Entry(file, Link(args: "--x"), Guid.NewGuid()); Footer(file);
        JumpListFileContents c = JumpListFile.Parse(file.ToArray());
        c.Complete.Should().BeFalse();
        c.Categories.Should().BeEmpty();
        c.Problem.Should().Contain("CLSID");
    }

    [Fact]
    public void Rejects_wrong_version_missing_footer_and_unknown_type()
    {
        var v3 = new List<byte>();
        U32(v3, 3); U32(v3, 0); U32(v3, 0);
        JumpListFile.Parse(v3.ToArray()).Complete.Should().BeFalse();

        var noFooter = Header(1);
        U32(noFooter, 1); U32(noFooter, 2); U32(noFooter, 0x12345678);
        JumpListFile.Parse(noFooter.ToArray()).Should().Match<JumpListFileContents>(c => !c.Complete && c.Categories.Count == 0);

        var badType = Header(1);
        U32(badType, 7); Footer(badType);
        JumpListFile.Parse(badType.ToArray()).Complete.Should().BeFalse();

        JumpListFile.Parse([1, 2]).Complete.Should().BeFalse();
    }

    [Fact]
    public void Absurd_counts_do_not_allocate()
    {
        var file = Header(1);
        U32(file, 2); U32(file, uint.MaxValue);
        JumpListFile.Parse(file.ToArray()).Complete.Should().BeFalse();
        JumpListFile.Parse(Header(uint.MaxValue).ToArray()).Complete.Should().BeFalse();
    }

    // ---- Hash del AUMID ----

    [Theory]
    // Nombres de archivo reales de Windows 11 para esos AUMID.
    [InlineData("Microsoft.Windows.Explorer", "f01b4d95cf55d32a")]
    [InlineData("Microsoft.VisualStudioCode", "1ced32d74a95c7bc")]
    [InlineData("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "ff99ba2fb2e34b73")]
    [InlineData(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe", "590aee7bdd69b59b")]
    // Sin ceros a la izquierda: 15 dígitos.
    [InlineData(@"{6D809377-6AF0-444B-8957-A3773F02200E}\LGHUB\lghub.exe", "c4aa4cf5d6fa3ab")]
    public void Hash_matches_windows_file_names(string appId, string hash)
    {
        JumpListAppId.Hash(appId).Should().Be(hash);
        JumpListAppId.Hash(appId.ToLowerInvariant()).Should().Be(hash); // se hashea en mayúsculas
        JumpListAppId.FileName(appId).Should().Be(hash + ".customDestinations-ms");
    }

    [Fact]
    public void No_app_id_no_file()
    {
        JumpListAppId.Hash(null).Should().BeEmpty();
        JumpListAppId.FileName("  ").Should().BeEmpty();
    }

    // ---- AUMID implícito ----

    private static readonly KnownFolderPrefix[] Folders =
    [
        new(@"C:\WINDOWS\system32", JumpListAppId.SystemGuid),
        new(@"C:\WINDOWS\SysWOW64", JumpListAppId.SystemX86Guid),
        new(@"C:\WINDOWS", JumpListAppId.WindowsGuid),
        new(@"C:\Program Files", JumpListAppId.ProgramFilesX64Guid),
        new(@"C:\Program Files (x86)\", JumpListAppId.ProgramFilesX86Guid),
    ];

    [Theory]
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", JumpListAppId.SystemGuid + @"\WindowsPowerShell\v1.0\powershell.exe")]
    [InlineData(@"C:\Windows\SysWOW64\notepad.exe", JumpListAppId.SystemX86Guid + @"\notepad.exe")]
    [InlineData(@"C:\Windows\regedit.exe", JumpListAppId.WindowsGuid + @"\regedit.exe")]
    [InlineData(@"C:\Program Files\LGHUB\lghub.exe", JumpListAppId.ProgramFilesX64Guid + @"\LGHUB\lghub.exe")]
    [InlineData(@"""C:\Program Files (x86)\Steam\steam.exe""", JumpListAppId.ProgramFilesX86Guid + @"\Steam\steam.exe")]
    [InlineData(@"C:\Users\u\AppData\Roaming\Spotify\Spotify.exe", @"C:\Users\u\AppData\Roaming\Spotify\Spotify.exe")]
    [InlineData(@"C:\Program FilesX\app.exe", @"C:\Program FilesX\app.exe")] // prefijo de texto, no de carpeta
    [InlineData(@"C:/Windows/System32/cmd.exe", JumpListAppId.SystemGuid + @"\cmd.exe")]
    public void Implicit_app_id_replaces_the_longest_known_folder(string exe, string expected) =>
        JumpListAppId.ImplicitAppId(exe, Folders).Should().Be(expected);

    [Fact]
    public void Implicit_app_id_of_nothing_is_empty() => JumpListAppId.ImplicitAppId("", Folders).Should().BeEmpty();

    private static TaskWindow W(string exe, string aumid = "") => new(1, "t", aumid, exe, false);

    private static ResolvedPin Pin(string target, string aumid = "", string path = "") =>
        new(new PinnedApp { Name = "p", Path = path.Length > 0 ? path : target, AppUserModelId = aumid }, aumid, target);

    private const string Chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
    private const string ChromeImplicit = JumpListAppId.ProgramFilesX64Guid + @"\Google\Chrome\Application\chrome.exe";

    private static IReadOnlyList<string> C(TaskButton b, Func<TaskWindow, string>? process = null, Func<string, string>? shortcut = null) =>
        JumpListAppId.Candidates(b, Folders, process, shortcut);

    [Fact]
    public void Candidates_go_explicit_then_package_then_shortcut_then_implicit()
    {
        C(new TaskButton("k", -1, null, [W(Chrome, "Chrome")])).Should().Equal("Chrome", ChromeImplicit);
        C(new TaskButton("k", 0, Pin(Chrome, "Chrome.Pinned"), [W(Chrome, "Chrome.Profile1")]))
            .Should().Equal("Chrome.Pinned", "Chrome.Profile1", ChromeImplicit);
        C(new TaskButton("k", 0, Pin(Chrome, path: @"C:\x\Chrome.lnk"), [W(Chrome, "chrome")])).Should().Equal("chrome", ChromeImplicit);
        C(new TaskButton("k", 0, Pin(Chrome), [])).Should().Equal(ChromeImplicit);
        C(new TaskButton("k", -1, null, [W(@"C:\Windows\explorer.exe")]))
            .Should().Equal(AppIdentity.ExplorerAumid, JumpListAppId.WindowsGuid + @"\explorer.exe");
        // Un .lnk sin resolver no es un ejecutable: sin candidatos.
        C(new TaskButton("k", 0, Pin("", path: @"C:\x\App.lnk"), [])).Should().BeEmpty();

        const string Term = @"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.24_x64__8wekyb3d8bbwe\WindowsTerminal.exe";
        C(new TaskButton("k", -1, null, [W(Term)]), _ => "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", _ => "Term.Lnk")
            .Should().Equal("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "Term.Lnk",
                JumpListAppId.ProgramFilesX64Guid + @"\WindowsApps\Microsoft.WindowsTerminal_1.24_x64__8wekyb3d8bbwe\WindowsTerminal.exe");
    }

    [Fact]
    public void Package_aumid_is_only_asked_for_windows_without_one()
    {
        var asked = new List<long>();
        C(new TaskButton("k", -1, null, [new TaskWindow(1, "a", "App.Id", Chrome, false), new TaskWindow(2, "b", "", Chrome, false)]),
            w => { asked.Add(w.Handle); return ""; });
        asked.Should().Equal(2L);
    }

    private const string DiscordApp = @"C:\Users\u\AppData\Local\Discord\app-1.0.9271\Discord.exe";

    private static readonly ShortcutAppId[] Shortcuts =
    [
        new(@"C:\Users\u\AppData\Local\Discord\Update.exe", "com.squirrel.Discord.Other"),
        new(@"C:\Users\u\AppData\Local\Discord\Discord.exe", "com.squirrel.Discord.Discord"),
        new(@"C:\Users\u\AppData\Local\CapCut\Apps\CapCut.exe", "Bytedance.CapCut"),
        new(@"C:\Users\u\AppData\Local\Programs\Exact\Exact.exe", ""),
    ];

    [Theory]
    [InlineData(@"C:\Users\u\AppData\Local\CapCut\Apps\CapCut.exe", "Bytedance.CapCut")]
    [InlineData(@"c:/users/U/appdata/local/capcut/apps/CAPCUT.EXE", "Bytedance.CapCut")]
    [InlineData(DiscordApp, "com.squirrel.Discord.Discord")] // lanzador de Squirrel en una carpeta que lo contiene
    [InlineData(@"C:\Users\u\AppData\Local\Discord\Discord.exe", "com.squirrel.Discord.Discord")]
    [InlineData(@"C:\Users\u\AppData\Local\DiscordX\app-1\Discord.exe", "")] // "Discord" es prefijo de texto, no carpeta
    [InlineData(@"C:\Users\u\AppData\Local\Discord\app-1.0.9271\Updater.exe", "")] // otro nombre de archivo
    [InlineData(@"C:\Users\u\AppData\Local\Programs\Exact\Exact.exe", "")] // acceso directo sin AUMID
    [InlineData("", "")]
    public void Shortcut_aumid_matches_exact_target_or_launcher_above(string exe, string expected) =>
        JumpListAppId.FromShortcuts(Shortcuts, exe).Should().Be(expected);

    [Fact]
    public void Shortcut_match_prefers_exact_then_deepest_launcher()
    {
        ShortcutAppId[] s =
        [
            new(@"C:\A\app.exe", "Shallow"),
            new(@"C:\A\B\app.exe", "Deep"),
            new(@"C:\A\B\C\app.exe", "Exact"),
        ];
        JumpListAppId.FromShortcuts(s, @"C:\A\B\C\app.exe").Should().Be("Exact");
        JumpListAppId.FromShortcuts(s, @"C:\A\B\D\app.exe").Should().Be("Deep");
        JumpListAppId.FromShortcuts(s, @"C:\A\X\app.exe").Should().Be("Shallow");
    }

    // ---- Imágenes de apps empaquetadas ----

    private const string Install = @"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.24_x64__8wekyb3d8bbwe";
    private const string Packages = @"C:\Users\u\AppData\Local\Packages";
    private const string Wa = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm";

    [Theory]
    [InlineData("5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App", Wa)]
    [InlineData("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", "Microsoft.WindowsTerminal_8wekyb3d8bbwe")]
    [InlineData("Helium.35A4C3XKL7BV5JKN7P3PILAM5U", "")]
    [InlineData(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\cmd.exe", "")]
    [InlineData("NoFamily!App", "")]
    [InlineData(null, "")]
    public void Family_name_comes_from_a_packaged_aumid(string? aumid, string family) =>
        PackageAssets.FamilyNameOf(aumid).Should().Be(family);

    [Theory]
    [InlineData("ms-appx:///ProfileIcons/{61c54bbd}.png", Install + @"\ProfileIcons\{61c54bbd}.png")]
    [InlineData("ms-appx://Microsoft.WindowsTerminal/ProfileIcons/vs-cmd.png", Install + @"\ProfileIcons\vs-cmd.png")]
    [InlineData("MS-APPX:///Assets/My%20Logo.png?x=1", Install + @"\Assets\My Logo.png")]
    [InlineData("ms-appdata:///local/ContactPictures/contact_1.png", Packages + @"\" + Wa + @"\LocalState\ContactPictures\contact_1.png")]
    [InlineData("ms-appdata:///roaming/a.png", Packages + @"\" + Wa + @"\RoamingState\a.png")]
    [InlineData("ms-appdata:///temp/a.png", Packages + @"\" + Wa + @"\TempState\a.png")]
    [InlineData("ms-appdata:///other/a.png", "")]
    [InlineData("ms-appdata:///local/", "")]
    [InlineData("ms-appx:///../../Windows/x.png", "")] // no sale del paquete
    [InlineData("file:///C:/Users/u/pic.jpg", @"C:\Users\u\pic.jpg")]
    [InlineData(@"C:\Icons\a.png", @"C:\Icons\a.png")]
    [InlineData("https://example.com/a.png", "")]
    [InlineData("relative/a.png", "")]
    [InlineData("", "")]
    public void Logo_uris_map_to_files(string uri, string expected) =>
        PackageAssets.Resolve(uri, Install, Wa, Packages).Should().Be(expected);

    [Fact]
    public void Uris_without_what_they_need_resolve_to_nothing()
    {
        PackageAssets.Resolve("ms-appx:///a.png", "", Wa, Packages).Should().BeEmpty();
        PackageAssets.Resolve("ms-appdata:///local/a.png", Install, "", Packages).Should().BeEmpty();
    }

    [Fact]
    public void Exact_asset_wins_over_variants()
    {
        PackageAssets.PickVariant("logo.png", ["logo.scale-100.png", "LOGO.png"], 16, darkTheme: true).Should().Be("LOGO.png");
    }

    [Theory]
    [InlineData(16, "a.scale-100.png")]
    [InlineData(20, "a.scale-150.png")] // la más chica por arriba
    [InlineData(32, "a.scale-200.png")]
    [InlineData(64, "a.scale-200.png")] // ninguna alcanza: la más grande
    public void Scale_variant_closest_above(int px, string expected) =>
        PackageAssets.PickVariant("a.png", ["a.scale-200.png", "a.scale-100.png", "a.scale-150.png", "b.scale-100.png"], px, true)
            .Should().Be(expected);

    [Fact]
    public void Target_size_and_theme_variants()
    {
        string[] calc = ["S.targetsize-16_contrast-black.png", "S.targetsize-16_contrast-white.png", "S.targetsize-24_contrast-black.png"];
        PackageAssets.PickVariant("S.png", calc, 16, darkTheme: true).Should().Be("S.targetsize-16_contrast-black.png");
        PackageAssets.PickVariant("S.png", calc, 16, darkTheme: false).Should().Be("S.targetsize-16_contrast-white.png");
        PackageAssets.PickVariant("S.png", [.. calc, "S.targetsize-24.png"], 16, darkTheme: true).Should().Be("S.targetsize-24.png");

        string[] store = ["p.theme-dark.png", "p.theme-light.png"];
        PackageAssets.PickVariant("p.png", store, 16, darkTheme: true).Should().Be("p.theme-dark.png");
        PackageAssets.PickVariant("p.png", store, 16, darkTheme: false).Should().Be("p.theme-light.png");

        PackageAssets.PickVariant("x.png", ["x.targetsize-16_contrast-high.png", "x.targetsize-48.png"], 16, true).Should().Be("x.targetsize-48.png");
        PackageAssets.PickVariant("x.png", ["x.targetsize-16_altform-unplated.png", "x.targetsize-32.png"], 16, true)
            .Should().Be("x.targetsize-16_altform-unplated.png");
    }

    [Fact]
    public void Other_files_are_not_variants()
    {
        PackageAssets.PickVariant("logo.png", ["logo.wide.scale-100.png", "logo2.scale-100.png", "logo.scale-100.jpg"], 16, true).Should().BeNull();
        PackageAssets.PickVariant("noext", ["noext.scale-100"], 16, true).Should().BeNull();
    }

    // ---- Filas del menú ----

    private static readonly JumpListFileEntry Blob = new(JumpListFile.ShellLinkClsid, []);
    private static JumpListItem I(string title) => new(title, false, Blob);
    private static readonly JumpListItem Sep = new("", true, Blob);

    private static string Describe(IReadOnlyList<JumpListRow> rows) => string.Join(" ", rows.Select(r => r.Kind switch
    {
        JumpListRowKind.Header => $"[{(r.Category.Kind == JumpListFileCategoryKind.Tasks ? "T" : r.Category.Name)}]",
        JumpListRowKind.Separator => "-",
        _ => r.Item!.Title,
    }));

    [Fact]
    public void Menu_rows_put_custom_categories_first_and_tasks_last()
    {
        var list = new JumpList([
            new JumpListCategory(JumpListFileCategoryKind.Tasks, "", [I("Nueva ventana"), I("Incógnito")]),
            new JumpListCategory(JumpListFileCategoryKind.Custom, "Cerradas", [I("a"), I("b")]),
        ]);
        Describe(JumpListMenu.Rows(list)).Should().Be("[Cerradas] a b [T] Nueva ventana Incógnito");
    }

    [Fact]
    public void Menu_rows_normalize_separators_and_skip_empty_categories()
    {
        var list = new JumpList([
            new JumpListCategory(JumpListFileCategoryKind.Custom, "Vacía", [Sep, I("")]),
            new JumpListCategory(JumpListFileCategoryKind.Tasks, "", [Sep, I("Tienda"), Sep, Sep, I("Biblioteca"), I(""), Sep, I("Salir"), Sep]),
        ]);
        Describe(JumpListMenu.Rows(list)).Should().Be("[T] Tienda - Biblioteca - Salir");
        JumpListMenu.Rows(JumpList.Empty).Should().BeEmpty();
    }
}
