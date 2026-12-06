namespace ZeroBar.Core.Status;

/// <summary>Una celda de la grilla del calendario.</summary>
public readonly record struct CalendarDay(DateOnly Date, bool InMonth, bool IsToday);

/// <summary>
/// Grilla del calendario del panel del reloj, pura: siempre 6 semanas (42 celdas) para que el alto no cambie de un mes a otro.
/// En los extremos de <see cref="DateOnly"/> las celdas que caerían fuera del rango se acotan a <see cref="DateOnly.MinValue"/> /
/// <see cref="DateOnly.MaxValue"/> (con <see cref="CalendarDay.InMonth"/> en false).
/// </summary>
public static class CalendarMonth
{
    public const int Weeks = 6, Days = 7, Cells = Weeks * Days;

    /// <summary>Primer año y último mes navegables.</summary>
    public const int MinYear = 1, MaxYear = 9999;

    public static IReadOnlyList<CalendarDay> Build(int year, int month, DayOfWeek firstDayOfWeek, DateOnly today)
    {
        year = Math.Clamp(year, MinYear, MaxYear);
        month = Math.Clamp(month, 1, 12);
        var first = new DateOnly(year, month, 1);
        int back = ((int)first.DayOfWeek - (int)firstDayOfWeek + 7) % 7;
        int start = first.DayNumber - back;

        var cells = new CalendarDay[Cells];
        for (int i = 0; i < Cells; i++)
        {
            int number = Math.Clamp(start + i, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber);
            DateOnly date = DateOnly.FromDayNumber(number);
            cells[i] = new CalendarDay(date, date.Year == year && date.Month == month, date == today);
        }
        return cells;
    }

    /// <summary>Los 7 días de la semana empezando por <paramref name="first"/>.</summary>
    public static IReadOnlyList<DayOfWeek> WeekdayOrder(DayOfWeek first)
    {
        var order = new DayOfWeek[Days];
        for (int i = 0; i < Days; i++) order[i] = (DayOfWeek)(((int)first + i) % 7);
        return order;
    }

    /// <summary>(año, mes) desplazado <paramref name="delta"/> meses, acotado a enero de 1 y diciembre de 9999.</summary>
    public static (int Year, int Month) AddMonths(int year, int month, int delta)
    {
        long index = (long)Math.Clamp(year, MinYear, MaxYear) * 12 + (Math.Clamp(month, 1, 12) - 1) + delta;
        long min = (long)MinYear * 12, max = (long)MaxYear * 12 + 11;
        index = Math.Clamp(index, min, max);
        return ((int)(index / 12), (int)(index % 12) + 1);
    }
}
