using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del reloj, de arriba abajo: hora grande con los segundos chicos al lado, fecha larga con la semana ISO, encabezado
/// (título del mes que abre la vista de meses, "Hoy" y flechas arriba/abajo), calendario de 6 semanas con columna de semana ISO y
/// días clicables (elegir un día muestra su distancia a hoy) o la grilla de 12 meses, "otros relojes" si el reloj los tiene y un pie
/// con Fecha y hora y el Centro de notificaciones. <see cref="Refresh"/> lo pone al día (lo llama el reloj en cada tic de minuto
/// mientras está abierto). Mientras está abierto corre además un tic de un disparo por segundo, alineado al cambio de segundo, que
/// se corta al cerrarse (SPEC §Presupuesto: la barra no tiene timers de segundos; el panel sí, solo abierto).
/// <para>
/// Geometría entera a propósito: columna de semana 22 + 7 días de 36 (= los 274 del ancho útil) y filas de 36 + encabezado de 24, así
/// el alto del calendario (240) no tiene fracciones de píxel.
/// </para>
/// </summary>
internal sealed class ClockPanel : FlyoutContent
{
    private const double Side = 36, HeaderHeight = 24, DiscSize = 30, MonthShift = 12;
    private const double WeekWidth = FlyoutHost.ContentWidth - CalendarMonth.Days * Side;
    private const int MonthMs = 160;
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");

    private readonly IReadOnlyList<ClockZone> _zones;
    private readonly TextBlock _time = Cells.Label("", 32), _tail = Cells.Label("", 16), _date = Cells.Label("", 13);
    private readonly TextBlock _title = Cells.Label("", 13), _chevron = Cells.Glyph("", 10), _info = Cells.Label("", 12);
    private readonly TextBlock[] _numbers = new TextBlock[CalendarMonth.Cells];
    private readonly Ellipse[] _discs = new Ellipse[CalendarMonth.Cells], _rings = new Ellipse[CalendarMonth.Cells], _hovers = new Ellipse[CalendarMonth.Cells];
    private readonly TextBlock[] _weekNumbers = new TextBlock[CalendarMonth.Weeks];
    private readonly TextBlock[] _monthLabels = new TextBlock[12];
    private readonly Border[] _monthChips = new Border[12];
    private readonly List<ZoneRow> _zoneRows = [];
    private Border _prev = null!, _next = null!, _today = null!, _infoBox = null!;
    private Grid _daysGrid = null!;
    private UniformGrid _monthsGrid = null!;
    private DispatcherTimer? _tick;
    private IReadOnlyList<CalendarDay> _cells = [];
    private DateOnly? _selected;
    private DateOnly _renderedToday;
    private bool _months, _rendered;
    private int _year, _month, _pickYear, _wheel;

    private sealed record ZoneRow(ClockZone Zone, TextBlock Time, TextBlock Note);

    public ClockPanel(IReadOnlyList<ClockZone> zones) => _zones = zones;

    public override UIElement Build(FlyoutHost host)
    {
        _time.FontFamily = DisplayFont;
        _time.FontWeight = FontWeights.Light;
        _tail.FontFamily = DisplayFont;
        _tail.VerticalAlignment = VerticalAlignment.Bottom;
        _tail.Margin = new Thickness(2, 0, 0, 5);
        _tail.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        var timeRow = new StackPanel { Orientation = Orientation.Horizontal };
        timeRow.Children.Add(_time);
        timeRow.Children.Add(_tail);

        _date.TextTrimming = TextTrimming.CharacterEllipsis;
        _date.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _date.Margin = new Thickness(0, 0, 0, 12);

        var root = new StackPanel { UseLayoutRounding = true };
        root.Children.Add(timeRow);
        root.Children.Add(_date);
        root.Children.Add(BuildHeader());
        root.Children.Add(BuildBody());
        root.Children.Add(BuildInfo());
        if (_zones.Count > 0) root.Children.Add(BuildZones());
        root.Children.Add(host.CreateFooter(
            L.T("Ajustes de fecha y hora", "Date and time settings"), ShellLauncher.DateTimeSettingsUri,
            L.T("Notificaciones de Windows", "Windows notifications"), ShellLauncher.NotificationCenterUri));
        Refresh();
        return root;
    }

    // ---- Armado ----

    // Encabezado: título (abre meses) a la izquierda; "Hoy" y las flechas arriba/abajo a la derecha.
    private UIElement BuildHeader()
    {
        var header = new Grid { Height = 28 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _title.FontWeight = FontWeights.SemiBold;
        _chevron.Margin = new Thickness(6, 1, 0, 0);
        var titleContent = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0) };
        titleContent.Children.Add(_title);
        titleContent.Children.Add(_chevron);
        Border titleButton = Cells.Cell(double.NaN, 28, titleContent, PressStyle.Row);
        titleButton.HorizontalAlignment = HorizontalAlignment.Left;
        titleButton.Cursor = Cursors.Hand;
        Cells.OnClick(titleButton, ToggleMonths);
        header.Children.Add(titleButton);

        _today = new Border
        {
            Height = 24,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            UseLayoutRounding = true,
            Child = new TextBlock { Text = "", FontSize = 12, FontFamily = Cells.TextFont, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center },
        };
        ((TextBlock)_today.Child).Text = L.T("Hoy", "Today");
        ((TextBlock)_today.Child).SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
        _today.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        Motion.AttachPress(_today, PressStyle.Row);
        Cells.OnClick(_today, GoToday);
        Grid.SetColumn(_today, 1);
        header.Children.Add(_today);

        var arrows = new StackPanel { Orientation = Orientation.Horizontal };
        _prev = FlyoutHost.CreateGlyphButton("", "", () => StepView(-1));
        _next = FlyoutHost.CreateGlyphButton("", "", () => StepView(1));
        arrows.Children.Add(_prev);
        arrows.Children.Add(_next);
        Grid.SetColumn(arrows, 2);
        header.Children.Add(arrows);
        return header;
    }

    // Cuerpo de alto fijo (24 + 6 × 36): la vista de días y la de meses ocupan el mismo lugar.
    private UIElement BuildBody()
    {
        var body = new Grid
        {
            Width = FlyoutHost.ContentWidth,
            Height = HeaderHeight + CalendarMonth.Weeks * Side,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brushes.Transparent, // no nulo: así recibe la rueda también entre números
            UseLayoutRounding = true,
        };
        body.MouseWheel += OnWheel;

        // Días: columna de semana ISO + 7 días; fila de iniciales + 6 semanas.
        CultureInfo culture = CultureInfo.CurrentCulture;
        var days = _daysGrid = new Grid();
        days.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(WeekWidth) });
        for (int c = 0; c < CalendarMonth.Days; c++) days.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Side) });
        days.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderHeight) });
        for (int r = 0; r < CalendarMonth.Weeks; r++) days.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Side) });

        IReadOnlyList<DayOfWeek> order = CalendarMonth.WeekdayOrder(culture.DateTimeFormat.FirstDayOfWeek);
        for (int c = 0; c < CalendarMonth.Days; c++)
        {
            TextBlock name = Cells.Label(culture.DateTimeFormat.ShortestDayNames[(int)order[c]], 12, TextAlignment.Center);
            name.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(name, c + 1);
            days.Children.Add(name);
        }

        for (int r = 0; r < CalendarMonth.Weeks; r++)
        {
            TextBlock week = _weekNumbers[r] = Cells.Label("", 10, TextAlignment.Center);
            week.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            week.Opacity = 0.7;
            week.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(week, r + 1);
            days.Children.Add(week);
        }

        for (int i = 0; i < CalendarMonth.Cells; i++)
        {
            int index = i;
            var hover = _hovers[i] = new Ellipse { Width = DiscSize, Height = DiscSize, Visibility = Visibility.Collapsed };
            hover.SetResourceReference(Shape.FillProperty, BarResources.Hover);
            var disc = _discs[i] = new Ellipse { Width = DiscSize, Height = DiscSize, Visibility = Visibility.Collapsed };
            disc.SetResourceReference(Shape.FillProperty, BarResources.Accent);
            var ring = _rings[i] = new Ellipse { Width = DiscSize, Height = DiscSize, StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
            ring.SetResourceReference(Shape.StrokeProperty, BarResources.Accent);
            TextBlock number = _numbers[i] = Cells.Label("", 13, TextAlignment.Center);
            number.HorizontalAlignment = HorizontalAlignment.Center;

            var inner = new Grid();
            inner.Children.Add(hover);
            inner.Children.Add(disc);
            inner.Children.Add(ring);
            inner.Children.Add(number);
            var cell = new Border { Width = Side, Height = Side, Background = Brushes.Transparent, Child = inner, Cursor = Cursors.Hand };
            cell.MouseEnter += (_, _) => hover.Visibility = Visibility.Visible;
            cell.MouseLeave += (_, _) => hover.Visibility = Visibility.Collapsed;
            Cells.OnClick(cell, () => OnDay(index));
            Grid.SetRow(cell, i / CalendarMonth.Days + 1);
            Grid.SetColumn(cell, i % CalendarMonth.Days + 1);
            days.Children.Add(cell);
        }
        body.Children.Add(days);

        // Meses: 4 × 3.
        var months = _monthsGrid = new UniformGrid { Columns = 4, Rows = 3, Visibility = Visibility.Collapsed };
        for (int m = 0; m < 12; m++)
        {
            int month = m + 1;
            TextBlock label = _monthLabels[m] = Cells.Label("", 13, TextAlignment.Center);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var chip = _monthChips[m] = new Border { Width = 56, Height = 34, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.5), Child = label, UseLayoutRounding = true };
            Border cell = Cells.Cell(62, 40, chip);
            cell.Cursor = Cursors.Hand;
            Cells.OnClick(cell, () => PickMonth(month));
            months.Children.Add(new Grid { Children = { cell } });
        }
        body.Children.Add(months);
        return body;
    }

    private UIElement BuildInfo()
    {
        _info.TextTrimming = TextTrimming.CharacterEllipsis;
        _infoBox = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 8, 0, 0),
            Child = _info,
            Visibility = Visibility.Collapsed,
            UseLayoutRounding = true,
        };
        _infoBox.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
        return _infoBox;
    }

    // Otros relojes: título chico y una fila por zona (nombre a la izquierda; hora y "+4 h · mañana" a la derecha).
    private UIElement BuildZones()
    {
        var panel = new StackPanel();
        var separator = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8), SnapsToDevicePixels = true };
        separator.SetResourceReference(Border.BackgroundProperty, BarResources.Separator);
        panel.Children.Add(separator);
        TextBlock title = Cells.Label(L.T("Otros relojes", "Other clocks"), 11);
        title.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        title.Margin = new Thickness(8, 0, 8, 4);
        panel.Children.Add(title);

        foreach (ClockZone zone in _zones)
        {
            var row = new Grid { Height = 28, Margin = new Thickness(8, 0, 8, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock name = Cells.Label(zone.Label, 13);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            TextBlock time = Cells.Label("", 13, TextAlignment.Right), note = Cells.Label("", 11, TextAlignment.Right);
            note.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            note.Margin = new Thickness(8, 0, 0, 0);
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(time);
            right.Children.Add(note);
            Grid.SetColumn(right, 1);
            row.Children.Add(name);
            row.Children.Add(right);
            panel.Children.Add(row);
            _zoneRows.Add(new ZoneRow(zone, time, note));
        }
        return panel;
    }

    // ---- Ciclo de vida ----

    public override void OnOpening()
    {
        _wheel = 0;
        DateTime now = DateTime.Now;
        (_year, _month) = (now.Year, now.Month);
        _selected = null;
        _months = false;
        RefreshClock(now);
        Render();
        ArmTick();
    }

    public override void OnClosed() => _tick?.Stop();

    // Un solo disparo hasta el próximo segundo, que se vuelve a armar mientras el panel siga abierto.
    private void ArmTick()
    {
        if (_tick is null)
        {
            _tick = new DispatcherTimer(DispatcherPriority.Normal);
            _tick.Tick += (_, _) =>
            {
                _tick.Stop();
                Refresh();
                ArmTick();
            };
        }
        _tick.Stop();
        _tick.Interval = ClockText.DelayToNextSecond(DateTime.Now);
        _tick.Start();
    }

    /// <summary>Hora, fecha y otros relojes al día; el calendario solo se redibuja si cambió el día (el mes y la selección no se mueven).</summary>
    public void Refresh()
    {
        DateTime now = DateTime.Now;
        if (_year == 0) (_year, _month) = (now.Year, now.Month);
        RefreshClock(now);
        if (!_rendered || DateOnly.FromDateTime(now) != _renderedToday) Render();
    }

    private void RefreshClock(DateTime now)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        ClockTimeParts parts = ClockInfo.TimeParts(now, culture);
        SetText(_time, parts.Main);
        SetText(_tail, parts.Tail);
        SetText(_date, ClockInfo.Capitalize(now.ToString(culture.DateTimeFormat.LongDatePattern, culture), culture)
            + ClockInfo.WeekSuffix(DateOnly.FromDateTime(now), L.Current));

        if (_zoneRows.Count == 0) return;
        DateTime utc = DateTime.UtcNow;
        foreach (ZoneRow row in _zoneRows)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(row.Zone.Id, out TimeZoneInfo? zone)) continue;
            (string time, string note) = ClockZones.Describe(utc, zone, TimeZoneInfo.Local, culture, L.Current);
            SetText(row.Time, time);
            SetText(row.Note, note);
        }
    }

    // ---- Dibujo ----

    private void Render()
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        _renderedToday = today;
        _rendered = true;

        _daysGrid.Visibility = _months ? Visibility.Collapsed : Visibility.Visible;
        _monthsGrid.Visibility = _months ? Visibility.Visible : Visibility.Collapsed;
        SetText(_title, _months
            ? _pickYear.ToString(culture)
            : ClockInfo.Capitalize(new DateTime(_year, _month, 1).ToString(culture.DateTimeFormat.YearMonthPattern, culture), culture));
        SetText(_chevron, _months ? "" : "");
        _prev.ToolTip = _months ? L.T("Año anterior", "Previous year") : L.T("Mes anterior", "Previous month");
        _next.ToolTip = _months ? L.T("Año siguiente", "Next year") : L.T("Mes siguiente", "Next month");

        bool away = _selected is { } sel && sel != today
            || (_year, _month) != (today.Year, today.Month)
            || _months && _pickYear != today.Year;
        _today.Visibility = away ? Visibility.Visible : Visibility.Collapsed;

        Brush contrast = FlyoutHost.AccentContrastBrush(); // se relee en cada dibujo: sigue al tema
        if (_months) RenderMonths(culture, today, contrast);
        else RenderDays(culture, today, contrast);

        if (_selected is { } picked)
        {
            SetText(_info, ClockInfo.SelectedLine(picked, today, culture, L.Current));
            _infoBox.Visibility = _months ? Visibility.Collapsed : Visibility.Visible;
        }
        else
        {
            _infoBox.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderDays(CultureInfo culture, DateOnly today, Brush contrast)
    {
        _cells = CalendarMonth.Build(_year, _month, culture.DateTimeFormat.FirstDayOfWeek, today);
        for (int i = 0; i < _cells.Count; i++)
        {
            CalendarDay day = _cells[i];
            TextBlock number = _numbers[i];
            SetText(number, day.Date.Day.ToString(culture));
            bool selected = _selected == day.Date;
            _discs[i].Visibility = day.IsToday ? Visibility.Visible : Visibility.Collapsed;
            _rings[i].Visibility = selected && !day.IsToday ? Visibility.Visible : Visibility.Collapsed;
            if (day.IsToday)
            {
                number.Foreground = contrast;
                number.Opacity = 1;
            }
            else
            {
                bool weekend = day.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                number.SetResourceReference(TextBlock.ForegroundProperty, day.InMonth && !weekend ? BarResources.Text : BarResources.Gray);
                number.Opacity = day.InMonth ? 1 : 0.45; // fuera del mes: más apagado que el gris de los fines de semana
            }
        }
        // Semana ISO de cada fila: la de su cuarto día (con semana desde el lunes es el jueves, el que manda en ISO).
        for (int r = 0; r < CalendarMonth.Weeks; r++)
            SetText(_weekNumbers[r], ClockInfo.IsoWeek(_cells[r * CalendarMonth.Days + 3].Date).ToString(culture));
    }

    private void RenderMonths(CultureInfo culture, DateOnly today, Brush contrast)
    {
        string[] names = culture.DateTimeFormat.AbbreviatedMonthNames;
        for (int m = 0; m < 12; m++)
        {
            SetText(_monthLabels[m], ClockInfo.Capitalize(names[m], culture));
            Border chip = _monthChips[m];
            bool current = _pickYear == today.Year && m + 1 == today.Month;
            bool shown = _pickYear == _year && m + 1 == _month;
            if (current)
            {
                chip.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
                _monthLabels[m].Foreground = contrast;
            }
            else
            {
                chip.Background = Brushes.Transparent;
                _monthLabels[m].SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
            }
            if (shown) chip.SetResourceReference(Border.BorderBrushProperty, BarResources.Accent);
            else chip.BorderBrush = Brushes.Transparent;
        }
    }

    // ---- Interacción ----

    private void OnDay(int index)
    {
        if (index >= _cells.Count) return;
        CalendarDay day = _cells[index];
        if (day.InMonth)
        {
            _selected = _selected == day.Date ? null : day.Date;
            Render();
            return;
        }
        // Un día de otro mes: se navega a ese mes y se lo elige.
        int direction = day.Date < new DateOnly(_year, _month, 1) ? -1 : 1;
        (_year, _month) = (day.Date.Year, day.Date.Month);
        _selected = day.Date;
        Render();
        Slide(direction);
    }

    private void ToggleMonths()
    {
        _months = !_months;
        if (_months) _pickYear = _year;
        Render();
        Motion.FadeIn(_months ? _monthsGrid : _daysGrid, MonthMs);
    }

    private void PickMonth(int month)
    {
        (_year, _month) = (Math.Clamp(_pickYear, CalendarMonth.MinYear, CalendarMonth.MaxYear), month);
        _months = false;
        Render();
        Motion.FadeIn(_daysGrid, MonthMs);
    }

    private void GoToday()
    {
        DateTime now = DateTime.Now;
        (_year, _month) = (now.Year, now.Month);
        _selected = null;
        _months = false;
        Render();
        Motion.FadeIn(_daysGrid, MonthMs);
    }

    // Flechas y rueda: mes en la vista de días, año en la de meses.
    private void StepView(int delta)
    {
        if (_months)
        {
            _pickYear = Math.Clamp(_pickYear + delta, CalendarMonth.MinYear, CalendarMonth.MaxYear);
            Render();
            Slide(delta);
            return;
        }
        (_year, _month) = CalendarMonth.AddMonths(_year, _month, delta);
        Render();
        Slide(delta);
    }

    // El título y la grilla entran con fundido y 12 px: lo siguiente desde abajo, lo anterior desde arriba (160 ms).
    private void Slide(int delta)
    {
        double fromY = delta > 0 ? MonthShift : -MonthShift;
        Motion.Enter(_title, fromY, MonthMs);
        Motion.Enter(_months ? _monthsGrid : _daysGrid, fromY, MonthMs);
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        // Los touchpads mandan deltas parciales: se acumulan hasta completar una muesca (120). Arriba = anterior.
        _wheel += e.Delta;
        int notches = _wheel / 120;
        if (notches == 0) return;
        _wheel -= notches * 120;
        StepView(-notches);
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }
}
