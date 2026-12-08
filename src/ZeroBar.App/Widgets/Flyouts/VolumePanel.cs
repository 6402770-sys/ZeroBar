using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del volumen: fila con botón de silencio, slider (<see cref="FlatSlider"/>) y nivel; lista de salidas de audio (clic en una
/// la deja como predeterminada; con más de <see cref="MaxVisibleRows"/> se desplaza) y el pie al mezclador de volumen. Mientras está
/// abierto escucha al vigilante (<c>Changed</c> y <c>OutputsChanged</c>); al cerrarse se desuscribe. Si no se puede cambiar la salida
/// (el vigilante ya abrió Configuración de sonido), se cierra.
/// <para>
/// Con <see cref="AudioPanelKind.Input"/> (micrófono, T15b) es el mismo panel sobre las entradas: glifos y textos del micrófono, un medidor de
/// nivel bajo el slider (timer de 50 ms y flujo de captura solo con el panel abierto) y el pie a Configuración de sonido. Con el default
/// (<see cref="AudioPanelKind.Output"/>) es el del volumen de siempre.
/// </para>
/// </summary>
internal enum AudioPanelKind { Output, Input }

internal sealed class VolumePanel : FlyoutContent
{
    private const double RowHeight = 36;
    private const int MaxVisibleRows = 6;
    private const string SpeakerGlyph = "", CheckGlyph = "";

    private readonly AudioEndpointWatcher _audio;
    private readonly bool _input;
    private readonly MeterBar _meter = new();
    private System.Windows.Threading.DispatcherTimer? _meterTimer;
    private double _meterShown;
    private readonly FlatSlider _slider = new();
    private readonly TextBlock _level = Cells.Label("", 13, TextAlignment.Right);
    private readonly StackPanel _list = new();
    private Border? _muteButton;
    private TextBlock? _muteGlyph;
    private FlyoutHost? _host;
    private VolumeSnapshot _snapshot = VolumeSnapshot.NoDevice;
    private IReadOnlyList<AudioOutput>? _shownOutputs;
    private bool _subscribed, _opening;

    public VolumePanel(AudioEndpointWatcher audio, AudioPanelKind kind = AudioPanelKind.Output)
    {
        _audio = audio;
        _input = kind == AudioPanelKind.Input;
    }

    private string GlyphFor(VolumeSnapshot snapshot) => _input ? MicText.Glyph(snapshot) : VolumeText.Glyph(snapshot);

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();

        // Fila de volumen (40): [mute 28] [slider] [nivel 32].
        var row = new Grid { Height = 40 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _muteButton = FlyoutHost.CreateGlyphButton(GlyphFor(VolumeSnapshot.NoDevice), "", ToggleMute);
        _muteGlyph = (TextBlock)_muteButton.Child;
        _slider.Margin = new Thickness(8, 0, 8, 0);
        _slider.ValueChanged += OnSliderChanged;
        _level.Width = 32;
        Grid.SetColumn(_slider, 1);
        Grid.SetColumn(_level, 2);
        row.Children.Add(_muteButton);
        row.Children.Add(_slider);
        row.Children.Add(_level);
        root.Children.Add(row);
        if (_input)
        {
            // Medidor de nivel de entrada bajo el slider (alineado con él: botón de 28 + 8 de margen a la izquierda; 32 + 8 a la derecha).
            _meter.Margin = new Thickness(36, 0, 40, 4);
            root.Children.Add(_meter);
        }

        // Salidas.
        TextBlock title = Cells.Label(_input ? L.T("Entrada", "Input") : L.T("Salida", "Output"), 12);
        title.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        title.Margin = new Thickness(0, 12, 0, 4);
        root.Children.Add(title);
        root.Children.Add(new ThinScrollViewer(RowHeight, MaxVisibleRows * RowHeight) { Content = _list });

        root.Children.Add(_input
            ? host.CreateFooter(L.T("Configuración de sonido", "Sound settings"), ShellLauncher.SoundSettingsUri)
            : host.CreateFooter(L.T("Mezclador de volumen", "Volume mixer"), ShellLauncher.VolumeMixerUri));
        ApplySnapshot(_audio.Current);
        RefreshOutputs();
        return root;
    }

    /// <summary>Sombra de legibilidad: todo menos el medidor de nivel de entrada, que se redibuja cada 50 ms mientras está abierto.</summary>
    public override IEnumerable<UIElement> ShadowTargets(UIElement built) =>
        ((Panel)built).Children.Cast<UIElement>().Where(child => !ReferenceEquals(child, _meter));

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _audio.Changed += OnChanged;
            _audio.OutputsChanged += RefreshOutputs;
        }
        ApplySnapshot(_audio.Current);
        if (_input) StartMeter();
        _opening = true; // lo que cambió con el panel cerrado aparece ya puesto, sin animar
        RefreshOutputs();
        _opening = false;
    }

    public override void OnClosed()
    {
        if (_input) StopMeter();
        if (!_subscribed) return;
        _subscribed = false;
        _audio.Changed -= OnChanged;
        _audio.OutputsChanged -= RefreshOutputs;
    }

    // ---- Medidor de entrada (solo Input, solo abierto) ----

    private void StartMeter()
    {
        _audio.StartMetering();
        _meterShown = 0;
        _meter.Set(0, false);
        _meterTimer ??= new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(50),
        };
        _meterTimer.Tick -= OnMeterTick;
        _meterTimer.Tick += OnMeterTick;
        _meterTimer.Start();
    }

    private void StopMeter()
    {
        _meterTimer?.Stop();
        _audio.StopMetering();
    }

    private void OnMeterTick(object? sender, EventArgs e)
    {
        double next = MicText.MeterNext(_meterShown, MicText.MeterFraction(_audio.ReadPeak()));
        if (next == _meterShown) return;
        _meterShown = next;
        _meter.Set(next, false);
    }

    // ---- Volumen ----

    private void OnChanged(VolumeSnapshot snapshot) => ApplySnapshot(snapshot);

    private void ApplySnapshot(VolumeSnapshot snapshot)
    {
        _snapshot = snapshot;
        string glyph = GlyphFor(snapshot);
        if (_muteGlyph is not null && _muteGlyph.Text != glyph) _muteGlyph.Text = glyph;
        string tip = snapshot.Muted ? L.T("Quitar silencio", "Unmute") : L.T("Silenciar", "Mute");
        if (_muteButton is not null && _muteButton.ToolTip as string != tip) _muteButton.ToolTip = tip;

        _slider.IsEnabled = snapshot.HasDevice;
        if (!_slider.IsDragging) _slider.Value = snapshot.Level; // en un arrastre manda el mouse, no el eco del sistema
        SetLevelText(snapshot.HasDevice ? (_slider.IsDragging ? _slider.Value : snapshot.Level) : null);
    }

    private void SetLevelText(int? level)
    {
        string text = level?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "";
        if (_level.Text != text) _level.Text = text;
    }

    private void OnSliderChanged(int value)
    {
        SetLevelText(value);
        _audio.SetLevel(value);
    }

    private void ToggleMute()
    {
        if (!_snapshot.HasDevice) return;
        _audio.SetMuted(!_snapshot.Muted);
    }

    // ---- Salidas ----

    private void RefreshOutputs()
    {
        IReadOnlyList<AudioOutput> outputs = _audio.ListOutputs();
        if (_shownOutputs is not null && _shownOutputs.SequenceEqual(outputs)) return;
        // El check aparece con animación solo si la predeterminada cambió con el panel ya mostrado (no al abrirlo ni al armarlo).
        string? previousDefault = _shownOutputs?.FirstOrDefault(o => o.IsDefault)?.Id;
        string? newDefault = outputs.FirstOrDefault(o => o.IsDefault)?.Id;
        bool animateCheck = !_opening && _shownOutputs is not null && newDefault is not null && newDefault != previousDefault;
        _shownOutputs = outputs;

        _list.Children.Clear();
        if (outputs.Count == 0)
        {
            TextBlock none = Cells.Label(_input ? L.T("No hay dispositivos de entrada", "No input devices") : L.T("No hay dispositivos de salida", "No output devices"), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.Margin = new Thickness(8, 0, 8, 0);
            _list.Children.Add(new Border { Height = RowHeight, Child = none });
            return;
        }
        foreach (AudioOutput output in outputs) _list.Children.Add(CreateOutputRow(output, animateCheck && output.IsDefault));
    }

    private Border CreateOutputRow(AudioOutput output, bool animateCheck)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock speaker = Cells.Glyph(_input ? MicText.GlyphOn : SpeakerGlyph, 14);
        TextBlock name = Cells.Label(output.Name, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(10, 0, 8, 0);
        Grid.SetColumn(name, 1);
        grid.Children.Add(speaker);
        grid.Children.Add(name);
        if (output.IsDefault)
        {
            TextBlock check = Cells.Glyph(CheckGlyph, 12);
            check.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Accent);
            Grid.SetColumn(check, 2);
            grid.Children.Add(check);
            if (animateCheck)
            {
                // Fundido y escala 0,6 → 1 (desde el centro) apenas la fila entra al árbol; sin animaciones queda como está.
                check.Loaded += OnCheckLoaded;

                static void OnCheckLoaded(object sender, RoutedEventArgs e)
                {
                    var glyph = (TextBlock)sender;
                    glyph.Loaded -= OnCheckLoaded;
                    Motion.Pop(glyph, 0.6, 150);
                }
            }
        }

        Border row = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.ToolTip = output.Name;
        if (!output.IsDefault) row.Cursor = Cursors.Hand;
        bool pressed = false;
        row.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
        row.MouseLeave += (_, _) => pressed = false;
        row.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            e.Handled = true;
            if (output.IsDefault) return;
            if (!_audio.SetDefaultOutput(output.Id)) _host?.Close(); // plan B: ya se abrió Configuración de sonido
        };
        return row;
    }
}
