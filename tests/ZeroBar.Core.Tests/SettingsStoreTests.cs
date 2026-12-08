using System.Text;
using FluentAssertions;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ZeroBarTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public SettingsStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private SettingsStore StoreWith(string json, bool bom = false)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        File.WriteAllBytes(FilePath, bom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes);
        return new SettingsStore(FilePath);
    }

    [Fact]
    public void Defaults_match_spec()
    {
        var a = new BarSettings().Appearance;
        a.Mode.Should().Be(BarMode.Floating);
        a.Position.Should().Be(BarEdge.Bottom);
        (a.Height, a.CornerRadius, a.SideMargin, a.EdgeMargin, a.IslandGap).Should().Be((44, 12, 8, 8, 8));
        (a.OutlineWidth, a.OutlineColor, a.OutlineOpacity).Should().Be((1, "#FFFFFF", 8));
        a.BackgroundOpacity.Should().Be(92);
        a.TransparentOpacity.Should().Be(20);
        a.ReserveMargin.Should().BeTrue();
        a.AutoHide.Should().Be(AutoHideMode.Never);
        a.Animations.Should().BeTrue();
    }

    [Fact]
    public void Old_settings_without_onboardingShown_load_as_false()
    {
        var s = StoreWith("""{ "general": { "launchAtStartup": false } }""").Load();

        s.General.OnboardingShown.Should().BeFalse();
    }

    [Fact]
    public void OnboardingShown_survives_a_save_and_load()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new BarSettings { General = new GeneralSettings { OnboardingShown = true } });

        new SettingsStore(FilePath).Load().General.OnboardingShown.Should().BeTrue();
    }

    [Fact]
    public void Flyout_opacity_settings_survive_a_save_and_load()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new BarSettings
        {
            Appearance = new AppearanceSettings
            {
                FlyoutOpacity = 65,
                FlyoutOpacitySame = false,
                FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 45, ["tray"] = 95 },
            },
        });

        var a = new SettingsStore(FilePath).Load().Appearance;
        a.FlyoutOpacity.Should().Be(65);
        a.FlyoutOpacitySame.Should().BeFalse();
        a.FlyoutOpacityByWidget.Should().BeEquivalentTo(new Dictionary<string, int> { ["clock"] = 45, ["tray"] = 95 });
    }

    [Fact]
    public void Old_settings_without_flyout_opacity_load_with_the_defaults()
    {
        var a = StoreWith("""{ "appearance": { "height": 40 } }""").Load().Appearance;

        a.FlyoutOpacity.Should().Be(80);
        a.FlyoutOpacitySame.Should().BeTrue();
        a.FlyoutOpacityByWidget.Should().BeEmpty();
    }

    [Fact]
    public void Old_settings_without_whenZeroStartClosed_load_as_LaunchZeroStart()
    {
        var s = StoreWith("""{ "general": { "launchAtStartup": false } }""").Load();

        s.General.WhenZeroStartClosed.Should().Be(ZeroStartClosedAction.LaunchZeroStart);
    }

    [Fact]
    public void WhenZeroStartClosed_survives_a_save_and_load()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new BarSettings { General = new GeneralSettings { WhenZeroStartClosed = ZeroStartClosedAction.WindowsStart } });

        new SettingsStore(FilePath).Load().General.WhenZeroStartClosed.Should().Be(ZeroStartClosedAction.WindowsStart);
    }

    [Fact]
    public void Unknown_whenZeroStartClosed_loads_as_LaunchZeroStart()
    {
        var s = StoreWith("""{ "general": { "whenZeroStartClosed": "Nope" } }""").Load();

        s.General.WhenZeroStartClosed.Should().Be(ZeroStartClosedAction.LaunchZeroStart);
    }

    [Fact]
    public void Widget_settings_survive_a_save_and_load()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new BarSettings { Zones = ZeroBar.Core.Layout.ZoneLayout.SetWidgetSetting(ZeroBar.Core.Layout.ZoneLayout.CreateDefault(), "media", "visualizer", "off") });

        var loaded = new SettingsStore(FilePath).Load();

        var media = loaded.Zones.Right.Single(w => w.Id == "media");
        media.Settings.Should().Equal(new Dictionary<string, string> { ["visualizer"] = "off" });
        ZeroBar.Core.Layout.WidgetOptions.MediaVisualizer(media).Should().BeFalse();
    }

    [Fact]
    public void Missing_file_gives_defaults_without_writing()
    {
        var store = new SettingsStore(FilePath);
        store.Load().Should().BeEquivalentTo(new BarSettings());
        File.Exists(FilePath).Should().BeFalse();
    }

    [Fact]
    public void Old_partial_json_keeps_its_values_and_fills_the_rest()
    {
        var s = StoreWith("""
            // comentario
            { "appearance": { "mode": "Islands", "height": 40, }, "unknownSection": { "x": 1 } }
            """, bom: true).Load();

        s.Appearance.Mode.Should().Be(BarMode.Islands);
        s.Appearance.Height.Should().Be(40);
        s.Appearance.CornerRadius.Should().Be(12);
        s.General.LaunchAtStartup.Should().BeTrue();
        s.Zones.Center.Select(w => w.Type).Should().Equal("start", "tasks");
    }

    [Fact]
    public void Unknown_enum_values_and_out_of_range_numbers_are_corrected()
    {
        var s = StoreWith("""
            { "appearance": { "mode": "Wobbly", "position": 3, "autoHide": "always", "height": 500, "cornerRadius": -3,
              "islandGap": 0, "backgroundOpacity": 5, "transparentOpacity": 95, "outlineColor": "#abcdef" },
              "general": { "language": "fr" },
              "zones": { "left": null, "center": [ { "id": "x", "type": "tasks" }, { "type": "tasks" } ] } }
            """).Load();

        s.Appearance.Mode.Should().Be(BarMode.Floating);
        s.Appearance.Position.Should().Be(BarEdge.Bottom);
        s.Appearance.AutoHide.Should().Be(AutoHideMode.Always);
        s.Appearance.Height.Should().Be(64);
        s.Appearance.CornerRadius.Should().Be(0);
        s.Appearance.IslandGap.Should().Be(4);
        s.Appearance.BackgroundOpacity.Should().Be(40);
        s.Appearance.TransparentOpacity.Should().Be(80);
        s.Appearance.OutlineColor.Should().Be("#ABCDEF");
        s.General.Language.Should().Be("System");
        s.Zones.Left.Should().BeEmpty();
        s.Zones.Center.Should().ContainSingle().Which.Id.Should().Be("x");
        s.Zones.Right.Should().BeEmpty("la zona vino ausente en un objeto zones presente");
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"appearance\": { \"height\": \"alto\" } }")]
    public void Corrupt_file_is_quarantined_and_defaults_are_used(string json)
    {
        var s = StoreWith(json).Load();

        s.Should().BeEquivalentTo(new BarSettings());
        File.Exists(FilePath).Should().BeFalse();
        Directory.GetFiles(_dir, "settings.corrupt-*.json").Should().ContainSingle();
    }

    [Fact]
    public void Save_round_trips_writes_atomically_and_raises_Changed()
    {
        var store = new SettingsStore(FilePath);
        BarSettings? changed = null;
        store.Changed += s => changed = s;

        var saved = store.Update(s => s with { Appearance = s.Appearance with { Mode = BarMode.Dynamic, CornerRadius = 99 } });

        saved.Appearance.CornerRadius.Should().Be(24, "se normaliza al guardar");
        changed.Should().BeSameAs(saved);
        store.Current.Should().BeSameAs(saved);
        Directory.GetFiles(_dir).Should().ContainSingle().Which.Should().Be(FilePath, "no quedan temporales");
        File.ReadAllText(FilePath).Should().Contain("\"mode\": \"Dynamic\"");

        var reloaded = new SettingsStore(FilePath).Load();
        reloaded.Should().BeEquivalentTo(saved);
    }

    [Fact]
    public void Apply_changes_memory_and_raises_Changed_without_touching_disk_until_Flush()
    {
        var store = new SettingsStore(FilePath);
        int changed = 0, persisted = 0;
        store.Changed += _ => changed++;
        store.Persisted += () => persisted++;

        store.Apply(s => s with { Appearance = s.Appearance with { CornerRadius = 10 } });
        var applied = store.Apply(s => s with { Appearance = s.Appearance with { CornerRadius = 12 } });

        changed.Should().Be(2);
        store.Current.Should().BeSameAs(applied);
        File.Exists(FilePath).Should().BeFalse("Apply no escribe");

        store.Flush().Should().BeTrue();
        persisted.Should().Be(1);
        new SettingsStore(FilePath).Load().Appearance.CornerRadius.Should().Be(12);
    }

    [Fact]
    public void Flush_without_pending_changes_does_nothing_and_Update_clears_pending()
    {
        var store = new SettingsStore(FilePath);
        int persisted = 0;
        store.Persisted += () => persisted++;

        store.Flush().Should().BeFalse();
        store.Apply(s => s with { Appearance = s.Appearance with { CornerRadius = 10 } });
        store.Update(s => s);

        store.Flush().Should().BeFalse("Update ya escribió todo");
        persisted.Should().Be(0);
        File.Exists(FilePath).Should().BeTrue();
    }
}
