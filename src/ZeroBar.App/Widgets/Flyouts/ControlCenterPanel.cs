using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del Centro de control (T17c): ajustes rápidos que reúnen lo que ya hacen los widgets sueltos, sin lógica nueva. De arriba abajo:
/// título con la batería a la derecha (solo si hay), cuadrícula 2×2 de mosaicos (Wi-Fi, Bluetooth, No molestar, Micrófono), sliders de volumen
/// y brillo (este solo con una pantalla ajustable; controla la primera, la integrada), la fila de multimedia (solo con una sesión), el plan de
/// energía (reemplaza el cuerpo por la lista de <see cref="PowerPlanPanel"/>, con una fila "‹ Centro de control" para volver; Esc también
/// vuelve) y el pie a Configuración.
/// <para>
/// Cada acción llama a lo mismo que el widget suelto: el radio de Wi-Fi a <see cref="Platform.Status.WifiService.SetRadioAsync"/> (con
/// <c>InitAsync</c> al abrir, como <see cref="WifiPanel"/>), el de Bluetooth a <see cref="Platform.Status.BluetoothWatcher.SetRadioAsync"/>, No molestar a
/// <see cref="DoNotDisturbView.ClickAsync"/>, el silencio del micrófono a <c>SetMuted</c> (como <see cref="VolumePanel"/>), el volumen a
/// <c>SetLevel</c>/<c>ChangeVolume</c>, el brillo a <c>SetPercent</c> y la multimedia a <c>PlayPause</c>/<c>Previous</c>/<c>Next</c>.
/// Los textos de los mosaicos salen de <see cref="ControlCenterText"/> (puro, probado).
/// </para>
/// <para>
/// Mientras está abierto se engancha a los nueve vigilantes (<see cref="OnOpening"/>) y se suelta al cerrarse (<see cref="OnClosed"/>); cada aviso
/// repinta solo su parte. Sin timers. Los <c>await</c> que vuelven tarde (el panel se cerró o se abrió de nuevo) se ignoran con <c>_generation</c>.
/// </para>
/// </summary>
internal sealed class ControlCenterPanel : FlyoutContent
{
    private const double TileGap = 8, SliderRowHeight = 28, RowHeight = 32, CoverSize = 36;

    private readonly WidgetServices _s;
    private readonly Func<double> _dpiScale;

    private readonly Border _body = new();
    private readonly StackPanel _main = new();
    private StackPanel? _planView;
    private PowerPlanPanel? _plans;
    private bool _inPlans, _subscribed, _wifiBusy, _btBusy, _dndBusy;
    private int _generation;
    private FlyoutHost? _host;
    private Brush _contrast = Brushes.White;

    // Encabezado.
    private readonly StackPanel _battery = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _batteryGlyph = Cells.Glyph("", 14);
    private readonly TextBlock _batteryText = Cells.Label("", 12);

    // Mosaicos.
    private Tile _wifi = null!, _bluetooth = null!, _dnd = null!, _mic = null!;

    // Sliders.
    private readonly TextBlock _volumeGlyph = Cells.Glyph(VolumeText.Glyph(VolumeSnapshot.NoDevice), 16);
    private readonly FlatSlider _volumeSlider = new();
    private readonly TextBlock _volumeValue = Cells.Label("", 12, TextAlignment.Right);
    private readonly Grid _brightnessRow = new() { Height = SliderRowHeight, Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
    private readonly FlatSlider _brightnessSlider = new() { WheelStep = BrightnessMath.WheelStep };
    private readonly TextBlock _brightnessValue = Cells.Label("", 12, TextAlignment.Right);
    private BrightnessMonitor? _primaryScreen;

    // Multimedia.
    private readonly StackPanel _mediaBlock = new() { Visibility = Visibility.Collapsed };
    private readonly Border _cover = new() { Width = CoverSize, Height = CoverSize, CornerRadius = new CornerRadius(4), UseLayoutRounding = true };
    private readonly TextBlock _note = Cells.Glyph(ControlCenterText.NoteGlyph, 16);
    private readonly TextBlock _mediaTitle = Cells.Label("", 13);
    private readonly TextBlock _mediaSubtitle = Cells.Label("", 11);
    private readonly Border _mediaInfo = new() { VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
    private Border _previous = null!, _playPause = null!, _next = null!;
    private TextBlock _playGlyph = null!;
    private (string AppId, int Version)? _artKey;
    private bool _hasArt;

    // Plan de energía.
    private readonly TextBlock _planLabel = Cells.Label("", 13);
    private readonly Border _planSeparator = Separator(new Thickness(0, 14, 0, 8));

    public ControlCenterPanel(WidgetServices services, Func<double> dpiScale)
    {
        _s = services;
        _dpiScale = dpiScale;
    }

    // ---- Armado ----

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;

        // Encabezado (32): título y, a la derecha, la batería en gris.
        var header = new Grid { Height = RowHeight };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock title = Cells.Label(ControlCenterText.Title(L.Current), 13);
        title.FontWeight = FontWeights.SemiBold;
        _batteryGlyph.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _batteryText.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _batteryText.Margin = new Thickness(4, 0, 0, 0);
        _battery.Children.Add(_batteryGlyph);
        _battery.Children.Add(_batteryText);
        _battery.Visibility = Visibility.Collapsed;
        Grid.SetColumn(_battery, 1);
        header.Children.Add(title);
        header.Children.Add(_battery);
        _main.Children.Add(header);

        _main.Children.Add(BuildTiles());

        // Sliders: volumen y brillo (14 arriba, 12 entre uno y otro).
        var sliders = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        sliders.Children.Add(BuildVolumeRow());
        _brightnessRow.Margin = new Thickness(0, 12, 0, 0);
        BuildSliderRow(_brightnessRow, Cells.Glyph(BrightnessText.Glyph, 16), _brightnessSlider, _brightnessValue);
        _brightnessSlider.ValueChanged += OnBrightnessSlider;
        AttachWheel(_brightnessRow, OnBrightnessWheel);
        sliders.Children.Add(_brightnessRow);
        _main.Children.Add(sliders);

        _mediaBlock.Children.Add(Separator(new Thickness(0, 14, 0, 10)));
        _mediaBlock.Children.Add(BuildMediaRow());
        _main.Children.Add(_mediaBlock);

        // Plan de energía y Configuración.
        _main.Children.Add(_planSeparator);
        _planLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        _main.Children.Add(CreateNavRow(PowerPlanText.Glyph, _planLabel, ControlCenterText.ChevronRight, ShowPlans));
        _main.Children.Add(Separator(new Thickness(0, 8, 0, 8)));
        TextBlock settings = Cells.Label(ControlCenterText.SettingsLabel(L.Current), 13);
        settings.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _main.Children.Add(CreateNavRow(null, settings, ControlCenterText.ChevronRight, () =>
        {
            _host?.Close();
            ShellLauncher.OpenUri(ControlCenterText.SettingsUri);
        }));

        _body.Child = _main;
        return _body;
    }

    private UIElement BuildTiles()
    {
        _wifi = new Tile(ControlCenterText.WifiGlyph, ControlCenterText.WifiName, OnWifiClick);
        _bluetooth = new Tile(BluetoothText.Glyph, ControlCenterText.BluetoothName, OnBluetoothClick);
        _dnd = new Tile(DoNotDisturbText.OffGlyph, ControlCenterText.DoNotDisturbName(L.Current), OnDndClick);
        _mic = new Tile(MicText.GlyphOn, ControlCenterText.MicName(L.Current), OnMicClick);

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TileGap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TileGap) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Place(grid, _wifi.Cell, 0, 0);
        Place(grid, _bluetooth.Cell, 0, 2);
        Place(grid, _dnd.Cell, 2, 0);
        Place(grid, _mic.Cell, 2, 2);
        return grid;

        static void Place(Grid grid, UIElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }
    }

    private UIElement BuildVolumeRow()
    {
        var row = new Grid { Height = SliderRowHeight, Background = Brushes.Transparent };
        BuildSliderRow(row, _volumeGlyph, _volumeSlider, _volumeValue);
        _volumeSlider.ValueChanged += value =>
        {
            SetText(_volumeValue, value.ToString(CultureInfo.CurrentCulture));
            _s.Audio.SetLevel(value);
        };
        AttachWheel(row, notches => _s.Audio.ChangeVolume(notches)); // la rueda sobre el glifo o el valor, como sobre el widget
        return row;
    }

    /// <summary>Fila de slider: [glifo 24] [slider] [valor 28 en gris, a la derecha].</summary>
    private static void BuildSliderRow(Grid row, TextBlock glyph, FlatSlider slider, TextBlock value)
    {
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        slider.Margin = new Thickness(8, 0, 8, 0);
        value.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(glyph);
        row.Children.Add(slider);
        row.Children.Add(value);
    }

    private UIElement BuildMediaRow()
    {
        var row = new Grid { Height = CoverSize };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _cover.Child = _note;
        _cover.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
        _note.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _note.VerticalAlignment = VerticalAlignment.Center;

        _mediaTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _mediaSubtitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _mediaSubtitle.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(_mediaTitle);
        texts.Children.Add(_mediaSubtitle);
        _mediaInfo.Child = texts;
        _mediaInfo.Margin = new Thickness(10, 0, 6, 0);
        Grid.SetColumn(_mediaInfo, 1);

        Lang lang = L.Current;
        _previous = FlyoutHost.CreateGlyphButton(ControlCenterText.PreviousGlyph, MediaText.Previous(lang), () => _s.Media.Previous());
        _playPause = FlyoutHost.CreateGlyphButton(ControlCenterText.PlayGlyph, MediaText.Play(lang), () => _s.Media.PlayPause());
        _next = FlyoutHost.CreateGlyphButton(ControlCenterText.NextGlyph, MediaText.Next(lang), () => _s.Media.Next());
        _playGlyph = (TextBlock)_playPause.Child;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(_previous);
        buttons.Children.Add(_playPause);
        buttons.Children.Add(_next);
        Grid.SetColumn(buttons, 2);

        row.Children.Add(_cover);
        row.Children.Add(_mediaInfo);
        row.Children.Add(buttons);
        return row;
    }

    private static Border Separator(Thickness margin)
    {
        var separator = new Border { Height = 1, Margin = margin, SnapsToDevicePixels = true };
        separator.SetResourceReference(Border.BackgroundProperty, BarResources.FlyoutBorder);
        return separator;
    }

    /// <summary>Fila de 32 con hover de fila: glifo opcional a la izquierda, texto y, a la derecha, un glifo (chevron) opcional.</summary>
    private static Border CreateNavRow(string? leading, TextBlock label, string? trailing, Action onClick)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        int column = 0;
        if (leading is not null)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            TextBlock glyph = Cells.Glyph(leading, 16);
            glyph.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(glyph);
            column++;
        }
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(label, column++);
        grid.Children.Add(label);
        if (trailing is not null)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock chevron = Cells.Glyph(trailing, 12);
            Grid.SetColumn(chevron, column);
            grid.Children.Add(chevron);
        }
        Border row = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Cursor = Cursors.Hand;
        Cells.OnClick(row, onClick);
        return row;
    }

    /// <summary>La rueda sobre una fila (fuera del slider, que ya la atiende): acumula los deltas parciales de los touchpads hasta completar una muesca.</summary>
    private static void AttachWheel(UIElement row, Action<int> onNotches)
    {
        int wheel = 0;
        row.MouseWheel += (_, e) =>
        {
            e.Handled = true;
            wheel += e.Delta;
            int notches = wheel / 120;
            if (notches == 0) return;
            wheel -= notches * 120;
            onNotches(notches);
        };
    }

    // ---- Apertura y cierre ----

    public override void OnOpening()
    {
        _generation++;
        _wifiBusy = _btBusy = _dndBusy = false;
        ShowMain();
        if (!_subscribed)
        {
            _subscribed = true;
            _s.Network.Changed += OnNetwork;
            _s.Bluetooth.Changed += OnBluetooth;
            _s.DoNotDisturb.Changed += OnDnd;
            _s.Mic.Changed += OnMic;
            _s.Audio.Changed += OnVolume;
            _s.Brightness.Changed += OnBrightness;
            _s.Media.Changed += OnMedia;
            _s.PowerPlan.Changed += OnPlan;
            _s.Power.Changed += OnPower;
        }
        _contrast = FlyoutHost.AccentContrastBrush(); // el acento pudo cambiar con el tema

        Lang lang = L.Current;
        _dnd.SetName(ControlCenterText.DoNotDisturbName(lang));
        _mic.SetName(ControlCenterText.MicName(lang));
        _artKey = null;
        PaintWifi();
        OnBluetooth(_s.Bluetooth.Current);
        OnDnd(_s.DoNotDisturb.Current);
        OnMic(_s.Mic.Current);
        OnVolume(_s.Audio.Current);
        OnBrightness(_s.Brightness.Current);
        OnMedia(_s.Media.Current);
        OnPlan(_s.PowerPlan.Current);
        OnPower(_s.Power.Current);

        _s.Brightness.Refresh(); // las pantallas pudieron cambiar y un monitor externo no avisa
        _ = InitWifiAsync(_generation); // como el panel de Wi-Fi: el estado del radio solo se conoce tras InitAsync
        _ = ReloadBluetoothAsync(_generation);
    }

    public override void OnClosed()
    {
        _generation++;
        _wifiBusy = _btBusy = _dndBusy = false;
        ShowMain();
        if (_subscribed)
        {
            _subscribed = false;
            _s.Network.Changed -= OnNetwork;
            _s.Bluetooth.Changed -= OnBluetooth;
            _s.DoNotDisturb.Changed -= OnDnd;
            _s.Mic.Changed -= OnMic;
            _s.Audio.Changed -= OnVolume;
            _s.Brightness.Changed -= OnBrightness;
            _s.Media.Changed -= OnMedia;
            _s.PowerPlan.Changed -= OnPlan;
            _s.Power.Changed -= OnPower;
        }
        // La portada no se queda en memoria con el panel cerrado.
        _artKey = null;
        SetArt(null);
    }

    /// <summary>Esc en la lista de planes vuelve al panel principal; en el principal cierra el panel.</summary>
    public override bool OnEscape()
    {
        if (!_inPlans) return false;
        ShowMain();
        return true;
    }

    // ---- Plan de energía: cambia el cuerpo por la lista de PowerPlanPanel ----

    private void ShowPlans()
    {
        if (_inPlans || _host is null) return;
        _host.FocusFrame();
        if (_planView is null)
        {
            _plans = new PowerPlanPanel(_s.PowerPlan);
            _planView = new StackPanel();
            TextBlock back = Cells.Label(ControlCenterText.Title(L.Current), 13);
            back.FontWeight = FontWeights.SemiBold;
            Border backRow = CreateNavRow(ControlCenterText.ChevronLeft, back, null, ShowMain);
            _planView.Children.Add(backRow);
            _planView.Children.Add(_plans.Build(_host));
        }
        _inPlans = true;
        _plans!.OnOpening();
        _body.Child = _planView;
    }

    private void ShowMain()
    {
        if (!_inPlans) return;
        _host?.FocusFrame();
        _inPlans = false;
        _plans?.OnClosed();
        _body.Child = _main;
    }

    private void OnPlan(PowerPlanSnapshot snapshot) => SetText(_planLabel, ControlCenterText.PlanRow(snapshot, L.Current));

    // ---- Encabezado ----

    private void OnPower(PowerSnapshot snapshot)
    {
        _battery.Visibility = snapshot.Present ? Visibility.Visible : Visibility.Collapsed;
        if (!snapshot.Present) return;
        SetText(_batteryGlyph, PowerText.Glyph(snapshot));
        SetText(_batteryText, ControlCenterText.BatteryText(snapshot));
    }

    // ---- Wi-Fi ----

    private void PaintWifi(bool? radioOverride = null) =>
        _wifi.Paint(ControlCenterText.Wifi(_s.Wifi.Access, radioOverride ?? _s.Wifi.RadioOn, _s.Network.Current, L.Current), ControlCenterText.WifiGlyph, _contrast);

    private void OnNetwork(NetworkSnapshot snapshot)
    {
        if (!_wifiBusy) PaintWifi();
    }

    private async Task InitWifiAsync(int generation)
    {
        try
        {
            await _s.Wifi.InitAsync();
            if (generation == _generation && !_wifiBusy) PaintWifi();
        }
        catch (Exception ex)
        {
            Log.Warn("centro de control: falló la lectura del Wi-Fi", ex);
        }
    }

    private void OnWifiClick()
    {
        if (_wifiBusy || !_s.Wifi.CanControlRadio) return;
        _ = SetWifiAsync(_s.Wifi.RadioOn != true, _generation);
    }

    private async Task SetWifiAsync(bool on, int generation)
    {
        try
        {
            _wifiBusy = true;
            PaintWifi(on); // se ve el cambio al instante; si Windows lo rechaza vuelve al estado real
            await _s.Wifi.SetRadioAsync(on);
        }
        catch (Exception ex)
        {
            Log.Warn("centro de control: falló el Wi-Fi", ex);
        }
        finally
        {
            if (generation == _generation)
            {
                _wifiBusy = false;
                PaintWifi();
            }
        }
    }

    // ---- Bluetooth ----

    private void OnBluetooth(BluetoothSnapshot snapshot) =>
        _bluetooth.Paint(ControlCenterText.Bluetooth(snapshot, L.Current), BluetoothText.Glyph, _contrast);

    private async Task ReloadBluetoothAsync(int generation)
    {
        try
        {
            await _s.Bluetooth.ReloadRadioAsync(); // por si se enchufó un adaptador, como el panel de Bluetooth
            if (generation == _generation && !_btBusy) OnBluetooth(_s.Bluetooth.Current);
        }
        catch (Exception ex)
        {
            Log.Warn("centro de control: falló la lectura de Bluetooth", ex);
        }
    }

    private void OnBluetoothClick()
    {
        if (_btBusy || !_s.Bluetooth.CanControlRadio) return;
        _ = SetBluetoothAsync(_s.Bluetooth.Current.Radio != BluetoothRadio.On, _generation);
    }

    private async Task SetBluetoothAsync(bool on, int generation)
    {
        try
        {
            _btBusy = true;
            OnBluetooth(_s.Bluetooth.Current with { Radio = on ? BluetoothRadio.On : BluetoothRadio.Off });
            await _s.Bluetooth.SetRadioAsync(on);
        }
        catch (Exception ex)
        {
            Log.Warn("centro de control: falló Bluetooth", ex);
        }
        finally
        {
            if (generation == _generation)
            {
                _btBusy = false;
                OnBluetooth(_s.Bluetooth.Current);
            }
        }
    }

    // ---- No molestar ----

    private void OnDnd(DoNotDisturbState state) =>
        _dnd.Paint(ControlCenterText.DoNotDisturb(state, L.Current), DoNotDisturbText.Glyph(state), _contrast);

    private void OnDndClick()
    {
        if (_dndBusy) return;
        _ = DndClickAsync(_generation);
    }

    private async Task DndClickAsync(int generation)
    {
        _dndBusy = true;
        try
        {
            await DoNotDisturbView.ClickAsync(_s.DoNotDisturb);
        }
        finally
        {
            if (generation == _generation)
            {
                _dndBusy = false;
                OnDnd(_s.DoNotDisturb.Current);
            }
        }
    }

    // ---- Micrófono ----

    private void OnMic(VolumeSnapshot snapshot) =>
        _mic.Paint(ControlCenterText.Mic(snapshot, L.Current), MicText.Glyph(snapshot), _contrast);

    private void OnMicClick()
    {
        VolumeSnapshot snapshot = _s.Mic.Current;
        if (!snapshot.HasDevice) return;
        _s.Mic.SetMuted(!snapshot.Muted); // como el botón de silencio del panel del micrófono
    }

    // ---- Volumen y brillo ----

    private void OnVolume(VolumeSnapshot snapshot)
    {
        SetText(_volumeGlyph, VolumeText.Glyph(snapshot));
        _volumeSlider.IsEnabled = snapshot.HasDevice;
        if (!_volumeSlider.IsDragging) _volumeSlider.Value = snapshot.Level; // en un arrastre manda el mouse, no el eco del sistema
        SetText(_volumeValue, snapshot.HasDevice ? (_volumeSlider.IsDragging ? _volumeSlider.Value : snapshot.Level).ToString(CultureInfo.CurrentCulture) : "");
    }

    private void OnBrightness(BrightnessSnapshot snapshot)
    {
        _primaryScreen = snapshot.Primary;
        bool visible = snapshot.Scanned && _primaryScreen is not null;
        _brightnessRow.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (_primaryScreen is null) return;
        if (!_brightnessSlider.IsDragging) _brightnessSlider.Value = _primaryScreen.Percent;
        SetText(_brightnessValue, (_brightnessSlider.IsDragging ? _brightnessSlider.Value : _primaryScreen.Percent).ToString(CultureInfo.CurrentCulture));
    }

    private void OnBrightnessSlider(int value)
    {
        SetText(_brightnessValue, value.ToString(CultureInfo.CurrentCulture));
        // Un solo slider: todas las pantallas ajustables al mismo valor (el número muestra la primera), como la rueda del widget Brillo.
        foreach (string id in _s.Brightness.Current.Monitors.Select(m => m.Id).ToList()) _s.Brightness.SetPercent(id, value);
    }

    private void OnBrightnessWheel(int notches) => _s.Brightness.ChangeByWheel(notches); // igual que el widget Brillo: todas, cada una desde su valor

    // ---- Multimedia ----

    private void OnMedia(MediaSnapshot snapshot)
    {
        bool has = snapshot.HasSession;
        _mediaBlock.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        _planSeparator.Margin = new Thickness(0, has ? 10 : 14, 0, 8);
        if (!has)
        {
            _artKey = null;
            return;
        }
        Lang lang = L.Current;
        SetText(_mediaTitle, MediaText.DisplayTitle(snapshot));
        string subtitle = ControlCenterText.MediaSubtitle(snapshot);
        SetText(_mediaSubtitle, subtitle);
        _mediaSubtitle.Visibility = subtitle.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        string info = MediaText.InfoTooltip(snapshot, lang);
        if (_mediaInfo.ToolTip as string != info) _mediaInfo.ToolTip = info;

        SetText(_playGlyph, snapshot.IsPlaying ? ControlCenterText.PauseGlyph : ControlCenterText.PlayGlyph);
        string tip = snapshot.IsPlaying ? MediaText.Pause(lang) : MediaText.Play(lang);
        if (_playPause.ToolTip as string != tip) _playPause.ToolTip = tip;
        SetEnabled(_previous, snapshot.CanPrevious);
        SetEnabled(_playPause, snapshot.CanPlayPause);
        SetEnabled(_next, snapshot.CanNext);
        EnsureArt(snapshot);
    }

    private static void SetEnabled(Border button, bool enabled)
    {
        button.Opacity = enabled ? 1 : 0.4;
        button.IsHitTestVisible = enabled;
    }

    private void EnsureArt(MediaSnapshot snapshot)
    {
        if (!_subscribed) return;
        (string, int) key = (snapshot.AppId, snapshot.ArtVersion);
        if (_artKey == key) return;
        _artKey = key;
        _ = LoadArtAsync(key);
    }

    private async Task LoadArtAsync((string AppId, int Version) key)
    {
        byte[]? bytes = null;
        try { bytes = await _s.Media.ReadThumbnailAsync(); }
        catch (Exception ex) { Log.Warn("centro de control: falló la portada", ex); }
        if (_artKey != key || !_subscribed) return; // llegó tarde: otra canción o el panel se cerró

        ImageBrush? brush = null;
        if (bytes is not null)
        {
            int px = (int)Math.Ceiling(CoverSize * Math.Max(1, _dpiScale()));
            brush = MediaArt.CreateBrush(bytes, px, px);
        }
        SetArt(brush);
    }

    private void SetArt(ImageBrush? brush)
    {
        if (brush is null)
        {
            if (!_hasArt) return;
            _hasArt = false;
            _cover.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
            _note.Visibility = Visibility.Visible;
            return;
        }
        _hasArt = true;
        _cover.Background = brush;
        _note.Visibility = Visibility.Collapsed;
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    // ---- Mosaico ----

    /// <summary>
    /// Mosaico de la cuadrícula: radio 6, relleno 8/10, glifo de 16, nombre de 13 en seminegrita y la línea de estado de 11. Encendido = relleno
    /// de acento con el texto en el color de contraste; apagado = relleno de hover (el color de texto al 8 %) y el estado en gris. Encima del
    /// relleno va una capa de hover que se ve con el mouse encima; apretado se atenúa el contenido (<see cref="PressStyle.Row"/>). Sin
    /// disponibilidad (<see cref="ControlTileState.Enabled"/> false) se ve al 40 % y no recibe el mouse.
    /// </summary>
    private sealed class Tile
    {
        private readonly Border _fill, _overlay;
        private readonly TextBlock _glyph, _name, _state;
        private ControlTileState? _shown;
        private string? _shownGlyph;
        private Brush? _shownContrast;

        public Tile(string glyph, string name, Action onClick)
        {
            _glyph = Cells.Glyph(glyph, 16);
            _glyph.HorizontalAlignment = HorizontalAlignment.Left;
            _glyph.Height = 18;
            _name = Cells.Label(name, 13);
            _name.FontWeight = FontWeights.SemiBold;
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            _name.Margin = new Thickness(0, 4, 0, 0);
            _state = Cells.Label("", 11);
            _state.TextTrimming = TextTrimming.CharacterEllipsis;

            var texts = new StackPanel { Margin = new Thickness(10, 8, 10, 8) };
            texts.Children.Add(_glyph);
            texts.Children.Add(_name);
            texts.Children.Add(_state);

            _fill = new Border { CornerRadius = new CornerRadius(6) };
            _overlay = new Border { CornerRadius = new CornerRadius(6), Opacity = 0, IsHitTestVisible = false };
            _overlay.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
            var content = new Grid();
            content.Children.Add(_fill);
            content.Children.Add(_overlay);
            content.Children.Add(texts);

            Cell = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent, // no nulo: así recibe el mouse
                Child = content,
                Cursor = Cursors.Hand,
                UseLayoutRounding = true,
            };
            // El relleno es propio (acento u hover): la celda no pinta fondo; el hover es la capa y apretado atenúa el contenido.
            PressVisual press = Motion.AttachPress(Cell, PressStyle.Row, paintBackground: false);
            press.Changed += () => _overlay.Opacity = press.IsOver && !press.IsPressed ? 1 : 0;
            Cells.OnClick(Cell, () =>
            {
                if (_shown is { Enabled: true }) onClick();
            });
        }

        public Border Cell { get; }

        public void SetName(string name) => SetText(_name, name);

        public void Paint(ControlTileState state, string glyph, Brush contrast)
        {
            if (state == _shown && glyph == _shownGlyph && ReferenceEquals(contrast, _shownContrast)) return;
            _shown = state;
            _shownGlyph = glyph;
            _shownContrast = contrast;

            SetText(_glyph, glyph);
            SetText(_state, state.State);
            if (state.On)
            {
                _fill.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
                _glyph.Foreground = contrast;
                _name.Foreground = contrast;
                _state.Foreground = contrast;
                _state.Opacity = 0.85;
            }
            else
            {
                _fill.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
                _glyph.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
                _name.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
                _state.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
                _state.Opacity = 1;
            }
            Cell.Opacity = state.Enabled ? 1 : 0.4;
            Cell.IsHitTestVisible = state.Enabled;
            Cell.Cursor = state.Enabled ? Cursors.Hand : Cursors.Arrow;
        }
    }
}
