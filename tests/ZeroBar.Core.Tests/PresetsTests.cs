using System.Text;
using FluentAssertions;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Presets;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

/// <summary>Presets de la barra: los de fábrica, aplicar/deshacer, guardar/borrar, normalización y "en uso".</summary>
public sealed class PresetsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ZeroBarTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public PresetsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static WidgetInstance W(string type, params (string Key, string Value)[] settings) => new()
    {
        Id = type,
        Type = type,
        Settings = settings.ToDictionary(s => s.Key, s => s.Value),
    };

    private static WidgetInstance G(string id, params WidgetInstance[] children) =>
        new() { Id = id, Type = WidgetTypes.Group, Children = children };

    private static BarPreset Built(string id) => BuiltInPresets.All.Single(p => p.Id == id);

    private static IEnumerable<string> Types(ZoneSettings z) => ZoneLayout.Flatten(z).Select(w => w.Type);

    private static BarSettings Apply(BarSettings s, BarPreset p, bool keep = true) =>
        PresetApplier.Apply(s, p.Appearance, p.Zones, p.NameEs, keep);

    // ---- De fábrica ----

    [Fact]
    public void Built_in_presets_are_the_ten_in_order_with_unique_ids_and_texts()
    {
        BuiltInPresets.All.Select(p => p.Id).Should().Equal(
            "classic", "floating", "islands", "minimal", "topbar", "gamer", "productivity", "developer", "laptop", "dynamic");
        BuiltInPresets.All.Select(p => p.Id).Should().OnlyHaveUniqueItems();
        BuiltInPresets.All.Should().OnlyContain(p => p.NameEs.Length > 0 && p.NameEn.Length > 0 && p.DescriptionEs.Length > 0 && p.DescriptionEn.Length > 0);
    }

    [Fact]
    public void Every_built_in_survives_normalization_with_the_same_types_and_unique_ids()
    {
        foreach (BarPreset p in BuiltInPresets.All)
        {
            ZoneSettings normalized = ZoneLayout.Normalize(p.Zones);
            foreach (BarZone zone in new[] { BarZone.Left, BarZone.Center, BarZone.Right })
                normalized[zone].Select(w => w.Type).Should().Equal(p.Zones[zone].Select(w => w.Type), p.Id);
            ZoneLayout.Flatten(normalized).Select(w => w.Id).Should().OnlyHaveUniqueItems(p.Id);
            ZoneLayout.Flatten(normalized).Select(w => w.Id).Should().Equal(ZoneLayout.Flatten(p.Zones).Select(w => w.Id), p.Id);
            p.Appearance.Normalized().Should().BeEquivalentTo(p.Appearance, p.Id);
        }
    }

    [Fact]
    public void Built_in_widgets_have_no_settings_and_use_the_type_as_id()
    {
        foreach (WidgetInstance w in BuiltInPresets.All.SelectMany(p => ZoneLayout.Flatten(p.Zones)))
        {
            w.Id.Should().Be(w.Type);
            w.Settings.Should().BeEmpty();
        }
    }

    [Fact]
    public void Floating_is_the_default_bar_and_classic_is_docked()
    {
        Built("floating").Appearance.Should().BeEquivalentTo(new AppearanceSettings());
        Types(Built("floating").Zones).Should().Equal(Types(ZoneLayout.CreateDefault()));
        AppearanceSettings classic = Built("classic").Appearance;
        (classic.Mode, classic.Height, classic.CornerRadius, classic.SideMargin, classic.EdgeMargin, classic.OutlineWidth)
            .Should().Be((BarMode.Docked, 48, 0, 0, 0, 0));
        Built("topbar").Appearance.Position.Should().Be(BarEdge.Top);
        Built("gamer").Appearance.OutlineColor.Should().Be(AppearanceSettings.AccentColor);
        Built("laptop").Appearance.AutoHide.Should().Be(AutoHideMode.WhenTouched);
    }

    // ---- Aplicar ----

    [Fact]
    public void Apply_sets_appearance_and_zones_and_keeps_the_rest()
    {
        var current = new BarSettings
        {
            General = new GeneralSettings { LaunchAtStartup = false, Language = "en" },
            Pinned = [new ZeroBar.Core.Tasks.PinnedApp { Name = "A" }],
            Tray = new TraySettings { Shown = ["x"] },
            Presets = [new UserPreset { Id = "u1", Name = "Mía", Appearance = new(), Zones = ZoneLayout.CreateDefault() }],
        };

        BarSettings next = Apply(current, Built("topbar"));

        next.Appearance.Position.Should().Be(BarEdge.Top);
        Types(next.Zones).Should().Equal(Types(Built("topbar").Zones));
        next.General.Should().Be(current.General);
        next.Pinned.Should().BeSameAs(current.Pinned);
        next.Tray.Should().Be(current.Tray);
        next.Presets.Should().BeSameAs(current.Presets);
    }

    [Fact]
    public void Apply_stores_the_previous_bar_as_backup_with_the_applied_name()
    {
        var current = new BarSettings
        {
            Appearance = new AppearanceSettings { Height = 50, Mode = BarMode.Islands },
            Zones = new ZoneSettings { Center = [W("clock", ("date", "Hidden"))] },
        };

        BarSettings next = PresetApplier.Apply(current, Built("classic").Appearance, Built("classic").Zones, "Clásica", keepPanelOpacity: true);

        next.PresetBackup.Should().NotBeNull();
        next.PresetBackup!.AppliedName.Should().Be("Clásica");
        next.PresetBackup.Appearance.Height.Should().Be(50);
        next.PresetBackup.Appearance.Mode.Should().Be(BarMode.Islands);
        next.PresetBackup.Zones.Center.Should().ContainSingle().Which.Settings.Should().ContainKey("date");
    }

    [Fact]
    public void Apply_keeps_panel_opacity_only_for_built_ins()
    {
        var current = new BarSettings
        {
            Appearance = new AppearanceSettings
            {
                FlyoutOpacity = 55,
                FlyoutOpacitySame = false,
                FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 70 },
            },
        };
        var preset = new AppearanceSettings { FlyoutOpacity = 90, FlyoutOpacitySame = true, Height = 40 };

        AppearanceSettings builtIn = PresetApplier.Apply(current, preset, ZoneLayout.CreateDefault(), "x", keepPanelOpacity: true).Appearance;
        AppearanceSettings user = PresetApplier.Apply(current, preset, ZoneLayout.CreateDefault(), "x", keepPanelOpacity: false).Appearance;

        builtIn.Height.Should().Be(40);
        builtIn.FlyoutOpacity.Should().Be(55);
        builtIn.FlyoutOpacitySame.Should().BeFalse();
        builtIn.FlyoutOpacityByWidget.Should().Equal(new Dictionary<string, int> { ["clock"] = 70 });
        user.FlyoutOpacity.Should().Be(90);
        user.FlyoutOpacitySame.Should().BeTrue();
        user.FlyoutOpacityByWidget.Should().BeEmpty();
    }

    [Fact]
    public void Apply_carries_widget_settings_by_type_also_inside_groups()
    {
        var current = new BarSettings
        {
            Zones = new ZoneSettings
            {
                Left = [G("g", W("weather", ("city", "Rosario")))],
                Center = [W("clock", ("date", "Hidden"))],
                Right = [W("notes", ("k", "v"))],
            },
        };
        var presetZones = new ZoneSettings
        {
            Left = [new WidgetInstance { Id = "weather", Type = "weather" }, G("g2", new WidgetInstance { Id = "notes", Type = "notes" })],
            Center = [new WidgetInstance { Id = "clock", Type = "clock" }],
            Right = [new WidgetInstance { Id = "volume", Type = "volume" }],
        };

        ZoneSettings next = PresetApplier.Apply(current, new AppearanceSettings(), presetZones, "x", keepPanelOpacity: true).Zones;

        next.Left[0].Settings.Should().Equal(new Dictionary<string, string> { ["city"] = "Rosario" });
        next.Left[1].Children[0].Settings.Should().Equal(new Dictionary<string, string> { ["k"] = "v" });
        next.Center[0].Settings.Should().Equal(new Dictionary<string, string> { ["date"] = "Hidden" });
        next.Right[0].Settings.Should().BeEmpty();
    }

    [Fact]
    public void Apply_does_not_overwrite_settings_the_preset_already_has()
    {
        var current = new BarSettings { Zones = new ZoneSettings { Center = [W("clock", ("date", "Hidden"))] } };
        var presetZones = new ZoneSettings { Center = [W("clock", ("date", "Always"))] };

        BarSettings next = PresetApplier.Apply(current, new AppearanceSettings(), presetZones, "x", keepPanelOpacity: false);

        next.Zones.Center[0].Settings["date"].Should().Be("Always");
    }

    [Fact]
    public void Apply_leaves_settings_empty_when_the_current_bar_has_none_of_that_type()
    {
        BarSettings next = Apply(new BarSettings(), Built("classic"));

        ZoneLayout.Flatten(next.Zones).Should().OnlyContain(w => w.Settings.Count == 0);
    }

    // ---- Deshacer ----

    [Fact]
    public void RestoreBackup_brings_back_the_previous_bar_and_clears_the_backup()
    {
        var original = new BarSettings
        {
            Appearance = new AppearanceSettings { Height = 52, CornerRadius = 3 },
            Zones = new ZoneSettings { Right = [W("clock", ("date", "Never"))], Center = [W("tasks")] },
        };

        BarSettings restored = PresetApplier.RestoreBackup(Apply(original, Built("topbar")));

        restored.PresetBackup.Should().BeNull();
        restored.Appearance.Height.Should().Be(52);
        restored.Appearance.CornerRadius.Should().Be(3);
        restored.Zones.Right.Should().ContainSingle().Which.Settings["date"].Should().Be("Never");
        Types(restored.Zones).Should().Equal("tasks", "clock");
    }

    [Fact]
    public void RestoreBackup_without_backup_changes_nothing()
    {
        var current = new BarSettings();

        PresetApplier.RestoreBackup(current).Should().BeSameAs(current);
    }

    // ---- Guardar y borrar ----

    [Fact]
    public void SaveCurrent_appends_a_snapshot_with_widget_settings()
    {
        var current = new BarSettings
        {
            Appearance = new AppearanceSettings { Height = 40 },
            Zones = new ZoneSettings { Center = [W("clock", ("date", "Hidden"))] },
        };

        BarSettings saved = PresetApplier.SaveCurrent(PresetApplier.SaveCurrent(current, "Uno", Now), "  Dos  ", Now.AddMinutes(1));

        saved.Presets.Select(p => p.Name).Should().Equal("Uno", "Dos");
        saved.Presets.Select(p => p.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => id.Length > 0);
        saved.Presets[1].SavedAt.Should().Be(Now.AddMinutes(1));
        saved.Presets[0].Appearance.Height.Should().Be(40);
        saved.Presets[0].Zones.Center.Should().ContainSingle().Which.Settings["date"].Should().Be("Hidden");
        saved.Appearance.Should().Be(current.Appearance);
    }

    [Fact]
    public void SaveCurrent_does_nothing_when_the_list_is_full()
    {
        var full = new BarSettings { Presets = Enumerable.Range(0, PresetApplier.MaxUserPresets).Select(i => new UserPreset { Id = $"p{i}", Name = $"P{i}" }).ToList() };

        PresetApplier.SaveCurrent(full, "extra", Now).Should().BeSameAs(full);
    }

    [Fact]
    public void Delete_removes_only_that_preset()
    {
        BarSettings two = PresetApplier.SaveCurrent(PresetApplier.SaveCurrent(new BarSettings(), "A", Now), "B", Now);
        string idA = two.Presets[0].Id;

        BarSettings after = PresetApplier.Delete(two, idA);

        after.Presets.Select(p => p.Name).Should().Equal("B");
        PresetApplier.Delete(after, "no-existe").Should().BeSameAs(after);
    }

    // ---- Normalización ----

    [Fact]
    public void Normalization_fixes_names_ids_and_nulls_and_caps_the_list()
    {
        var dirty = new BarSettings
        {
            Presets =
            [
                null!,
                new UserPreset { Id = "a", Name = "  Con espacios  " },
                new UserPreset { Id = "a", Name = "" },
                new UserPreset { Id = "", Name = new string('x', 80) },
                new UserPreset { Id = "b", Name = null!, Appearance = null!, Zones = null! },
            ],
        };

        IReadOnlyList<UserPreset> list = dirty.Normalized().Presets;

        list.Should().HaveCount(4);
        list.Select(p => p.Id).Should().OnlyHaveUniqueItems().And.OnlyContain(id => id.Length > 0);
        list[0].Id.Should().Be("a");
        list[0].Name.Should().Be("Con espacios");
        list[1].Name.Should().Be("Preset");
        list[2].Name.Should().HaveLength(PresetApplier.MaxNameLength);
        list[3].Name.Should().Be("Preset");
        list[3].Appearance.Should().NotBeNull();
        Types(list[3].Zones).Should().Equal(Types(ZoneLayout.CreateDefault()));

        var many = new BarSettings { Presets = Enumerable.Range(0, 60).Select(i => new UserPreset { Id = $"p{i}", Name = $"P{i}" }).ToList() };
        BarSettings capped = many.Normalized();
        capped.Presets.Should().HaveCount(PresetApplier.MaxUserPresets);
        capped.Presets[0].Id.Should().Be("p0");
        capped.Presets[^1].Id.Should().Be("p49");
    }

    [Fact]
    public void Normalization_normalizes_preset_appearance_zones_and_backup()
    {
        var s = new BarSettings
        {
            Presets = [new UserPreset { Id = "a", Name = "x", Appearance = new AppearanceSettings { Height = 500 }, Zones = new ZoneSettings { Center = [W("clock"), W("clock"), W("nope")] } }],
            PresetBackup = new PresetSnapshot { Appearance = new AppearanceSettings { CornerRadius = 999 }, Zones = new ZoneSettings { Left = [W("clock"), W("clock")] }, AppliedName = "   " },
        };

        BarSettings n = s.Normalized();

        n.Presets[0].Appearance.Height.Should().Be(AppearanceSettings.MaxHeight);
        n.Presets[0].Zones.Center.Should().ContainSingle();
        n.PresetBackup!.Appearance.CornerRadius.Should().Be(AppearanceSettings.MaxCornerRadius);
        n.PresetBackup.Zones.Left.Should().ContainSingle();
        n.PresetBackup.AppliedName.Should().Be("Preset");
    }

    [Fact]
    public void Old_settings_json_without_presets_loads_with_defaults_and_keeps_its_version()
    {
        File.WriteAllText(FilePath, """{ "version": 1, "appearance": { "height": 40 } }""", new UTF8Encoding(false));

        BarSettings s = new SettingsStore(FilePath).Load();

        s.Presets.Should().BeEmpty();
        s.PresetBackup.Should().BeNull();
        s.Appearance.Height.Should().Be(40);
        s.Version.Should().Be(BarSettings.CurrentVersion);
    }

    [Fact]
    public void Null_preset_fields_in_json_become_defaults()
    {
        File.WriteAllText(FilePath, """{ "presets": null, "presetBackup": null }""", new UTF8Encoding(false));

        BarSettings s = new SettingsStore(FilePath).Load();

        s.Presets.Should().BeEmpty();
        s.PresetBackup.Should().BeNull();
    }

    [Fact]
    public void Presets_and_backup_round_trip_through_json()
    {
        var store = new SettingsStore(FilePath);
        BarSettings start = store.Load();
        BarSettings withUser = PresetApplier.SaveCurrent(
            start with { Zones = new ZoneSettings { Center = [W("clock", ("date", "Hidden")), W("tasks")] } }, "Mi barra 1", Now);
        BarSettings applied = Apply(withUser, Built("gamer"));
        store.Save(applied);

        BarSettings loaded = new SettingsStore(FilePath).Load();

        loaded.Presets.Should().ContainSingle();
        loaded.Presets[0].Name.Should().Be("Mi barra 1");
        loaded.Presets[0].SavedAt.Should().Be(Now);
        loaded.Presets[0].Zones.Center[0].Settings["date"].Should().Be("Hidden");
        loaded.PresetBackup.Should().NotBeNull();
        loaded.PresetBackup!.AppliedName.Should().Be(Built("gamer").NameEs);
        loaded.PresetBackup.Zones.Center.Select(w => w.Type).Should().Equal("clock", "tasks");
        loaded.Appearance.OutlineColor.Should().Be(AppearanceSettings.AccentColor);
        File.ReadAllText(FilePath).Should().Contain("\"presets\"").And.Contain("\"presetBackup\"");
    }

    // ---- En uso ----

    [Fact]
    public void Matches_is_true_for_the_applied_preset_even_with_other_panel_opacity_and_widget_settings()
    {
        var current = new BarSettings
        {
            Appearance = new AppearanceSettings { FlyoutOpacity = 45, FlyoutOpacitySame = false, FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 60 } },
            Zones = new ZoneSettings { Center = [W("start"), W("tasks")], Right = [W("tray"), W("network"), W("volume"), W("battery"), W("clock", ("date", "Hidden")), ] },
        };
        BarSettings classic = Apply(current, Built("classic"));

        PresetApplier.Matches(classic, Built("classic").Appearance, Built("classic").Zones, ignorePanelOpacity: true).Should().BeTrue();
        PresetApplier.Matches(classic, Built("floating").Appearance, Built("floating").Zones, ignorePanelOpacity: true).Should().BeFalse();
    }

    [Fact]
    public void Matches_counts_panel_opacity_only_when_asked()
    {
        var current = new BarSettings { Appearance = new AppearanceSettings { FlyoutOpacity = 50 } };
        var other = new AppearanceSettings();

        PresetApplier.Matches(current, other, current.Zones, ignorePanelOpacity: true).Should().BeTrue();
        PresetApplier.Matches(current, other, current.Zones, ignorePanelOpacity: false).Should().BeFalse();
        PresetApplier.Matches(current, current.Appearance, current.Zones, ignorePanelOpacity: false).Should().BeTrue();

        var byWidget = new AppearanceSettings { FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 60 } };
        var sameByWidget = new AppearanceSettings { FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 60 } };
        PresetApplier.Matches(new BarSettings { Appearance = byWidget }, sameByWidget, new BarSettings().Zones, ignorePanelOpacity: false).Should().BeTrue();
    }

    [Fact]
    public void Matches_is_false_when_appearance_or_widget_structure_differ()
    {
        BarSettings floating = Apply(new BarSettings(), Built("floating"));
        BarPreset p = Built("floating");

        PresetApplier.Matches(floating, p.Appearance, p.Zones, true).Should().BeTrue();
        PresetApplier.Matches(floating with { Appearance = floating.Appearance with { Height = 50 } }, p.Appearance, p.Zones, true).Should().BeFalse();
        PresetApplier.Matches(floating with { Zones = ZoneLayout.Add(floating.Zones, BarZone.Left, WidgetTypes.Weather) }, p.Appearance, p.Zones, true).Should().BeFalse();
        PresetApplier.Matches(floating with { Zones = ZoneLayout.Move(floating.Zones, "clock", BarZone.Right, 0) }, p.Appearance, p.Zones, true).Should().BeFalse();
    }

    [Fact]
    public void Matches_ignores_ids_and_compares_group_children()
    {
        var a = new BarSettings { Zones = new ZoneSettings { Center = [G("g1", W("clock"), W("tray"))] } };
        var sameTypes = new ZoneSettings { Center = [G("otro", W("clock"), W("tray"))] };
        var otherChildren = new ZoneSettings { Center = [G("g1", W("clock"), W("volume"))] };
        var flat = new ZoneSettings { Center = [W("clock"), W("tray")] };

        PresetApplier.Matches(a, a.Appearance, sameTypes, true).Should().BeTrue();
        PresetApplier.Matches(a, a.Appearance, otherChildren, true).Should().BeFalse();
        PresetApplier.Matches(a, a.Appearance, flat, true).Should().BeFalse();
    }
}
