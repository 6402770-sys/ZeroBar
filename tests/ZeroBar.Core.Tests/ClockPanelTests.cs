using System.Globalization;
using FluentAssertions;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class ClockPanelTests
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-AR"), En = CultureInfo.GetCultureInfo("en-US");
    private static readonly DateOnly Today = new(2026, 12, 11);

    [Fact]
    public void Iso_week_follows_iso_8601()
    {
        ClockInfo.IsoWeek(Today).Should().Be(50);
        ClockInfo.IsoWeek(new DateOnly(2026, 1, 1)).Should().Be(1);
        ClockInfo.IsoWeek(new DateOnly(2027, 1, 1)).Should().Be(53); // viernes: todavía semana 53 de 2026
        ClockInfo.IsoWeek(new DateOnly(2024, 12, 30)).Should().Be(1); // lunes de la semana 1 de 2025
        ClockInfo.WeekSuffix(Today, Lang.Es).Should().Be(" · Semana 50");
        ClockInfo.WeekSuffix(Today, Lang.En).Should().Be(" · Week 50");
    }

    [Fact]
    public void Relative_day_text_in_both_languages()
    {
        ClockInfo.RelativeDay(Today, Today, Lang.Es).Should().Be("hoy");
        ClockInfo.RelativeDay(Today.AddDays(1), Today, Lang.Es).Should().Be("mañana");
        ClockInfo.RelativeDay(Today.AddDays(-1), Today, Lang.Es).Should().Be("ayer");
        ClockInfo.RelativeDay(Today.AddDays(14), Today, Lang.Es).Should().Be("en 14 días");
        ClockInfo.RelativeDay(Today.AddDays(-3), Today, Lang.Es).Should().Be("hace 3 días");
        ClockInfo.RelativeDay(Today, Today, Lang.En).Should().Be("today");
        ClockInfo.RelativeDay(Today.AddDays(1), Today, Lang.En).Should().Be("tomorrow");
        ClockInfo.RelativeDay(Today.AddDays(-1), Today, Lang.En).Should().Be("yesterday");
        ClockInfo.RelativeDay(Today.AddDays(14), Today, Lang.En).Should().Be("in 14 days");
        ClockInfo.RelativeDay(Today.AddDays(-3), Today, Lang.En).Should().Be("3 days ago");
    }

    [Fact]
    public void Selected_line_adds_the_year_only_when_it_is_not_the_current_one()
    {
        ClockInfo.SelectedLine(new DateOnly(2026, 12, 25), Today, Es, Lang.Es).Should().Be("Viernes 25 de diciembre · en 14 días");
        ClockInfo.SelectedLine(new DateOnly(2027, 1, 1), Today, Es, Lang.Es).Should().Be("Viernes 1 de enero de 2027 · en 21 días");
        ClockInfo.SelectedLine(new DateOnly(2026, 12, 25), Today, En, Lang.En).Should().Be("Friday December 25 · in 14 days");
        ClockInfo.SelectedLine(new DateOnly(2025, 12, 25), Today, En, Lang.En).Should().Be("Thursday December 25, 2025 · 351 days ago");
    }

    [Fact]
    public void Time_parts_split_seconds_and_designator()
    {
        var at = new DateTime(2026, 12, 11, 21, 36, 42);
        ClockInfo.TimeParts(at, Es).Should().Be(new ClockTimeParts("21:36", ":42"));
        ClockInfo.TimeParts(at, En).Should().Be(new ClockTimeParts("9:36", ":42 PM"));
        ClockInfo.TimeParts(new DateTime(2026, 12, 11, 0, 5, 3), En).Should().Be(new ClockTimeParts("12:05", ":03 AM"));
    }

    [Fact]
    public void Second_tick_is_aligned_to_the_next_second()
    {
        ClockText.DelayToNextSecond(new DateTime(2026, 1, 1, 10, 0, 0, 250)).Should().Be(TimeSpan.FromMilliseconds(750) + ClockText.TickMargin);
        ClockText.DelayToNextSecond(new DateTime(2026, 1, 1, 10, 0, 5)).Should().Be(TimeSpan.FromSeconds(1) + ClockText.TickMargin);
    }

    [Fact]
    public void Offset_text_handles_signs_half_hours_and_same_time()
    {
        ClockZones.OffsetText(TimeSpan.FromHours(4), Lang.Es).Should().Be("+4 h");
        ClockZones.OffsetText(-TimeSpan.FromMinutes(210), Lang.Es).Should().Be("−3 h 30 min");
        ClockZones.OffsetText(TimeSpan.FromMinutes(330), Lang.En).Should().Be("+5 h 30 min");
        ClockZones.OffsetText(TimeSpan.FromMinutes(45), Lang.En).Should().Be("+45 min");
        ClockZones.OffsetText(TimeSpan.Zero, Lang.Es).Should().Be("misma hora");
        ClockZones.OffsetText(TimeSpan.Zero, Lang.En).Should().Be("same time");
    }

    [Fact]
    public void Day_hint_is_tomorrow_or_yesterday_only_when_the_date_differs()
    {
        ClockZones.DayHint(Today.AddDays(1), Today, Lang.Es).Should().Be("mañana");
        ClockZones.DayHint(Today.AddDays(-1), Today, Lang.Es).Should().Be("ayer");
        ClockZones.DayHint(Today.AddDays(1), Today, Lang.En).Should().Be("tomorrow");
        ClockZones.DayHint(Today.AddDays(-1), Today, Lang.En).Should().Be("yesterday");
        ClockZones.DayHint(Today, Today, Lang.Es).Should().BeEmpty();
    }

    [Fact]
    public void Describe_combines_time_offset_and_day_hint()
    {
        TimeZoneInfo utc = TimeZoneInfo.Utc, india = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
        // 22:00 UTC: en India (+5:30) ya es 03:30 del día siguiente.
        var (time, note) = ClockZones.Describe(new DateTime(2026, 12, 11, 22, 0, 0, DateTimeKind.Utc), india, utc, Es, Lang.Es);
        time.Should().Be("03:30");
        note.Should().Be("+5 h 30 min · mañana");
        ClockZones.Describe(new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc), utc, utc, En, Lang.En).Note.Should().Be("same time");
    }

    [Fact]
    public void Default_label_is_the_first_city_of_the_display_name()
    {
        ClockZones.DefaultLabel("(UTC+01:00) Brussels, Copenhagen, Madrid, Paris").Should().Be("Brussels");
        ClockZones.DefaultLabel("(UTC-03:00) City of Buenos Aires").Should().Be("City of Buenos Aires");
        ClockZones.DefaultLabel("Central European Time, Berlin").Should().Be("Central European Time");
        ClockZones.DefaultLabel("").Should().BeEmpty();
    }

    [Fact]
    public void Zones_round_trip_keeping_labels_with_separators()
    {
        string saved = ClockZones.Serialize([new ClockZone("UTC", "A|B; C"), new ClockZone("India Standard Time", "Delhi")]);
        IReadOnlyList<ClockZone> back = ClockZones.Parse(saved);
        back.Should().HaveCount(2);
        back[0].Should().Be(new ClockZone("UTC", "A|B; C"));
        back[1].Should().Be(new ClockZone("India Standard Time", "Delhi"));
    }

    [Fact]
    public void Zones_skip_unknown_ids_cap_at_three_and_fill_default_labels()
    {
        IReadOnlyList<ClockZone> parsed = ClockZones.Parse("No Existe|Nada\nUTC|\n\n|sin id\nIndia Standard Time|Delhi\nUTC|Dos\nUTC|Tres\nUTC|Cuatro");
        parsed.Select(z => z.Label).Should().Equal(TimeZoneInfo.Utc.DisplayName is { } n ? ClockZones.DefaultLabel(n) : "", "Delhi", "Dos");
        ClockZones.Parse(null).Should().BeEmpty();
        ClockZones.Parse("   ").Should().BeEmpty();
        ClockZones.Serialize([new ClockZone("UTC", "1"), new ClockZone("UTC", "2"), new ClockZone("UTC", "3"), new ClockZone("UTC", "4")]).Split('\n').Should().HaveCount(3);
        ClockZones.Serialize([new ClockZone("", "x")]).Should().BeEmpty();
    }

    [Fact]
    public void Zones_label_is_single_line_and_bounded()
    {
        string saved = ClockZones.Serialize([new ClockZone("UTC", "uno\ndos\r\ntres " + new string('x', 40))]);
        saved.Should().NotContain("\r").And.Subject.Count(c => c == '\n').Should().Be(0);
        ClockZones.Parse(saved)[0].Label.Length.Should().BeLessThanOrEqualTo(ClockZones.MaxLabel);
    }

    [Fact]
    public void Widget_options_read_the_zones_setting()
    {
        var instance = new WidgetInstance { Id = "x", Type = "clock", Settings = new Dictionary<string, string> { [ClockZones.Key] = "UTC|Londres" } };
        WidgetOptions.ClockZonesOf(instance).Should().Equal(new ClockZone("UTC", "Londres"));
        WidgetOptions.ClockZonesOf(new WidgetInstance { Id = "x", Type = "clock" }).Should().BeEmpty();
    }
}
