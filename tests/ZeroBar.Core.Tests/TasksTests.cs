using FluentAssertions;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Core.Tests;

public class TasksTests
{
    private const string Chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
    private const string Code = @"C:\Users\u\AppData\Local\Programs\Microsoft VS Code\Code.exe";
    private const string Explorer = @"C:\Windows\explorer.exe";

    private static TaskWindow W(long h, string exe = "", string aumid = "", bool active = false, bool min = false,
        bool flash = false, long last = 0, bool uwp = false, string title = "", bool normal = true) =>
        new(h, title.Length > 0 ? title : $"w{h}", aumid, exe, uwp)
        { IsActive = active, IsMinimized = min, IsFlashing = flash, LastActivated = last, CanMinimize = normal };

    private static ResolvedPin Pin(string name, string target = "", string aumid = "", string path = "") =>
        new(new PinnedApp { Name = name, Path = path.Length > 0 ? path : target, AppUserModelId = aumid }, aumid, target);

    private static TaskButton Button(params TaskWindow[] windows) => new("k", -1, null, windows);

    // ---- AppIdentity ----

    [Fact]
    public void Paths_compare_normalized()
    {
        AppIdentity.NormalizePath("  \"C:/Program Files/App/App.EXE\" ").Should().Be(@"c:\program files\app\app.exe");
        AppIdentity.NormalizePath(null).Should().BeEmpty();
    }

    [Fact]
    public void Explorer_windows_get_the_explorer_aumid()
    {
        AppIdentity.EffectiveAumid("", Explorer).Should().Be(AppIdentity.ExplorerAumid);
        AppIdentity.EffectiveAumid("", @"C:\Windows\System32\notepad.exe").Should().BeEmpty();
        AppIdentity.EffectiveAumid("X.Y", Explorer).Should().Be("X.Y");
    }

    [Fact]
    public void Window_key_prefers_aumid_then_exe_then_handle()
    {
        AppIdentity.KeyOf(W(1, Chrome, "Chrome")).Should().Be("aumid:chrome");
        AppIdentity.KeyOf(W(1, Code)).Should().Be("exe:" + Code.ToLowerInvariant());
        AppIdentity.KeyOf(W(7)).Should().Be("hwnd:7");
    }

    [Fact]
    public void Pin_matches_by_aumid_when_both_have_one()
    {
        var pin = Pin("Chrome", Chrome, "Chrome");
        AppIdentity.Matches(pin, W(1, Chrome, "Chrome")).Should().BeTrue();
        AppIdentity.Matches(pin, W(1, Chrome, "Chrome.Profile2")).Should().BeFalse("otro perfil es otra app aunque sea el mismo exe");
    }

    [Fact]
    public void Pin_matches_by_exe_when_an_aumid_is_missing()
    {
        AppIdentity.Matches(Pin("Code", Code), W(1, Code.ToUpperInvariant())).Should().BeTrue();
        AppIdentity.Matches(Pin("Code", Code, "Some.Aumid"), W(1, Code)).Should().BeTrue();
        AppIdentity.Matches(Pin("Code", Code), W(1, Chrome)).Should().BeFalse();
        AppIdentity.Matches(Pin("Store", aumid: "App_x!App"), W(1, "")).Should().BeFalse();
    }

    [Fact]
    public void File_explorer_shortcut_matches_explorer_windows()
    {
        var pin = Pin("File Explorer", target: "", aumid: AppIdentity.ExplorerAumid, path: @"C:\pins\File Explorer.lnk");
        AppIdentity.Matches(pin, W(1, Explorer)).Should().BeTrue();
        AppIdentity.KeyOf(pin).Should().Be(AppIdentity.KeyOf(W(1, Explorer)));
    }

    [Fact]
    public void Unresolved_pin_uses_exe_as_target_but_not_a_shortcut()
    {
        ResolvedPin.Unresolved(new PinnedApp { Path = Code }).TargetPath.Should().Be(Code);
        ResolvedPin.Unresolved(new PinnedApp { Path = @"C:\x\App.lnk" }).TargetPath.Should().BeEmpty();
    }

    // ---- Apps que cambian de carpeta al actualizarse (Squirrel) y perfiles de navegador ----

    private const string Discord = @"C:\Users\u\AppData\Local\Discord\";
    private const string Helium = @"C:\Users\u\AppData\Local\imput\Helium\Application\chrome.exe";
    private const string HeliumId = "Helium.35A4C3XKL7BV5JKN7P3PILAM5U", HeliumCut = "Helium.35A4C3XKBV5JKN7P3PILAM5U.UserData.";

    [Fact]
    public void Pin_to_an_old_version_folder_matches_the_updated_app_and_is_not_repeated()
    {
        var old = new PinnedApp { Name = "Discord", Path = Discord + @"app-1.0.9271\Discord.exe" };
        var current = new PinnedApp { Name = "Discord", Path = Discord + @"app-1.0.9273\Discord.exe" };
        PinList.Normalize([current, old]).Should().Equal(current);
        PinList.Add([old], current).Should().Equal(old);

        var buttons = TaskList.Build([ResolvedPin.Unresolved(old)], [W(1, current.Path), W(2, Discord + "Discord.exe"), W(3, Discord + @"phoenix-2.0.101321\Discord.exe")]);
        buttons.Should().ContainSingle().Which.Windows.Should().HaveCount(3);
    }

    [Fact]
    public void Versioned_exe_opens_the_launcher_then_the_saved_path_then_the_newest_version()
    {
        string saved = Discord + @"app-1.0.9271\Discord.exe", launcher = Discord + "Discord.exe";
        string[] folders = [Discord + "app-1.0.9059", Discord + "app-1.0.998", Discord + "app-1.0.9273", Discord + "packages"];
        string Open(string path, params string[] files) => VersionedExe.Current(path, f => files.Contains(f), _ => folders);

        Open(saved, launcher, saved).Should().Be(launcher);
        Open(saved, saved, folders[2] + @"\Discord.exe").Should().Be(saved);
        Open(saved, folders[2] + @"\Discord.exe", folders[1] + @"\Discord.exe").Should().Be(folders[2] + @"\Discord.exe");
        Open(saved).Should().Be(saved);
        Open(Code, launcher).Should().Be(Code);
        VersionedExe.LauncherOf(@"C:\a\python-3.12.1\python.exe").Should().Be(@"C:\a\python-3.12.1\python.exe", "una copia portable es otra app");
        VersionedExe.LauncherOf(@"C:\a\app-data\x.exe").Should().Be(@"C:\a\app-data\x.exe", "no es una versión");
    }

    [Theory]
    [InlineData(HeliumCut + "SystemProfile", true)]
    [InlineData(HeliumCut + "Profile2", true)]
    [InlineData(HeliumId, true)] // perfil Default: el id entero, sin recortar
    [InlineData("Helium.35A4C3XKBV5JKN7P3PILAM5U._crx_abcdefgh.UserData.Profile1", false)] // app web
    [InlineData("Otra.35A4C3XKBV5JKN7P3PILAM5U.UserData.Profile1", false)]
    public void Browser_pin_takes_the_windows_of_its_other_profiles(string windowAumid, bool same)
    {
        var buttons = TaskList.Build([Pin("Helium", Helium, HeliumCut + "Profile1")], [W(1, Helium, windowAumid)]);
        buttons.Should().HaveCount(same ? 1 : 2);
    }

    [Fact]
    public void Browser_shortcut_keeps_its_profile_and_an_exact_pin_wins()
    {
        var plain = Pin("Helium", Helium, HeliumCut + "Profile1");
        var shortcut = Pin("Trabajo", Helium, HeliumCut + "Profile2", path: @"C:\pins\Trabajo.lnk");
        TaskList.Build([shortcut], [W(1, Helium, HeliumCut + "Profile1")]).Should().HaveCount(2);

        var buttons = TaskList.Build([plain, shortcut], [W(1, Helium, HeliumCut + "Profile2"), W(2, Helium, HeliumCut + "SystemProfile")]);
        buttons.Should().HaveCount(2);
        buttons[0].Windows.Select(w => w.Handle).Should().Equal(2);
        buttons[1].Windows.Select(w => w.Handle).Should().Equal(1);
    }

    // ---- TaskList ----

    [Fact]
    public void Pins_come_first_in_order_then_running_apps_in_order_of_appearance()
    {
        var pins = new[] { Pin("Code", Code), Pin("Chrome", Chrome, "Chrome") };
        var windows = new[] { W(1, @"C:\a\notepad.exe"), W(2, Chrome, "Chrome"), W(3, @"C:\a\calc.exe"), W(4, @"C:\a\notepad.exe") };

        var buttons = TaskList.Build(pins, windows);

        buttons.Select(b => b.Name).Should().Equal("Code", "Chrome", "w1", "w3");
        buttons[0].Windows.Should().BeEmpty();
        buttons[0].PinIndex.Should().Be(0);
        buttons[1].Windows.Select(w => w.Handle).Should().Equal(2);
        buttons[2].Windows.Select(w => w.Handle).Should().Equal(1, 4);
        buttons[2].IsPinned.Should().BeFalse();
        buttons.Select(b => b.Key).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Window_goes_to_the_first_matching_pin_and_duplicate_pins_get_unique_keys()
    {
        var pins = new[] { Pin("Code", Code), Pin("Code (exe)", Code) };
        var buttons = TaskList.Build(pins, [W(1, Code)]);
        buttons.Should().HaveCount(2);
        buttons[0].Windows.Should().HaveCount(1);
        buttons[1].Windows.Should().BeEmpty();
        buttons[0].Key.Should().NotBe(buttons[1].Key);
    }

    [Fact]
    public void Keys_are_stable_when_windows_come_and_go()
    {
        var pins = new[] { Pin("Code", Code) };
        var a = TaskList.Build(pins, []);
        var b = TaskList.Build(pins, [W(1, Code), W(2, Chrome)]);
        b[0].Key.Should().Be(a[0].Key);
    }

    [Fact]
    public void Button_state_and_texts()
    {
        var b = Button(W(1, Code, active: true, title: "main.cs - Code"));
        b.IsActive.Should().BeTrue();
        b.ToolTip.Should().Be("main.cs - Code");
        Button(W(1, Code, active: true, min: true)).IsActive.Should().BeFalse();
        Button(W(1, Code, flash: true)).IsFlashing.Should().BeTrue();
        Button(W(1, Code, flash: true), W(2, Code, active: true)).IsFlashing.Should().BeFalse();
        new TaskButton("k", 0, Pin("Code", Code), [W(1, Code), W(2, Code)]).ToolTip.Should().Be("Code");
    }

    // ---- TaskActions ----

    [Fact]
    public void Click_on_pinned_without_windows_launches_it()
    {
        var pin = Pin("Code", Code);
        var action = TaskActions.OnClick(new TaskButton("k", 0, pin, []), TaskClick.Primary);
        action.Kind.Should().Be(TaskActionKind.Launch);
        action.App.Should().Be(pin.App);
    }

    [Fact]
    public void Click_minimizes_when_window_is_the_real_foreground_even_if_shell_state_is_stale()
    {
        TaskActions.OnClick(Button(W(5, Code)), TaskClick.Primary, foreground: 5).Should().Be(new TaskAction(TaskActionKind.Minimize, 5));
        TaskActions.OnClick(Button(W(5, Code)), TaskClick.Primary, foreground: 9).Should().Be(new TaskAction(TaskActionKind.Activate, 5));
        TaskActions.OnClick(Button(W(5, Code, min: true)), TaskClick.Primary, foreground: 5).Should().Be(new TaskAction(TaskActionKind.Activate, 5));
        TaskActions.OnClick(Button(W(5, Code), W(6, Code)), TaskClick.Primary, foreground: 5).Should().Be(new TaskAction(TaskActionKind.Activate, 6));
    }

    [Fact]
    public void Click_ignores_windows_without_minimize_box()
    {
        // WhatsApp: ventana normal al frente + "Voice call" sin minimizar -> minimiza la normal.
        TaskActions.OnClick(Button(W(1, Code, active: true), W(2, Code, normal: false)), TaskClick.Primary)
            .Should().Be(new TaskAction(TaskActionKind.Minimize, 1));
        // Dos normales + una no normal: ciclo solo entre normales.
        TaskActions.OnClick(Button(W(1, Code, active: true), W(2, Code, normal: false), W(3, Code)), TaskClick.Primary)
            .Should().Be(new TaskAction(TaskActionKind.Activate, 3));
        // La no normal al frente: activa la normal más reciente.
        TaskActions.OnClick(Button(W(1, Code, last: 1), W(2, Code, active: true, normal: false), W(3, Code, last: 5)), TaskClick.Primary)
            .Should().Be(new TaskAction(TaskActionKind.Activate, 3));
        // Ninguna al frente: la normal más reciente, aunque la no normal sea más reciente.
        TaskActions.OnClick(Button(W(1, Code, last: 1), W(2, Code, last: 9, normal: false)), TaskClick.Primary)
            .Should().Be(new TaskAction(TaskActionKind.Activate, 1));
        // Todas no normales: comportamiento anterior (una sola al frente -> minimiza; varias -> ciclo).
        TaskActions.OnClick(Button(W(1, Code, active: true, normal: false)), TaskClick.Primary)
            .Should().Be(new TaskAction(TaskActionKind.Minimize, 1));
        TaskActions.OnClick(Button(W(1, Code, active: true, normal: false), W(2, Code, normal: false)), TaskClick.Primary)
            .Should().Be(new TaskAction(TaskActionKind.Activate, 2));
    }

    [Fact]
    public void Click_activates_or_minimizes_a_single_window()
    {
        TaskActions.OnClick(Button(W(5, Code)), TaskClick.Primary).Should().Be(new TaskAction(TaskActionKind.Activate, 5));
        TaskActions.OnClick(Button(W(5, Code, active: true)), TaskClick.Primary).Should().Be(new TaskAction(TaskActionKind.Minimize, 5));
        TaskActions.OnClick(Button(W(5, Code, active: true, min: true)), TaskClick.Primary)
            .Should().Be(new TaskAction(TaskActionKind.Activate, 5));
    }

    [Fact]
    public void Click_on_a_group_cycles_from_the_active_window_or_picks_the_most_recent()
    {
        var group = Button(W(1, Code), W(2, Code, active: true), W(3, Code));
        TaskActions.OnClick(group, TaskClick.Primary).Handle.Should().Be(3);
        TaskActions.OnClick(Button(W(1, Code), W(2, Code), W(3, Code, active: true)), TaskClick.Primary).Handle.Should().Be(1);
        TaskActions.OnClick(Button(W(1, Code, last: 4), W(2, Code, last: 9), W(3, Code)), TaskClick.Primary).Handle.Should().Be(2);
        TaskActions.OnClick(Button(W(1, Code), W(2, Code)), TaskClick.Primary).Handle.Should().Be(1);
    }

    [Fact]
    public void Drag_hover_brings_the_window_to_front_and_never_minimizes_or_launches()
    {
        TaskActions.OnDragHover(Button(W(5, Code)), canPreview: true).Should().Be(new TaskAction(TaskActionKind.Activate, 5));
        TaskActions.OnDragHover(Button(W(5, Code, active: true, min: true)), canPreview: true).Should().Be(new TaskAction(TaskActionKind.Activate, 5));
        TaskActions.OnDragHover(Button(W(5, Code, active: true)), canPreview: true).Should().Be(TaskAction.None);
        TaskActions.OnDragHover(Button(W(5, Code)), canPreview: true, foreground: 5).Should().Be(TaskAction.None);
        TaskActions.OnDragHover(new TaskButton("k", 0, Pin("Code", Code), []), canPreview: true).Should().Be(TaskAction.None);
    }

    [Fact]
    public void Drag_hover_on_a_group_shows_the_preview_or_the_most_recent_window()
    {
        var group = Button(W(1, Code, last: 4), W(2, Code, last: 9), W(3, Code, last: 20, normal: false));
        TaskActions.OnDragHover(group, canPreview: true).Kind.Should().Be(TaskActionKind.Preview);
        TaskActions.OnDragHover(group, canPreview: false).Should().Be(new TaskAction(TaskActionKind.Activate, 2));
        // La más reciente ya está al frente: no salta a otra (un clic sí ciclaría).
        TaskActions.OnDragHover(Button(W(1, Code), W(2, Code, active: true, last: 9)), canPreview: false).Should().Be(TaskAction.None);
    }

    // ---- Soltar archivos en un botón ----

    [Fact]
    public void Dropped_files_open_with_the_app_of_the_button()
    {
        string[] files = [@"C:\a b\uno.txt", @"D:\dos.png"];
        var pin = Pin("Code", Code);
        FileOpen open = FileDrop.Plan(new TaskButton("k", 0, pin, []), files, _ => false).Should().ContainSingle().Subject;
        open.App.Should().Be(pin.App);
        open.Files.Should().Equal(files);

        // Abierta sin fijar: por su exe. App de la Tienda: por su AUMID. Sin exe ni AUMID: no se acepta.
        FileDrop.Plan(Button(W(1, Code)), files, _ => false).Single().App.Path.Should().Be(Code);
        FileDrop.Plan(Button(W(1, "", "Fam_x!App", uwp: true)), files, _ => false).Single().App.AppUserModelId.Should().Be("Fam_x!App");
        FileDrop.Plan(Button(W(1)), files, _ => false).Should().BeEmpty();
        FileDrop.Plan(new TaskButton("k", 0, Pin("X", aumid: "Escritorio.Sin.Ruta"), []), files, _ => false).Should().BeEmpty();
        FileDrop.Plan(Button(W(1, Code)), [], _ => false).Should().BeEmpty();
    }

    [Fact]
    public void Explorer_only_accepts_folders_one_window_each()
    {
        FileDrop.Plan(Button(W(1, Explorer)), [@"C:\x", @"C:\y"], _ => true).Select(o => o.Files.Single()).Should().Equal(@"C:\x", @"C:\y");
        FileDrop.Plan(Button(W(1, Explorer)), [@"C:\x", @"C:\f.txt"], f => f == @"C:\x").Should().BeEmpty();
        // La fijada es un .lnk sin destino de archivo: se la reconoce por su AUMID y no se lanza el .lnk.
        var pin = Pin("Explorador", aumid: "Microsoft.Windows.Explorer", path: @"C:\p\File Explorer.lnk");
        FileDrop.Plan(new TaskButton("k", 0, pin, []), [@"C:\x"], _ => true).Single().App.Path.Should().EndWithEquivalentOf("explorer.exe");
    }

    [Fact]
    public void Drop_arguments_are_quoted_after_the_ones_of_the_app()
    {
        FileDrop.Arguments("", [@"C:\a b\uno.txt"]).Should().Be("\"C:\\a b\\uno.txt\"");
        FileDrop.Arguments(" --new ", [@"C:\a.txt", @"C:\b.txt"]).Should().Be("--new \"C:\\a.txt\" \"C:\\b.txt\"");
        FileDrop.Arguments("", [@"D:\"]).Should().Be("\"D:\\\\\""); // la barra final va doble: si no, escapa la comilla
        string[] many = Enumerable.Repeat(@"C:\" + new string('x', 200), 200).ToArray();
        FileDrop.Arguments("", many).Should().BeNull();
        FileDrop.Plan(Button(W(1, Code)), many, _ => false).Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"C:\a\App.EXE", true)]
    [InlineData(@"C:\a\App.lnk", true)]
    [InlineData(@"C:\a\doc.pdf", false)]
    [InlineData(null, false)]
    public void Only_programs_and_shortcuts_take_dropped_files(string? path, bool expected) =>
        FileDrop.IsLauncher(path).Should().Be(expected);

    [Fact]
    public void Middle_and_shift_click_launch_another_instance()
    {
        var pin = Pin("Code", Code);
        TaskActions.OnClick(new TaskButton("k", 0, pin, [W(1, Code)]), TaskClick.Middle).App.Should().Be(pin.App);

        var a = TaskActions.OnClick(Button(W(1, Chrome, "Chrome")), TaskClick.ShiftPrimary);
        a.Kind.Should().Be(TaskActionKind.Launch);
        a.App!.Path.Should().Be(Chrome);

        TaskActions.OnClick(Button(W(1)), TaskClick.Middle).Should().Be(TaskAction.None);
    }

    [Fact]
    public void Store_apps_are_pinned_and_launched_by_aumid()
    {
        var pin = TaskActions.PinFor(W(1, @"C:\Program Files\WindowsApps\x\app.exe", "App_x!App", uwp: true), "App");
        pin!.Path.Should().BeEmpty();
        pin.AppUserModelId.Should().Be("App_x!App");

        var desktop = TaskActions.PinFor(W(1, Chrome, "Chrome"), "Chrome");
        desktop!.Path.Should().Be(Chrome);
        desktop.AppUserModelId.Should().Be("Chrome");

        TaskActions.PinFor(W(1), "x").Should().BeNull();
    }

    [Fact]
    public void Menu_items_follow_the_button_state()
    {
        var pin = Pin("Code", Code);
        TaskActions.MenuFor(new TaskButton("k", 0, pin, [])).Should().Equal(TaskMenuItem.OpenApp, TaskMenuItem.Unpin);
        TaskActions.MenuFor(new TaskButton("k", 0, pin, [W(1, Code)]))
            .Should().Equal(TaskMenuItem.OpenApp, TaskMenuItem.Unpin, TaskMenuItem.EndTask, TaskMenuItem.CloseWindow);
        TaskActions.MenuFor(Button(W(1, Code), W(2, Code)))
            .Should().Equal(TaskMenuItem.OpenApp, TaskMenuItem.Pin, TaskMenuItem.EndTask, TaskMenuItem.CloseAll);
        TaskActions.MenuFor(Button(W(1))).Should().Equal(TaskMenuItem.EndTask, TaskMenuItem.CloseWindow);
    }

    [Fact]
    public void End_task_needs_windows_and_none_from_explorer()
    {
        TaskActions.CanEndTask(new TaskButton("k", 0, Pin("Code", Code), [])).Should().BeFalse();
        TaskActions.CanEndTask(Button(W(1, Code))).Should().BeTrue();
        TaskActions.CanEndTask(Button(W(1))).Should().BeTrue();
        TaskActions.CanEndTask(Button(W(1, Explorer))).Should().BeFalse();
        TaskActions.CanEndTask(Button(W(1, Code), W(2, @"C:\WINDOWS\Explorer.EXE"))).Should().BeFalse();
        TaskActions.CanEndTask(Button(W(1, @"C:\tools\notexplorer.exe"))).Should().BeTrue();
        TaskActions.MenuFor(Button(W(1, Explorer))).Should().NotContain(TaskMenuItem.EndTask);
    }

    // ---- PinList ----

    [Fact]
    public void Normalize_drops_empty_and_repeated_pins()
    {
        var list = PinList.Normalize(
        [
            new PinnedApp { Name = " Code ", Path = Code },
            null,
            new PinnedApp { Name = "dup", Path = Code.ToUpperInvariant() },
            new PinnedApp { Name = "empty" },
            new PinnedApp { Name = "store", AppUserModelId = "App_x!App" },
            new PinnedApp { Name = null!, Path = null!, Arguments = null!, AppUserModelId = "Other!App" },
        ]);
        list.Select(p => p.Name).Should().Equal("Code", "store", "");
        list[2].Path.Should().BeEmpty();
    }

    [Fact]
    public void Add_remove_and_move_pins()
    {
        IReadOnlyList<PinnedApp> list = [];
        list = PinList.Add(list, new PinnedApp { Name = "A", Path = @"C:\a.exe" });
        list = PinList.Add(list, new PinnedApp { Name = "B", Path = @"C:\b.exe" });
        list = PinList.Add(list, new PinnedApp { Name = "C", Path = @"C:\c.exe" }, index: 0);
        PinList.Add(list, new PinnedApp { Name = "A again", Path = @"c:\A.EXE" }).Should().BeSameAs(list);
        PinList.Add(list, new PinnedApp { Name = "nothing" }).Should().BeSameAs(list);
        list.Select(p => p.Name).Should().Equal("C", "A", "B");

        PinList.Move(list, 0, 2).Select(p => p.Name).Should().Equal("A", "B", "C");
        PinList.Move(list, 2, 0).Select(p => p.Name).Should().Equal("B", "C", "A");
        PinList.Move(list, 1, 99).Select(p => p.Name).Should().Equal("C", "B", "A");
        PinList.Move(list, 5, 0).Should().BeSameAs(list);
        PinList.RemoveAt(list, 1).Select(p => p.Name).Should().Equal("C", "B");
        PinList.RemoveAt(list, 3).Should().BeSameAs(list);
    }

    [Theory]
    [InlineData(-30, 0)]
    [InlineData(10, 0)]
    [InlineData(45, 1)]
    [InlineData(119, 2)]
    [InlineData(500, 2)]
    public void Drag_target_stays_inside_the_pins(double x, int expected) => PinList.DragTarget(x, 40, 3).Should().Be(expected);

    [Fact]
    public void Open_apps_follow_open_order_then_new_ones_at_the_end_and_unknown_keys_are_ignored()
    {
        var pins = new[] { Pin("Code", Code) };
        var windows = new[] { W(1, @"C:\a\notepad.exe"), W(2, @"C:\a\calc.exe"), W(3, @"C:\a\paint.exe"), W(4, Code) };
        string calc = AppIdentity.KeyOf(W(2, @"C:\a\calc.exe"));
        string paint = AppIdentity.KeyOf(W(3, @"C:\a\paint.exe"));

        var buttons = TaskList.Build(pins, windows, [paint, "exe:gone", calc]);

        buttons.Select(b => b.Name).Should().Equal("Code", "w3", "w2", "w1");
        TaskList.Build(pins, windows, []).Select(b => b.Name).Should().Equal("Code", "w1", "w2", "w3");
        TaskList.Build(pins, windows, [calc, calc]).Select(b => b.Name).Should().Equal("Code", "w2", "w1", "w3");
    }

    [Theory]
    [InlineData(10, 3, 2, true, 0)]
    [InlineData(25, 3, 2, true, 1)]
    [InlineData(45, 3, 2, true, 1)]
    [InlineData(61, 3, 2, true, 2)]
    [InlineData(119, 3, 2, true, 3)]
    [InlineData(120, 3, 2, false, 0)]
    [InlineData(165, 3, 2, false, 1)]
    [InlineData(500, 3, 2, false, 1)]
    [InlineData(-20, 3, 2, true, 0)]
    [InlineData(10, 0, 2, false, 0)]
    [InlineData(70, 0, 2, false, 1)]
    public void Open_drag_target_pins_inside_the_pinned_zone_and_reorders_outside(double x, int pinned, int open, bool toPinned, int index) =>
        PinList.OpenDragTarget(x, 40, pinned, open).Should().Be((toPinned, index));

    [Theory]
    [InlineData(true, 10, 0)]
    [InlineData(true, 500, 2)] // fijada: no sale de las fijadas
    [InlineData(false, 45, 1)] // abierta que cae entre las fijadas: se fija ahí
    [InlineData(false, 119, 3)] // borde derecho de la última fijada: queda justo después
    [InlineData(false, 125, 3)]
    [InlineData(false, 165, 4)]
    [InlineData(false, 500, 4)] // tope: el último botón visible
    public void Drag_slot_is_the_final_row_index(bool pinned, double center, int expected) =>
        PinList.DragSlot(pinned, center, 40, 3, 2).Should().Be(expected);

    [Fact]
    public void Drag_slot_without_pins_is_the_open_index() => PinList.DragSlot(false, 70, 40, 0, 3).Should().Be(1);

    [Theory]
    [InlineData(1, 3, 0, 0)]
    [InlineData(1, 3, 1, 0)] // el arrastrado mismo
    [InlineData(1, 3, 2, -1)]
    [InlineData(1, 3, 3, -1)]
    [InlineData(1, 3, 4, 0)]
    [InlineData(3, 1, 0, 0)]
    [InlineData(3, 1, 1, 1)]
    [InlineData(3, 1, 2, 1)]
    [InlineData(3, 1, 3, 0)]
    [InlineData(2, 2, 1, 0)]
    [InlineData(2, 2, 3, 0)]
    public void Drag_shift_moves_only_the_buttons_between_origin_and_target(int origin, int target, int index, int expected) =>
        PinList.DragShift(origin, target, index).Should().Be(expected);

    [Fact]
    public void Dragging_an_open_app_into_the_pins_shifts_the_ones_it_passes()
    {
        // 3 fijadas + 2 abiertas; la abierta del lugar 4 se suelta en la mitad izquierda de la segunda fijada.
        int target = PinList.DragSlot(false, 45, 40, 3, 2);
        target.Should().Be(1);
        Enumerable.Range(0, 5).Select(i => i == 4 ? 0 : PinList.DragShift(4, target, i)).Should().Equal(0, 1, 1, 1, 0);
    }

    [Fact]
    public void Open_drag_target_ignores_invalid_input()
    {
        PinList.OpenDragTarget(double.NaN, 40, 3, 2).Should().Be((false, 0));
        PinList.OpenDragTarget(double.PositiveInfinity, 40, 3, 2).Should().Be((false, 0));
        PinList.OpenDragTarget(50, 0, 3, 2).Should().Be((false, 0));
        PinList.OpenDragTarget(50, -40, 3, 2).Should().Be((false, 0));
        PinList.OpenDragTarget(500, 40, 3, 0).Should().Be((false, 0));
    }

    [Fact]
    public void Open_keys_move_like_pins()
    {
        string[] keys = ["a", "b", "c"];
        PinList.MoveOpen(keys, 0, 2).Should().Equal("b", "c", "a");
        PinList.MoveOpen(keys, 2, 0).Should().Equal("c", "a", "b");
        PinList.MoveOpen(keys, 1, 99).Should().Equal("a", "c", "b");
        PinList.MoveOpen(keys, 5, 0).Should().BeSameAs(keys);
        PinList.MoveOpen(keys, 1, 1).Should().BeSameAs(keys);
    }

    // ---- TaskMetrics ----

    [Theory]
    [InlineData(1.0, 48)]
    [InlineData(0.5, 48)]
    [InlineData(double.NaN, 48)]
    [InlineData(1.25, 64)]
    [InlineData(1.5, 96)]
    [InlineData(2.0, 96)]
    [InlineData(3.0, 256)]
    [InlineData(20.0, 256)]
    public void IconRequestPx_asks_for_a_standard_size_above_the_shown_one(double scale, int expected) =>
        Assert.Equal(expected, TaskMetrics.IconRequestPx(scale));

    [Fact]
    public void Measure_uses_40_px_cells_and_a_32_px_overflow_button()
    {
        var m = TaskMetrics.Measure(5);
        m.LabeledWidth.Should().Be(200);
        m.IconsOnlyWidth.Should().Be(200);
        ZoneLayout.FitTasks(m, 150).Should().Be(new TasksFit(TasksDisplay.Overflow, 2, 112));
    }

    [Fact]
    public void Split_keeps_order_and_promotes_a_hidden_active_button()
    {
        var buttons = Enumerable.Range(1, 5).Select(i => Button(W(i, $@"C:\{i}.exe", active: i == 5))).ToList();

        var (visible, hidden) = TaskMetrics.Split(buttons, new TasksFit(TasksDisplay.Overflow, 3, 152));
        visible.Select(b => b.Windows[0].Handle).Should().Equal(1, 2, 5);
        hidden.Select(b => b.Windows[0].Handle).Should().Equal(3, 4);

        TaskMetrics.Split(buttons, new TasksFit(TasksDisplay.IconsOnly, 5, 200)).Visible.Should().HaveCount(5);
        TaskMetrics.Split(buttons, new TasksFit(TasksDisplay.Overflow, 0, 32)).Hidden.Should().HaveCount(5);
    }

    // ---- Settings ----

    [Fact]
    public void Pinned_is_null_until_saved_and_round_trips()
    {
        string dir = Path.Combine(Path.GetTempPath(), "zb-tasks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            store.Load().Pinned.Should().BeNull();
            store.Update(s => s with { Pinned = [new PinnedApp { Name = "Code", Path = Code }, new PinnedApp { Name = "x" }] });

            var reloaded = new SettingsStore(store.Path).Load();
            reloaded.Pinned.Should().ContainSingle().Which.Should().Be(new PinnedApp { Name = "Code", Path = Code });
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
