using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Core.Theme;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del reloj: hora grande, fecha larga, calendario del mes (6 semanas, sin interacción por día; flechas o rueda cambian de mes)
/// y el pie al Centro de notificaciones. <see cref="Refresh"/> lo pone al día (lo llama el reloj en cada tic mientras está abierto).
/// </summary>
internal sealed class ClockPanel : FlyoutContent
{
    private const double TodaySize = 32, MonthShift = 12;
    private const int MonthMs = 160;
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");

    private readonly TextBlock _time = Cells.Label("", 32), _date = Cells.Label("", 13), _title = Cells.Label("", 13);
    private readonly TextBlock[] _numbers = new TextBlock[CalendarMonth.Cells];
    private readonly Ellipse[] _discs = new Ellipse[CalendarMonth.Cells];
    private System.Windows.Controls.Primitives.UniformGrid? _calendar;
    private int _year, _month, _wheel;

    public override UIElement Build(FlyoutHost host)
    {
        _time.FontFamily = DisplayFont;
        _time.FontWeight = FontWeights.Light;
        _date.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _date.Margin = new Thickness(0, 0, 0, 12);

        var root = new StackPanel();
        root.Children.Add(_time);
        root.Children.Add(_date);

        // Encabezado: "mes año" a la izquierda, flechas a la derecha.
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _title.FontWeight = FontWeights.SemiBold;
        var arrows = new StackPanel { Orientation = Orientation.Horizontal };
        arrows.Children.Add(FlyoutHost.CreateGlyphButton("", L.T("Mes anterior", "Previous month"), () => Step(-1)));
        arrows.Children.Add(FlyoutHost.CreateGlyphButton("", L.T("Mes siguiente", "Next month"), () => Step(1)));
        Grid.SetColumn(arrows, 1);
        header.Children.Add(_title);
        header.Children.Add(arrows);
        root.Children.Add(header);

        // Días de la semana.
        CultureInfo culture = CultureInfo.CurrentCulture;
        var weekdays = new System.Windows.Controls.Primitives.UniformGrid { Columns = CalendarMonth.Days, Width = FlyoutHost.ContentWidth, Margin = new Thickness(0, 4, 0, 0) };
        foreach (DayOfWeek day in CalendarMonth.WeekdayOrder(culture.DateTimeFormat.FirstDayOfWeek))
        {
            TextBlock name = Cells.Label(culture.DateTimeFormat.ShortestDayNames[(int)day], 12, TextAlignment.Center);
            name.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            weekdays.Children.Add(name);
        }
        root.Children.Add(weekdays);

        // Grilla 7×6 de celdas cuadradas.
        double side = FlyoutHost.ContentWidth / CalendarMonth.Days;
        var grid = _calendar = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = CalendarMonth.Days,
            Rows = CalendarMonth.Weeks,
            Width = FlyoutHost.ContentWidth,
            Height = side * CalendarMonth.Weeks,
            Background = Brushes.Transparent, // no nulo: así recibe la rueda también entre números
        };
        for (int i = 0; i < CalendarMonth.Cells; i++)
        {
            var disc = new Ellipse { Width = TodaySize, Height = TodaySize, Visibility = Visibility.Collapsed };
            disc.SetResourceReference(Shape.FillProperty, BarResources.Accent);
            TextBlock number = Cells.Label("", 13, TextAlignment.Center);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            var cell = new Grid();
            cell.Children.Add(disc);
            cell.Children.Add(number);
            grid.Children.Add(cell);
            _discs[i] = disc;
            _numbers[i] = number;
        }
        grid.MouseWheel += OnWheel;
        root.Children.Add(grid);

        root.Children.Add(host.CreateFooter(L.T("Notificaciones de Windows", "Windows notifications"), ShellLauncher.NotificationCenterUri));
        Refresh();
        return root;
    }

    public override void OnOpening()
    {
        _wheel = 0;
        DateTime now = DateTime.Now;
        (_year, _month) = (now.Year, now.Month);
        Refresh();
    }

    /// <summary>Hora, fecha larga y "hoy" al día. Si el mes mostrado no es el actual no lo mueve (salvo que aún no haya uno).</summary>
    public void Refresh()
    {
        DateTime now = DateTime.Now;
        CultureInfo culture = CultureInfo.CurrentCulture;
        if (_year == 0) (_year, _month) = (now.Year, now.Month);
        SetText(_time, now.ToString(culture.DateTimeFormat.ShortTimePattern, culture));
        SetText(_date, Capitalize(now.ToString(culture.DateTimeFormat.LongDatePattern, culture)));
        RenderMonth(culture, DateOnly.FromDateTime(now));
    }

    private void RenderMonth(CultureInfo culture, DateOnly today)
    {
        SetText(_title, Capitalize(new DateTime(_year, _month, 1).ToString(culture.DateTimeFormat.YearMonthPattern, culture)));
        // Contraste del número de "hoy" sobre el acento actual (se relee en cada refresco: sigue al tema).
        Brush todayText = Brushes.White;
        if (Application.Current.TryFindResource(BarResources.Accent) is SolidColorBrush { Color: var c })
        {
            Argb fg = new Argb(c.A, c.R, c.G, c.B).ContrastText();
            todayText = BarResources.ToBrush(fg);
        }

        var cells = CalendarMonth.Build(_year, _month, culture.DateTimeFormat.FirstDayOfWeek, today);
        for (int i = 0; i < cells.Count; i++)
        {
            CalendarDay day = cells[i];
            TextBlock number = _numbers[i];
            SetText(number, day.Date.Day.ToString(culture));
            _discs[i].Visibility = day.IsToday ? Visibility.Visible : Visibility.Collapsed;
            if (day.IsToday) number.Foreground = todayText;
            else number.SetResourceReference(TextBlock.ForegroundProperty, day.InMonth ? BarResources.Text : BarResources.Gray);
        }
    }

    private void Step(int months)
    {
        (_year, _month) = CalendarMonth.AddMonths(_year, _month, months);
        RenderMonth(CultureInfo.CurrentCulture, DateOnly.FromDateTime(DateTime.Now));
        // El título y la grilla entran con fundido y 12 px: el mes siguiente desde abajo, el anterior desde arriba (160 ms).
        double fromY = months > 0 ? MonthShift : -MonthShift;
        Motion.Enter(_title, fromY, MonthMs);
        if (_calendar is not null) Motion.Enter(_calendar, fromY, MonthMs);
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        // Los touchpads mandan deltas parciales: se acumulan hasta completar una muesca (120). Arriba = mes anterior.
        _wheel += e.Delta;
        int notches = _wheel / 120;
        if (notches == 0) return;
        _wheel -= notches * 120;
        Step(-notches);
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s[1..];
}
