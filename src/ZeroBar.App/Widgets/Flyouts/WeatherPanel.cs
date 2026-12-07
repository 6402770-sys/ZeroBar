using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del Clima (T15d). Modo pronóstico: ciudad (clicable: vuelve a buscar) y "Actualizado 14:05"; el tiempo actual en grande (glifo,
/// temperatura, descripción) con la línea gris de sensación, humedad y viento; siete filas de día (nombre, glifo, probabilidad de lluvia desde
/// 20 %, mínima y máxima en columnas fijas) y el pie de atribución a Open-Meteo. Entre la línea gris y los días va la tira "Por hora" (8 horas de a 3 h: hora, glifo, temperatura y lluvia desde 20 %) del día elegido: hoy
/// desde la hora actual; tocar un día la cambia a ese día y tocar de nuevo el día elegido vuelve a hoy (la selección se reinicia al abrir).
/// Modo búsqueda (sin ciudad o tras tocar el nombre): caja de
/// texto que busca mientras se escribe (desde 3 letras, con espera de <see cref="WeatherSearch.Debounce"/>) y hasta 5 resultados; elegir uno
/// llama a <c>pick</c>. Esc en la búsqueda vuelve al pronóstico si ya hay ciudad. Al abrirse pide un dato nuevo si el que hay tiene más de
/// 10 minutos; mientras está abierto se repinta con cada cambio del servicio (solo en modo pronóstico).
/// </summary>
internal sealed class WeatherPanel : FlyoutContent
{
    private const double RowHeight = 32, GlyphColumn = 28, PrecipColumn = 44, TempColumn = 36, ResultHeight = 40;
    private const int MaxResults = 5;

    private readonly WeatherService _weather;
    private readonly WeatherLocation? _city;
    private readonly Action<WeatherLocation> _pick;
    private readonly StackPanel _body = new();
    private FlyoutHost? _host;
    private bool _subscribed, _open, _searchMode;
    private DateOnly? _selectedDay; // null = hoy

    // Búsqueda (solo existen mientras se escribe).
    private TextBox? _box;
    private TextBlock? _hint;
    private TextBlock? _status;
    private StackPanel? _results;
    private DispatcherTimer? _timer;
    private CancellationTokenSource? _cts;
    private int _seq;
    private IReadOnlyList<GeocodingResult> _found = [];

    public WeatherPanel(WeatherService weather, WeatherLocation? city, Action<WeatherLocation> pick)
    {
        _weather = weather;
        _city = city;
        _pick = pick;
        _searchMode = city is null;
    }

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();
        root.Children.Add(_body);
        root.Children.Add(host.CreateFooter(WeatherApi.AttributionText, WeatherApi.AttributionUrl));
        ShowMode();
        return root;
    }

    public override void OnOpening()
    {
        _open = true;
        _searchMode = _city is null; // se abre siempre en el pronóstico si ya hay ciudad
        _selectedDay = null;
        if (!_subscribed && _city is not null)
        {
            _subscribed = true;
            _weather.Changed += OnChanged;
        }
        ShowMode();
        if (_city is not null) _weather.RefreshIfStale(WeatherRefreshPolicy.PanelMaxAge);
    }

    public override void OnClosed()
    {
        _open = false;
        StopSearch();
        if (!_subscribed) return;
        _subscribed = false;
        _weather.Changed -= OnChanged;
    }

    /// <summary>Esc: en la búsqueda con ciudad ya elegida vuelve al pronóstico y el panel sigue abierto; si no, el marco lo cierra.</summary>
    public override bool OnEscape()
    {
        if (!_searchMode || _city is null) return false;
        SetSearchMode(false);
        return true;
    }

    public override bool OnKeyDown(Key key)
    {
        if (key != Key.Enter || !_searchMode || _found.Count == 0) return false;
        _pick(_found[0].Location);
        return true;
    }

    private static TextBlock Gray(string text, double size, TextAlignment align = TextAlignment.Left)
    {
        TextBlock t = Cells.Label(text, size, align);
        t.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        return t;
    }

    private void OnChanged(WeatherState state)
    {
        if (!_searchMode) Render(state);
    }

    private void ShowMode()
    {
        if (_searchMode) RenderSearch();
        else Render(_weather.Current);
    }

    private void SetSearchMode(bool search)
    {
        _host?.FocusFrame(); // lo enfocado se va con el contenido: el foco no puede quedar sin dueño o el panel se cierra
        StopSearch();
        _searchMode = search;
        ShowMode();
    }

    /// <summary>Un elemento con el hover y apretado de las filas (radio 4), para los resultados y el nombre de la ciudad.</summary>
    private static Border HoverRow(UIElement content, double height, Thickness padding, Action onClick, Func<bool>? restHover = null)
    {
        var row = new Border
        {
            Height = height,
            Padding = padding,
            CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = content,
            UseLayoutRounding = true,
        };
        PressVisual press = Motion.AttachPress(row, PressStyle.Row, restHover: restHover);
        if (restHover is not null) press.Refresh(); // el fondo de reposo (fila elegida) se pinta desde el principio
        Cells.OnClick(row, onClick);
        return row;
    }

    // ---- Búsqueda ----

    private void RenderSearch()
    {
        _body.Children.Clear();
        TextBlock title = Cells.Label(L.T("Elegí tu ciudad", "Choose your city"), 13);
        title.FontWeight = FontWeights.SemiBold;
        _body.Children.Add(new Border { Height = 32, Child = title });

        TextBox box = _box = FlatTextBox.Create();
        box.MaxLength = 80;
        TextBlock hint = _hint = Gray(L.T("Buscar ciudad…", "Search city…"), 13);
        // El aviso va donde el TextBox pone el cursor. Ese punto no es solo relleno + borde: lo corre el ScrollViewer interno (y el estilo que le
        // toque), así que se mide con GetRectFromCharacterIndex(0) una vez hecho el diseño y cada vez que cambia el tamaño. Hasta entonces, la estimación.
        hint.Margin = new Thickness(box.Padding.Left + box.BorderThickness.Left + 2, 0, 8, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;
        void AlignHint()
        {
            if (!box.IsLoaded) return;
            Rect caret = box.GetRectFromCharacterIndex(0);
            if (caret.IsEmpty || !double.IsFinite(caret.X)) return;
            if (Math.Abs(hint.Margin.Left - caret.X) > 0.1) hint.Margin = new Thickness(caret.X, 0, 8, 0);
        }
        box.Loaded += (_, _) => box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, AlignHint);
        box.SizeChanged += (_, _) => AlignHint();
        var field = new Grid();
        field.Children.Add(box);
        field.Children.Add(_hint);
        _body.Children.Add(field);
        box.TextChanged += (_, _) => OnTextChanged();

        _status = Gray("", 12);
        _status.Margin = new Thickness(0, 8, 0, 0);
        _status.Visibility = Visibility.Collapsed;
        _body.Children.Add(_status);
        _results = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        _body.Children.Add(_results);

        if (_city is not null)
        {
            Border cancel = FlyoutHost.CreateTextButton(L.T("Cancelar", "Cancel"), () => SetSearchMode(false));
            cancel.HorizontalAlignment = HorizontalAlignment.Left;
            cancel.Margin = new Thickness(0, 12, 0, 0);
            _body.Children.Add(cancel);
        }

        // El popup recién se abre después de esto: el foco va a la caja cuando ya está en pantalla.
        box.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!_open || !ReferenceEquals(_box, box)) return;
            box.Focus();
            Keyboard.Focus(box);
        });
    }

    private void OnTextChanged()
    {
        if (_box is not { } box) return;
        string text = box.Text;
        if (_hint is not null) _hint.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        CancelSearch();
        _found = [];
        _results?.Children.Clear();
        if (_results is not null) _results.Visibility = Visibility.Collapsed;
        if (text.Length == 0) ShowStatus(null);
        else if (!WeatherSearch.ShouldSearch(text)) ShowStatus(L.T("Escribí al menos 3 letras", "Type at least 3 letters"));
        else
        {
            ShowStatus(null);
            _timer ??= CreateTimer();
            _timer.Stop();
            _timer.Start();
        }
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = WeatherSearch.Debounce };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_box is { } box && _open && WeatherSearch.ShouldSearch(box.Text)) RunSearch(box.Text.Trim());
        };
        return timer;
    }

    private void ShowStatus(string? text)
    {
        if (_status is null) return;
        _status.Text = text ?? "";
        _status.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Anula la búsqueda en curso y la espera pendiente (lo que llegue después se ignora).</summary>
    private void CancelSearch()
    {
        _seq++;
        _timer?.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private void StopSearch()
    {
        CancelSearch();
        _timer = null;
        _box = null;
        _hint = null;
        _status = null;
        _results = null;
        _found = [];
    }

    private async void RunSearch(string text)
    {
        CancelSearch();
        int seq = _seq;
        var cts = _cts = new CancellationTokenSource();
        ShowStatus(L.T("Buscando…", "Searching…"));
        try
        {
            IReadOnlyList<GeocodingResult> found = await WeatherHttp.SearchAsync(text, L.Current, cts.Token);
            if (seq != _seq || !_open) return;
            ShowResults(found);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            if (seq == _seq && _open) ShowStatus(L.T("Sin conexión con Open-Meteo", "Can't reach Open-Meteo"));
        }
    }

    private void ShowResults(IReadOnlyList<GeocodingResult> found)
    {
        if (_results is not { } list) return;
        _found = found.Take(MaxResults).ToList();
        list.Children.Clear();
        if (_found.Count == 0)
        {
            list.Visibility = Visibility.Collapsed;
            ShowStatus(L.T("No se encontró esa ciudad", "City not found"));
            return;
        }
        ShowStatus(null);
        foreach (GeocodingResult result in _found)
        {
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock name = Cells.Label(result.Location.Name, 13);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            lines.Children.Add(name);
            if (result.Detail.Length > 0)
            {
                TextBlock detail = Gray(result.Detail, 12);
                detail.TextTrimming = TextTrimming.CharacterEllipsis;
                lines.Children.Add(detail);
            }
            GeocodingResult chosen = result;
            list.Children.Add(HoverRow(lines, ResultHeight, new Thickness(8, 0, 8, 0), () => _pick(chosen.Location)));
        }
        list.Visibility = Visibility.Visible;
    }

    // ---- Pronóstico ----

    private void Render(WeatherState state)
    {
        Lang lang = L.Current;
        _body.Children.Clear();
        if (_city is null) return;

        // Encabezado: ciudad (clicable) y última actualización (o el error).
        var header = new Grid { Height = 32 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock city = Cells.Label(_city.Name, 14);
        city.FontWeight = FontWeights.SemiBold;
        city.TextTrimming = TextTrimming.CharacterEllipsis;
        city.VerticalAlignment = VerticalAlignment.Center;
        Border cityButton = HoverRow(city, 28, new Thickness(4, 0, 4, 0), () => SetSearchMode(true));
        cityButton.Margin = new Thickness(-4, 0, 0, 0); // el texto queda alineado con el resto
        cityButton.HorizontalAlignment = HorizontalAlignment.Left;
        cityButton.VerticalAlignment = VerticalAlignment.Center;
        cityButton.ToolTip = L.T("Cambiar ciudad", "Change city");
        header.Children.Add(cityButton);
        string status = state.Data is null
            ? state.Error == WeatherError.None ? L.T("Cargando…", "Loading…") : WeatherText.ErrorLabel(state.Error, lang)
            : state.Error != WeatherError.None ? $"{WeatherText.ErrorLabel(state.Error, lang)} · {WeatherText.UpdatedAt(state.Data.FetchedAt, lang)}" : WeatherText.UpdatedAt(state.Data.FetchedAt, lang);
        TextBlock updated = Gray(status, 12, TextAlignment.Right);
        updated.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(updated, 1);
        header.Children.Add(updated);
        _body.Children.Add(header);

        if (state.Data is not { } data)
        {
            TextBlock none = Gray(L.T("Todavía no hay datos del clima", "No weather data yet"), 13);
            none.Margin = new Thickness(0, 8, 0, 8);
            _body.Children.Add(none);
            return;
        }

        // Tiempo actual.
        var big = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        TextBlock glyph = Cells.Symbol(WeatherCodes.Glyph(data.Current.Code, data.Current.IsDay), 32);
        glyph.Margin = new Thickness(0, 0, 10, 0);
        TextBlock temp = Cells.Label(WeatherText.Temp(data.Current.Temperature), 32);
        temp.FontWeight = FontWeights.SemiBold;
        temp.Margin = new Thickness(0, 0, 12, 0);
        TextBlock description = Cells.Label(WeatherCodes.Describe(data.Current.Code, lang), 13);
        description.TextWrapping = TextWrapping.Wrap;
        description.MaxWidth = FlyoutHost.ContentWidth - 150;
        big.Children.Add(glyph);
        big.Children.Add(temp);
        big.Children.Add(description);
        _body.Children.Add(big);

        TextBlock detail = Gray(WeatherText.DetailLine(data, lang), 12);
        detail.TextWrapping = TextWrapping.Wrap;
        detail.Margin = new Thickness(0, 6, 0, 0);
        _body.Children.Add(detail);

        // Por hora del día elegido (si la selección ya no está en los datos, hoy).
        List<WeatherDay> shown = data.Days.Take(7).ToList();
        DateOnly selected = _selectedDay is { } chosen && chosen != data.Today && shown.Any(d => d.Date == chosen) ? chosen : data.Today;
        if (data.Hours.Count > 0) AddHourly(data, selected, lang);

        // Siete días.
        var days = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (WeatherDay day in shown)
        {
            DateOnly date = day.Date;
            bool isSelected = date == selected;
            days.Children.Add(HoverRow(CreateRow(day, data.Today, lang), RowHeight, new Thickness(8, 0, 8, 0), () => SelectDay(date, selected), () => isSelected));
        }
        _body.Children.Add(days);
    }

    /// <summary>Elegir un día muestra sus horas; volver a tocar el día elegido (que no es hoy) vuelve a hoy.</summary>
    private void SelectDay(DateOnly date, DateOnly current)
    {
        _selectedDay = date == current ? null : date;
        if (!_searchMode) Render(_weather.Current);
    }

    /// <summary>La sección "Por hora": rótulo y ocho columnas iguales (hora, glifo, temperatura, lluvia).</summary>
    private void AddHourly(WeatherForecast data, DateOnly day, Lang lang)
    {
        bool isToday = day <= data.Today;
        IReadOnlyList<WeatherHour> hours = WeatherHourly.Pick(data, day, WeatherHourly.CityNow(data, DateTimeOffset.UtcNow));
        string title = L.T("Por hora", "Hourly") + (isToday ? "" : " · " + WeatherText.DayLabel(day, data.Today, lang));
        TextBlock label = Gray(title, 12);
        label.VerticalAlignment = VerticalAlignment.Center;
        _body.Children.Add(new Border { Height = 24, Margin = new Thickness(0, 10, 0, 0), Child = label });

        var strip = new Grid(); // alto del contenido (hora + glifo + temperatura + lluvia ≈ 68 px): uno fijo recortaba la lluvia
        for (int i = 0; i < WeatherHourly.Slots; i++) strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < hours.Count; i++)
        {
            WeatherHour hour = hours[i];
            var column = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            column.Children.Add(Gray(isToday && i == 0 ? WeatherText.NowLabel(lang) : WeatherText.HourLabel(hour.Time, lang), 11, TextAlignment.Center));
            TextBlock glyph = Cells.Symbol(WeatherCodes.Glyph(hour.Code, hour.IsDay), 14);
            glyph.Margin = new Thickness(0, 2, 0, 2);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(glyph);
            column.Children.Add(Cells.Label(WeatherText.Temp(hour.Temperature), 12, TextAlignment.Center));
            // Sin lluvia queda vacío pero con alto: las columnas siguen alineadas.
            TextBlock rain = Gray(WeatherText.Precipitation(hour, lang), 11, TextAlignment.Center);
            rain.MinHeight = 14;
            column.Children.Add(rain);
            Grid.SetColumn(column, i);
            strip.Children.Add(column);
        }
        _body.Children.Add(strip);
    }

    private static UIElement CreateRow(WeatherDay day, DateOnly today, Lang lang)
    {
        var grid = new Grid { Height = RowHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(GlyphColumn) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PrecipColumn) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TempColumn) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TempColumn) });

        TextBlock name = Cells.Label(WeatherText.DayLabel(day.Date, today, lang), 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        TextBlock glyph = Cells.Symbol(WeatherCodes.Glyph(day.Code, isDay: true), 16);
        TextBlock precip = Gray(WeatherText.Precipitation(day, lang), 12, TextAlignment.Right);
        precip.Margin = new Thickness(0, 0, 8, 0);
        TextBlock min = Gray(WeatherText.Temp(day.Min), 13, TextAlignment.Right);
        TextBlock max = Cells.Label(WeatherText.Temp(day.Max), 13, TextAlignment.Right);
        grid.Children.Add(name);
        foreach ((UIElement element, int column) in new (UIElement, int)[] { (glyph, 1), (precip, 2), (min, 3), (max, 4) })
        {
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
        return grid;
    }
}
