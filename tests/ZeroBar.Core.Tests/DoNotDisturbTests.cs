using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class DoNotDisturbTextTests
{
    private static readonly DoNotDisturbState Off = new(true, false, false, true);
    private static readonly DoNotDisturbState On = new(true, true, false, true);
    private static readonly DoNotDisturbState OnByRule = new(true, true, true, true);
    private static readonly DoNotDisturbState OffNoApi = new(true, false, false, false);
    private static readonly DoNotDisturbState OnNoApi = new(true, true, false, false);

    [Fact]
    public void Glyph_is_the_moon_only_when_on_and_available()
    {
        DoNotDisturbText.Glyph(Off).Should().Be("");
        DoNotDisturbText.Glyph(On).Should().Be("");
        DoNotDisturbText.Glyph(OnByRule).Should().Be("");
        DoNotDisturbText.Glyph(DoNotDisturbState.Unavailable).Should().Be("");
        DoNotDisturbText.Glyph(new DoNotDisturbState(false, true, false, true)).Should().Be("");
    }

    [Fact]
    public void Only_the_unavailable_state_is_dimmed()
    {
        DoNotDisturbText.IsDimmed(DoNotDisturbState.Unavailable).Should().BeTrue();
        DoNotDisturbText.IsDimmed(Off).Should().BeFalse();
        DoNotDisturbText.IsDimmed(On).Should().BeFalse();
    }

    [Fact]
    public void Click_toggles_only_when_available_not_by_rule_and_the_internal_api_works()
    {
        DoNotDisturbText.ClickAction(Off).Should().Be(DoNotDisturbAction.Toggle);
        DoNotDisturbText.ClickAction(On).Should().Be(DoNotDisturbAction.Toggle);
        DoNotDisturbText.ClickAction(OnByRule).Should().Be(DoNotDisturbAction.OpenSettings);
        DoNotDisturbText.ClickAction(OffNoApi).Should().Be(DoNotDisturbAction.OpenSettings);
        DoNotDisturbText.ClickAction(OnNoApi).Should().Be(DoNotDisturbAction.OpenSettings);
        DoNotDisturbText.ClickAction(DoNotDisturbState.Unavailable).Should().Be(DoNotDisturbAction.OpenSettings);
        // Disponible = false manda aunque lo demás diga que sí.
        DoNotDisturbText.ClickAction(new DoNotDisturbState(false, false, false, true)).Should().Be(DoNotDisturbAction.OpenSettings);
    }

    [Fact]
    public void Tooltips_in_both_languages()
    {
        DoNotDisturbText.Tooltip(Off, Lang.Es).Should().Be("No molestar: desactivado");
        DoNotDisturbText.Tooltip(Off, Lang.En).Should().Be("Do not disturb: off");
        DoNotDisturbText.Tooltip(On, Lang.Es).Should().Be("No molestar: activado");
        DoNotDisturbText.Tooltip(On, Lang.En).Should().Be("Do not disturb: on");
        DoNotDisturbText.Tooltip(OnByRule, Lang.Es).Should().Be("No molestar: activado por una regla automática · clic para abrir Configuración");
        DoNotDisturbText.Tooltip(OnByRule, Lang.En).Should().Be("Do not disturb: on (automatic rule) · click to open Settings");
        DoNotDisturbText.Tooltip(DoNotDisturbState.Unavailable, Lang.Es).Should().Be("No molestar no está disponible · clic para abrir Configuración");
        DoNotDisturbText.Tooltip(DoNotDisturbState.Unavailable, Lang.En).Should().Be("Do not disturb is unavailable · click to open Settings");
    }

    [Fact]
    public void Tooltip_gets_the_settings_hint_exactly_when_the_click_opens_settings()
    {
        DoNotDisturbState[] states = [Off, On, OnByRule, OffNoApi, OnNoApi, DoNotDisturbState.Unavailable];
        foreach (DoNotDisturbState state in states)
            foreach (Lang lang in new[] { Lang.Es, Lang.En })
            {
                string hint = lang == Lang.En ? "click to open Settings" : "clic para abrir Configuración";
                DoNotDisturbText.Tooltip(state, lang).Contains(hint).Should().Be(DoNotDisturbText.ClickAction(state) == DoNotDisturbAction.OpenSettings, $"{state} {lang}");
            }
        DoNotDisturbText.Tooltip(OffNoApi, Lang.Es).Should().Be("No molestar: desactivado · clic para abrir Configuración");
        DoNotDisturbText.Tooltip(OnNoApi, Lang.En).Should().Be("Do not disturb: on · click to open Settings");
    }

    [Fact]
    public void Resolve_marks_a_rule_only_when_on_with_the_unrestricted_user_profile()
    {
        DoNotDisturbText.Resolve(true, true, QuietHoursProfiles.Unrestricted, true).Should().Be(OnByRule);
        DoNotDisturbText.Resolve(true, true, QuietHoursProfiles.PriorityOnly, true).Should().Be(On);
        DoNotDisturbText.Resolve(true, true, "Microsoft.QuietHoursProfile.AlarmsOnly", true).Should().Be(On);
        DoNotDisturbText.Resolve(true, true, null, true).Should().Be(On); // perfil todavía sin leer
        DoNotDisturbText.Resolve(true, false, QuietHoursProfiles.Unrestricted, true).Should().Be(Off);
        DoNotDisturbText.Resolve(true, true, QuietHoursProfiles.PriorityOnly, false).Should().Be(OnNoApi);
        DoNotDisturbText.Resolve(false, true, QuietHoursProfiles.Unrestricted, true).Should().Be(DoNotDisturbState.Unavailable);
    }

    [Fact]
    public void Profile_ids_are_validated_by_prefix()
    {
        QuietHoursProfiles.IsValid("Microsoft.QuietHoursProfile.Unrestricted").Should().BeTrue();
        QuietHoursProfiles.IsValid("Microsoft.QuietHoursProfile.PriorityOnly").Should().BeTrue();
        QuietHoursProfiles.IsValid("Microsoft.QuietHoursProfile.AlarmsOnly").Should().BeTrue();
        QuietHoursProfiles.IsValid(QuietHoursProfiles.Prefix).Should().BeFalse();
        QuietHoursProfiles.IsValid("").Should().BeFalse();
        QuietHoursProfiles.IsValid(null).Should().BeFalse();
        QuietHoursProfiles.IsValid("microsoft.quiethoursprofile.unrestricted").Should().BeFalse();
        QuietHoursProfiles.IsValid("Something.Else").Should().BeFalse();
    }

    [Fact]
    public void Widget_is_registered()
    {
        WidgetTypes.DoNotDisturb.Should().Be("dnd");
        WidgetTypes.IsKnown(WidgetTypes.DoNotDisturb).Should().BeTrue();
        WidgetCatalog.Glyph(WidgetTypes.DoNotDisturb).Should().Be(DoNotDisturbText.CatalogGlyph);
        var before = L.Current;
        try
        {
            L.Set(Lang.Es);
            WidgetCatalog.Name(WidgetTypes.DoNotDisturb).Should().Be("No molestar");
            L.Set(Lang.En);
            WidgetCatalog.Name(WidgetTypes.DoNotDisturb).Should().Be("Do not disturb");
        }
        finally { L.Set(before); }
        BarPreviewLayout.ApproxWidth(WidgetTypes.DoNotDisturb, 48).Should().BeGreaterThan(0);
    }
}
