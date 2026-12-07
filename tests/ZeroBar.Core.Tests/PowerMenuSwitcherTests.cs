using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Core.Tests;

public class PowerMenuTests
{
    [Fact]
    public void Actions_list_has_hibernate_only_when_available()
    {
        PowerMenuText.Actions(true).Should().Equal(PowerAction.Lock, PowerAction.SignOut, PowerAction.Sleep, PowerAction.Hibernate, PowerAction.Restart, PowerAction.Shutdown);
        PowerMenuText.Actions(false).Should().Equal(PowerAction.Lock, PowerAction.SignOut, PowerAction.Sleep, PowerAction.Restart, PowerAction.Shutdown);
    }

    [Fact]
    public void Only_sign_out_restart_and_shutdown_need_confirmation()
    {
        PowerMenuText.NeedsConfirmation(PowerAction.SignOut).Should().BeTrue();
        PowerMenuText.NeedsConfirmation(PowerAction.Restart).Should().BeTrue();
        PowerMenuText.NeedsConfirmation(PowerAction.Shutdown).Should().BeTrue();
        PowerMenuText.NeedsConfirmation(PowerAction.Lock).Should().BeFalse();
        PowerMenuText.NeedsConfirmation(PowerAction.Sleep).Should().BeFalse();
        PowerMenuText.NeedsConfirmation(PowerAction.Hibernate).Should().BeFalse();
    }

    [Fact]
    public void Labels_are_bilingual_and_armed_label_follows_the_pattern()
    {
        PowerMenuText.Label(PowerAction.Shutdown, Lang.Es).Should().Be("Apagar");
        PowerMenuText.Label(PowerAction.Shutdown, Lang.En).Should().Be("Shut down");
        PowerMenuText.ArmedLabel(PowerAction.Shutdown, Lang.Es).Should().Be("¿Apagar? Clic de nuevo para confirmar");
        PowerMenuText.ArmedLabel(PowerAction.Shutdown, Lang.En).Should().Be("Shut down? Click again to confirm");
        PowerMenuText.ArmedLabel(PowerAction.Restart, Lang.Es).Should().Be("¿Reiniciar? Clic de nuevo para confirmar");
        PowerMenuText.ArmedLabel(PowerAction.SignOut, Lang.En).Should().Be("Sign out? Click again to confirm");
        foreach (PowerAction a in Enum.GetValues<PowerAction>())
        {
            PowerMenuText.Label(a, Lang.Es).Should().NotBeNullOrWhiteSpace();
            PowerMenuText.Label(a, Lang.En).Should().NotBeNullOrWhiteSpace();
            PowerMenuText.ActionGlyph(a).Should().NotBeNullOrEmpty();
        }
    }

    [Fact]
    public void First_click_arms_second_executes()
    {
        var state = new PowerMenuState();
        state.Click(PowerAction.Shutdown, confirm: true).Should().Be(PowerClick.Armed);
        state.Armed.Should().Be(PowerAction.Shutdown);
        state.Click(PowerAction.Shutdown, confirm: true).Should().Be(PowerClick.Execute);
        state.Armed.Should().BeNull();
    }

    [Fact]
    public void Clicking_another_row_disarms_and_arms_the_new_one()
    {
        var state = new PowerMenuState();
        state.Click(PowerAction.Restart, true);
        state.Click(PowerAction.Shutdown, true).Should().Be(PowerClick.Armed);
        state.Armed.Should().Be(PowerAction.Shutdown);
        // Una acción sin confirmación desarma y ejecuta.
        state.Click(PowerAction.Lock, true).Should().Be(PowerClick.Execute);
        state.Armed.Should().BeNull();
    }

    [Fact]
    public void Without_confirmation_option_every_click_executes()
    {
        var state = new PowerMenuState();
        foreach (PowerAction a in Enum.GetValues<PowerAction>())
        {
            state.Click(a, confirm: false).Should().Be(PowerClick.Execute);
            state.Armed.Should().BeNull();
        }
    }

    [Fact]
    public void Disarm_reports_whether_something_was_armed_and_a_click_after_it_arms_again()
    {
        var state = new PowerMenuState();
        state.Disarm().Should().BeFalse();
        state.Click(PowerAction.SignOut, true);
        state.Disarm().Should().BeTrue();
        state.Click(PowerAction.SignOut, true).Should().Be(PowerClick.Armed);
    }

private static WidgetInstance Power(string? confirm) => new()    {        Id = "p1",        Type = WidgetTypes.PowerMenu,        Settings = confirm is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["confirm"] = confirm },    };
    [Fact]
    public void Confirm_option_defaults_to_on()
    {
        WidgetOptions.PowerConfirm(Power(null)).Should().BeTrue();
        WidgetOptions.PowerConfirm(Power("off")).Should().BeFalse();
        WidgetOptions.PowerConfirm(Power("x")).Should().BeTrue();
        PowerMenuText.ConfirmValue(true).Should().Be("on");
        PowerMenuText.ConfirmValue(false).Should().Be("off");
    }

    [Fact]
    public void Both_widgets_are_registered_with_name_glyph_and_preview_width()
    {
        foreach (string type in new[] { WidgetTypes.PowerMenu, WidgetTypes.Switcher })
        {
            WidgetTypes.IsKnown(type).Should().BeTrue();
            WidgetCatalog.Name(type).Should().NotBe(type);
            WidgetCatalog.Glyph(type).Should().NotBeEmpty();
            BarPreviewLayout.ApproxWidth(type, 48).Should().BeGreaterThan(0);
        }
        WidgetCatalog.Glyph(WidgetTypes.PowerMenu).Should().NotBe(WidgetCatalog.Glyph(WidgetTypes.Switcher));
    }
}

public class WindowSwitcherTests
{
    private static TaskWindow Win(long h, string title, string app = "", long last = 0) =>
        new(h, title, "", "", false) { AppName = app, LastActivated = last };

    private static TaskButton Button(string key, params TaskWindow[] windows) => new(key, -1, null, windows);

    [Fact]
    public void Build_orders_most_recently_active_first_then_taskbar_order()
    {
        var buttons = new[]
        {
            Button("a", Win(1, "uno", "A", last: 0), Win(2, "dos", "A", last: 5)),
            Button("b", Win(3, "tres", "B", last: 9), Win(4, "cuatro", "B", last: 0)),
        };
        WindowSwitcherText.Build(buttons).Select(e => e.Window.Handle).Should().Equal(3, 2, 1, 4);
    }

    [Fact]
    public void Build_with_no_windows_is_empty()
    {
        WindowSwitcherText.Build([]).Should().BeEmpty();
        WindowSwitcherText.Build([Button("a")]).Should().BeEmpty();
    }

    [Fact]
    public void App_name_is_shown_only_when_it_differs_from_the_title()
    {
        var entries = WindowSwitcherText.Build([Button("a", Win(1, "Notepad", "Notepad"), Win(2, "doc.txt - Notepad", "Notepad"), Win(3, "", "Calc"), Win(4, "Sin app", ""))]);
        entries.Single(e => e.Window.Handle == 1).ShowsAppName.Should().BeFalse();
        entries.Single(e => e.Window.Handle == 2).ShowsAppName.Should().BeTrue();
        entries.Single(e => e.Window.Handle == 3).DisplayTitle.Should().Be("Calc");
        entries.Single(e => e.Window.Handle == 3).ShowsAppName.Should().BeFalse();
        entries.Single(e => e.Window.Handle == 4).ShowsAppName.Should().BeFalse();
    }

    [Fact]
    public void Filter_matches_title_or_app_ignoring_case_and_diacritics()
    {
        var entries = WindowSwitcherText.Build([Button("a", Win(1, "Música - Reproductor", "Groove"), Win(2, "Informe final", "Word"), Win(3, "Sin título", "Bloc de notas"))]);
        WindowSwitcherText.Filter(entries, "MUSICA").Select(e => e.Window.Handle).Should().Equal(1);
        WindowSwitcherText.Filter(entries, "word").Select(e => e.Window.Handle).Should().Equal(2);
        WindowSwitcherText.Filter(entries, "titulo").Select(e => e.Window.Handle).Should().Equal(3);
        WindowSwitcherText.Filter(entries, "  informe ").Select(e => e.Window.Handle).Should().Equal(2);
        WindowSwitcherText.Filter(entries, "zzz").Should().BeEmpty();
    }

    [Fact]
    public void Filter_with_empty_query_returns_everything_in_order()
    {
        var entries = WindowSwitcherText.Build([Button("a", Win(1, "a", "x"), Win(2, "b", "y"))]);
        WindowSwitcherText.Filter(entries, null).Should().Equal(entries);
        WindowSwitcherText.Filter(entries, "   ").Should().Equal(entries);
    }

    [Theory]
    [InlineData(-1, 1, 3, 0)]
    [InlineData(-1, -1, 3, 2)]
    [InlineData(0, 1, 3, 1)]
    [InlineData(2, 1, 3, 0)]
    [InlineData(0, -1, 3, 2)]
    [InlineData(1, -1, 3, 0)]
    [InlineData(5, 1, 3, 0)]
    [InlineData(0, 1, 0, -1)]
    public void MoveHighlight_wraps_around(int current, int delta, int count, int expected) =>
        WindowSwitcherText.MoveHighlight(current, delta, count).Should().Be(expected);

    [Fact]
    public void Empty_text_depends_on_filtering_and_language()
    {
        WindowSwitcherText.EmptyText(false, Lang.Es).Should().Be("No hay ventanas abiertas");
        WindowSwitcherText.EmptyText(false, Lang.En).Should().Be("No open windows");
        WindowSwitcherText.EmptyText(true, Lang.Es).Should().Be("Sin resultados");
        WindowSwitcherText.EmptyText(true, Lang.En).Should().Be("No results");
    }
}
