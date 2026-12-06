using FluentAssertions;
using ZeroBar.Core.Status;
using ZeroBar.Core.Theme;

namespace ZeroBar.Core.Tests;

public class CalendarTests
{
    private static readonly DateOnly Today = new(2026, 12, 6);

    [Fact]
    public void Always_42_cells_starting_on_the_first_day_of_week()
    {
        var cells = CalendarMonth.Build(2026, 12, DayOfWeek.Sunday, Today);
        cells.Should().HaveCount(42);
        cells[0].Date.DayOfWeek.Should().Be(DayOfWeek.Sunday);
        cells[0].Date.Should().Be(new DateOnly(2026, 11, 29)); // 1-dic-2026 es martes
        cells[0].InMonth.Should().BeFalse();
    }

    [Fact]
    public void Month_starting_on_the_first_day_of_week_has_no_leading_days()
    {
        // 1-feb-2027 es lunes.
        var cells = CalendarMonth.Build(2027, 2, DayOfWeek.Monday, Today);
        cells[0].Date.Should().Be(new DateOnly(2027, 2, 1));
        cells[0].InMonth.Should().BeTrue();
        cells.Count(c => c.InMonth).Should().Be(28);
    }

    [Fact]
    public void Leap_february_has_29_days_in_month()
    {
        CalendarMonth.Build(2028, 2, DayOfWeek.Sunday, Today).Count(c => c.InMonth).Should().Be(29);
        CalendarMonth.Build(2027, 2, DayOfWeek.Sunday, Today).Count(c => c.InMonth).Should().Be(28);
    }

    [Fact]
    public void Sunday_and_monday_starts_differ_by_one_day()
    {
        var sun = CalendarMonth.Build(2026, 12, DayOfWeek.Sunday, Today);
        var mon = CalendarMonth.Build(2026, 12, DayOfWeek.Monday, Today);
        mon[0].Date.Should().Be(new DateOnly(2026, 11, 30));
        mon[0].Date.DayOfWeek.Should().Be(DayOfWeek.Monday);
        sun[0].Date.AddDays(1).Should().Be(mon[0].Date);
    }

    [Fact]
    public void Today_is_flagged_only_when_visible()
    {
        CalendarMonth.Build(2026, 12, DayOfWeek.Sunday, Today).Count(c => c.IsToday).Should().Be(1);
        CalendarMonth.Build(2026, 12, DayOfWeek.Sunday, Today).Single(c => c.IsToday).Date.Should().Be(Today);
        CalendarMonth.Build(2026, 3, DayOfWeek.Sunday, Today).Should().NotContain(c => c.IsToday);
    }

    [Fact]
    public void Today_shown_in_an_adjacent_month_is_not_in_month()
    {
        var cells = CalendarMonth.Build(2026, 11, DayOfWeek.Sunday, new DateOnly(2026, 12, 1));
        var day = cells.Single(c => c.IsToday);
        day.InMonth.Should().BeFalse();
    }

    [Fact]
    public void Weekday_order_wraps()
    {
        CalendarMonth.WeekdayOrder(DayOfWeek.Monday).Should().Equal(
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday);
        CalendarMonth.WeekdayOrder(DayOfWeek.Saturday)[1].Should().Be(DayOfWeek.Sunday);
    }

    [Theory]
    [InlineData(2026, 12, 1, 2027, 1)]
    [InlineData(2026, 1, -1, 2025, 12)]
    [InlineData(2026, 6, 25, 2028, 7)]
    [InlineData(2026, 6, -18, 2024, 12)]
    [InlineData(2026, 6, 0, 2026, 6)]
    public void AddMonths_crosses_years(int y, int m, int delta, int ey, int em) =>
        CalendarMonth.AddMonths(y, m, delta).Should().Be((ey, em));

    [Fact]
    public void AddMonths_stops_at_the_DateOnly_limits()
    {
        CalendarMonth.AddMonths(1, 1, -1).Should().Be((1, 1));
        CalendarMonth.AddMonths(9999, 12, 1).Should().Be((9999, 12));
        CalendarMonth.AddMonths(9999, 12, int.MaxValue).Should().Be((9999, 12));
        CalendarMonth.AddMonths(1, 1, int.MinValue).Should().Be((1, 1));
    }

    [Fact]
    public void Build_at_the_limits_does_not_throw_and_keeps_42_cells()
    {
        CalendarMonth.Build(1, 1, DayOfWeek.Sunday, Today).Should().HaveCount(42);
        CalendarMonth.Build(9999, 12, DayOfWeek.Monday, Today).Should().HaveCount(42);
    }

    [Fact]
    public void Contrast_text_is_black_on_light_and_white_on_dark_accents()
    {
        Argb.Opaque(0xFF, 0xEB, 0x3B).ContrastText().Should().Be(Argb.Opaque(0, 0, 0));       // amarillo
        Argb.Opaque(0xFF, 0xFF, 0xFF).ContrastText().Should().Be(Argb.Opaque(0, 0, 0));
        Argb.Opaque(0x00, 0x78, 0xD4).ContrastText().Should().Be(Argb.Opaque(255, 255, 255)); // azul de Windows
        Argb.Opaque(0, 0, 0).ContrastText().Should().Be(Argb.Opaque(255, 255, 255));
    }
}
