using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;
using MediaTimeline = ZeroBar.Core.Status.MediaTimeline; // WPF también tiene un MediaTimeline (System.Windows.Media)

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de multimedia (T10a): portada 274×154, título, "Artista · Álbum", progreso (tiempo · <see cref="FlatSlider"/> · duración),
/// controles (anterior · play/pausa en círculo de acento · siguiente) y el pie con la app de origen; si hay más de una sesión, el pie
/// despliega la lista para elegir cuál mostrar. Mientras está abierto escucha al <see cref="MediaWatcher"/> (se engancha en
/// <see cref="OnOpening"/> y se suelta en <see cref="OnClosed"/>); si la sesión desaparece con el panel abierto, se cierra.
/// <para>
/// Excepción al presupuesto de reposo (SPEC §Presupuesto, aprobada): un <see cref="DispatcherTimer"/> de 1 s mueve el progreso con
/// <see cref="MediaTimeline.CurrentPosition"/> solo mientras el panel está abierto <i>y</i> la sesión reproduce con duración; se detiene
/// al pausar y al cerrar el panel.
/// </para>
/// <para>
/// Progreso: arrastrar o hacer clic manda <see cref="MediaWatcher.Seek"/> al soltar (durante el arrastre el tiempo actual sigue al
/// pulgar); con el teclado, un salto por pulsación. Si la sesión no permite buscar, el slider es de solo lectura (sin pulgar). Tras
/// buscar, el progreso ignora por un momento lo que reporte la app (<see cref="SeekHoldMs"/>) para que el pulgar no salte atrás.
/// Se muestra con duración (<see cref="MediaSnapshot.HasTimeline"/>): sin ella no hay a dónde buscar. Espacio = play/pausa, salvo con el
/// foco en el slider.
/// </para>
/// </summary>
internal sealed class MediaPanel : FlyoutContent
{
    private const double CoverHeight = 154, RowHeight = 36;
    private const int SliderMax = 1000, MaxVisibleRows = 5, SeekHoldMs = 1500, PopMs = 150, EnterMs = 150;
    private const string NoteGlyph = "", PreviousGlyph = "", PlayGlyph = "", PauseGlyph = "", NextGlyph = "";
    private const string ChevronGlyph = "", CheckGlyph = "";

    private readonly MediaWatcher _media;
    private readonly Func<double> _dpiScale;
    private readonly DispatcherTimer _timer;

    private readonly Border _cover = new();
    private readonly TextBlock _note = Cells.Glyph(NoteGlyph, 36);
    private readonly TextBlock _title = Cells.Label("", 14);
    private readonly TextBlock _subtitle = Cells.Label("", 13);
    private readonly TextBlock _time = Cells.Label("0:00", 11);
    private readonly TextBlock _duration = Cells.Label("0:00", 11, TextAlignment.Right);
    private readonly FlatSlider _slider = new() { Maximum = SliderMax, WheelStep = 0 };
    private readonly Grid _progress = new();
    private readonly TextBlock _playGlyph = Cells.Glyph(PlayGlyph, 16);
    private readonly TextBlock _sourceName = Cells.Label("", 13);
    private readonly TextBlock _sourceCount = Cells.Label("", 12);
    private readonly TextBlock _chevron = Cells.Glyph(ChevronGlyph, 12);
    private readonly StackPanel _list = new();
    private Border _previous = null!, _play = null!, _next = null!, _sourceRow = null!;
    private ThinScrollViewer _listHost = null!;
    private PressVisual _playPress = null!;
    private FlyoutHost? _host;

    private MediaSnapshot _snapshot = MediaSnapshot.None;
    private (string AppId, int Version)? _artKey;
    private IReadOnlyList<MediaSource>? _shownSources;
    private string? _shownSourceId;
    private long _holdUntil;
    private bool _subscribed, _opening, _expanded, _hasArt, _playEnabled = true;

    public MediaPanel(MediaWatcher media, Func<double> dpiScale)
    {
        _media = media;
        _dpiScale = dpiScale;
        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => UpdatePosition();
    }

    // ---- Armado ----

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();

        // Portada 274×154 (16:9): el pincel de imagen respeta el radio; sin portada, fondo de hover con la nota de 36.
        _cover.Height = CoverHeight;
        _cover.CornerRadius = new CornerRadius(6);
        _cover.UseLayoutRounding = true;
        _cover.Child = _note;
        _cover.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
        root.Children.Add(_cover);

        _title.FontWeight = FontWeights.SemiBold;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(_title);
        _subtitle.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _subtitle.Margin = new Thickness(0, 2, 0, 0);
        root.Children.Add(_subtitle);

        // Progreso: [tiempo 11] [slider] [duración 11].
        _progress.Margin = new Thickness(0, 8, 0, 0);
        _progress.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _progress.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _time.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _duration.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _slider.Margin = new Thickness(8, 0, 8, 0);
        _slider.ValueChanged += OnSliderChanged;
        _slider.DragCompleted += CommitSeek;
        Grid.SetColumn(_slider, 1);
        Grid.SetColumn(_duration, 2);
        _progress.Children.Add(_time);
        _progress.Children.Add(_slider);
        _progress.Children.Add(_duration);
        _progress.Visibility = Visibility.Collapsed;
        root.Children.Add(_progress);

        // Controles centrados, separados 16: anterior 32, play/pausa en círculo de 36, siguiente 32.
        _previous = Cells.Cell(32, 32, Cells.Glyph(PreviousGlyph, 16), PressStyle.Icon);
        _next = Cells.Cell(32, 32, Cells.Glyph(NextGlyph, 16), PressStyle.Icon);
        _play = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Child = _playGlyph,
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true,
        };
        _play.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
        _playGlyph.Foreground = FlyoutHost.AccentContrastBrush();
        // El relleno es el acento: no cambia de fondo; encima 0,9 y apretado 0,8 (como el botón primario).
        _playPress = Motion.AttachPress(_play, PressStyle.Icon, paintBackground: false);
        _playPress.Changed += UpdatePlayOpacity;
        Cells.OnClick(_previous, () => _media.Previous());
        Cells.OnClick(_play, () => _media.PlayPause());
        Cells.OnClick(_next, () => _media.Next());
        _previous.ToolTip = MediaText.Previous(L.Current);
        _next.ToolTip = MediaText.Next(L.Current);
        _play.Margin = new Thickness(16, 0, 16, 0);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        controls.Children.Add(_previous);
        controls.Children.Add(_play);
        controls.Children.Add(_next);
        root.Children.Add(controls);

        root.Children.Add(CreateSourceFooter());
        return root;
    }

    /// <summary>Pie: separador como el de <see cref="FlyoutHost.CreateFooter"/>, fila de 32 con la app y, si hay varias, "N fuentes" + chevron; debajo, la lista plegada.</summary>
    private UIElement CreateSourceFooter()
    {
        var separator = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8), SnapsToDevicePixels = true };
        separator.SetResourceReference(Border.BackgroundProperty, BarResources.Separator);

        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _sourceName.TextTrimming = TextTrimming.CharacterEllipsis;
        _sourceCount.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _sourceCount.Margin = new Thickness(8, 0, 6, 0);
        Grid.SetColumn(_sourceCount, 1);
        Grid.SetColumn(_chevron, 2);
        grid.Children.Add(_sourceName);
        grid.Children.Add(_sourceCount);
        grid.Children.Add(_chevron);

        _sourceRow = Cells.Cell(double.NaN, 32, grid, PressStyle.Row);
        _sourceRow.VerticalAlignment = VerticalAlignment.Top;
        Cells.OnClick(_sourceRow, ToggleSources);

        _listHost = new ThinScrollViewer(RowHeight, MaxVisibleRows * RowHeight) { Content = _list, Visibility = Visibility.Collapsed };

        var panel = new StackPanel();
        panel.Children.Add(separator);
        panel.Children.Add(_sourceRow);
        panel.Children.Add(_listHost);
        return panel;
    }

    /// <summary>
    /// Sombra de legibilidad: todo menos la portada (imagen, sin texto) y la fila de progreso. Esa fila se mueve cada segundo mientras
    /// suena; el slider queda sin sombra y solo los textos de tiempo (1 vez por segundo, tan chicos que no pesan) la llevan.
    /// </summary>
    public override IEnumerable<UIElement> ShadowTargets(UIElement built)
    {
        foreach (UIElement child in ((Panel)built).Children)
            if (!ReferenceEquals(child, _cover) && !ReferenceEquals(child, _progress)) yield return child;
        yield return _time;
        yield return _duration;
    }

    // ---- Apertura y cierre ----

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _media.Changed += OnChanged;
        }
        _playGlyph.Foreground = FlyoutHost.AccentContrastBrush(); // el acento pudo cambiar con el tema
        _expanded = false;
        _holdUntil = 0;
        _opening = true; // lo que cambió con el panel cerrado aparece ya puesto, sin animar
        _shownSources = null;
        Apply(_media.Current);
        _opening = false;
    }

    public override void OnClosed()
    {
        _timer.Stop();
        if (_subscribed)
        {
            _subscribed = false;
            _media.Changed -= OnChanged;
        }
        // La portada de 274 px no se queda en memoria con el panel cerrado.
        _artKey = null;
        if (_hasArt)
        {
            _hasArt = false;
            _cover.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
            _note.Visibility = Visibility.Visible;
        }
        _expanded = false;
        _listHost.Visibility = Visibility.Collapsed;
        _list.Children.Clear();
        _shownSources = null;
    }

    public override bool OnKeyDown(Key key)
    {
        if (key != Key.Space || Keyboard.FocusedElement is FlatSlider) return false;
        if (_snapshot.HasSession && _snapshot.CanPlayPause) _media.PlayPause();
        return true;
    }

    private void OnChanged(MediaSnapshot snapshot) => Apply(snapshot);

    // ---- Pintado ----

    private void Apply(MediaSnapshot snapshot)
    {
        _snapshot = snapshot;
        if (!snapshot.HasSession)
        {
            _timer.Stop();
            _host?.Close(); // la sesión desapareció con el panel abierto
            return;
        }

        SetText(_title, MediaText.DisplayTitle(snapshot));
        string subtitle = MediaText.ArtistAlbum(snapshot);
        SetText(_subtitle, subtitle);
        _subtitle.Visibility = subtitle.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        ApplyProgress(snapshot);
        ApplyControls(snapshot);
        ApplySources(snapshot);
        EnsureArt();
        UpdateTimer();
    }

    private void ApplyProgress(MediaSnapshot snapshot)
    {
        bool show = snapshot.HasTimeline;
        _progress.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        TimeSpan duration = snapshot.End - snapshot.Start;
        double width = duration >= TimeSpan.FromHours(1) ? 44 : 34; // estable por canción: el tiempo no desplaza al slider
        _time.MinWidth = width;
        _duration.MinWidth = width;
        SetText(_duration, MediaTimeline.Format(duration));
        _slider.ReadOnly = !snapshot.CanSeek;
        // Teclado: ±5 s y ±30 s.
        _slider.SmallStep = Math.Max(1, (int)Math.Round(5.0 / duration.TotalSeconds * SliderMax));
        _slider.LargeStep = Math.Max(2, _slider.SmallStep * 6);
        UpdatePosition();
    }

    private void ApplyControls(MediaSnapshot snapshot)
    {
        Lang lang = L.Current;
        string glyph = snapshot.IsPlaying ? PauseGlyph : PlayGlyph;
        if (_playGlyph.Text != glyph)
        {
            _playGlyph.Text = glyph;
            if (!_opening) Motion.Pop(_playGlyph, 0.6, PopMs); // cambio play ↔ pausa
        }
        string tip = snapshot.IsPlaying ? MediaText.Pause(lang) : MediaText.Play(lang);
        if (_play.ToolTip as string != tip) _play.ToolTip = tip;
        SetEnabled(_previous, snapshot.CanPrevious);
        SetEnabled(_next, snapshot.CanNext);
        _playEnabled = snapshot.CanPlayPause;
        _play.IsHitTestVisible = _playEnabled;
        UpdatePlayOpacity();
    }

    private static void SetEnabled(Border cell, bool enabled)
    {
        cell.Opacity = enabled ? 1 : 0.4;
        cell.IsHitTestVisible = enabled;
    }

    private void UpdatePlayOpacity() =>
        _play.Opacity = !_playEnabled ? 0.4 : _playPress.IsPressed ? 0.8 : _playPress.IsOver ? 0.9 : 1;

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    // ---- Progreso ----

    /// <summary>Pone el pulgar y el tiempo en la posición de ahora (a menos que el usuario lo esté arrastrando o acabe de buscar).</summary>
    private void UpdatePosition()
    {
        if (!_snapshot.HasTimeline || _slider.IsDragging || Environment.TickCount64 < _holdUntil) return;
        TimeSpan duration = _snapshot.End - _snapshot.Start;
        TimeSpan elapsed = MediaTimeline.CurrentPosition(_snapshot, DateTimeOffset.UtcNow) - _snapshot.Start;
        _slider.Value = (int)Math.Round(Math.Clamp(elapsed / duration, 0, 1) * SliderMax);
        SetText(_time, MediaTimeline.Format(elapsed));
    }

    // Arrastrando, el tiempo sigue al pulgar; con el teclado (sin arrastre) cada pulsación busca.
    private void OnSliderChanged(int value)
    {
        SetText(_time, MediaTimeline.Format(PositionOf(value) - _snapshot.Start));
        if (!_slider.IsDragging) CommitSeek(value);
    }

    private void CommitSeek(int value)
    {
        if (!_snapshot.HasTimeline || !_snapshot.CanSeek) return;
        _holdUntil = Environment.TickCount64 + SeekHoldMs;
        _media.Seek(PositionOf(value));
    }

    private TimeSpan PositionOf(int value) =>
        _snapshot.Start + TimeSpan.FromTicks((_snapshot.End - _snapshot.Start).Ticks * Math.Clamp(value, 0, SliderMax) / SliderMax);

    // Un tick por segundo, solo con el panel abierto y la sesión reproduciendo con duración.
    private void UpdateTimer()
    {
        bool run = _subscribed && _snapshot.HasSession && _snapshot.IsPlaying && _snapshot.HasTimeline;
        if (run == _timer.IsEnabled) return;
        if (run) _timer.Start();
        else _timer.Stop();
    }

    // ---- Fuentes ----

    private void ApplySources(MediaSnapshot snapshot)
    {
        SetText(_sourceName, snapshot.AppName);
        bool many = snapshot.Sources.Count > 1;
        SetText(_sourceCount, many ? MediaText.SourceCount(snapshot.Sources.Count, L.Current) : "");
        _sourceCount.Visibility = many ? Visibility.Visible : Visibility.Collapsed;
        _chevron.Visibility = many ? Visibility.Visible : Visibility.Collapsed;
        _sourceRow.Cursor = many ? Cursors.Hand : null;
        _sourceRow.IsHitTestVisible = many; // con una sola sesión la fila no es clicable
        _sourceRow.ToolTip = many ? MediaText.Sources(L.Current) : null;
        if (!many && _expanded) Collapse();

        bool same = _shownSources is not null && _shownSources.SequenceEqual(snapshot.Sources)
            && string.Equals(_shownSourceId, snapshot.AppId, StringComparison.OrdinalIgnoreCase);
        if (same) return;
        _shownSources = snapshot.Sources;
        _shownSourceId = snapshot.AppId;
        _list.Children.Clear();
        if (many) foreach (MediaSource source in snapshot.Sources) _list.Children.Add(CreateSourceRow(source, source.AppId.Equals(snapshot.AppId, StringComparison.OrdinalIgnoreCase)));
    }

    private void ToggleSources()
    {
        if (_expanded) Collapse();
        else
        {
            _expanded = true;
            _listHost.Visibility = Visibility.Visible;
            Motion.Enter(_listHost, -6, EnterMs); // el área nueva entra con fundido y 6 px desde arriba
        }
    }

    private void Collapse()
    {
        _expanded = false;
        _listHost.Visibility = Visibility.Collapsed;
    }

    private Border CreateSourceRow(MediaSource source, bool selected)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock name = Cells.Label(source.AppName, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        grid.Children.Add(name);
        if (selected)
        {
            TextBlock check = Cells.Glyph(CheckGlyph, 12);
            check.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Accent);
            check.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(check, 1);
            grid.Children.Add(check);
        }
        Border row = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.ToolTip = source.AppName;
        if (!selected) row.Cursor = Cursors.Hand;
        Cells.OnClick(row, () =>
        {
            if (!selected) _media.ChooseSource(source.AppId);
            Collapse();
        });
        return row;
    }

    // ---- Portada ----

    private void EnsureArt()
    {
        if (!_subscribed) return;
        (string, int) key = (_snapshot.AppId, _snapshot.ArtVersion);
        if (_artKey == key) return;
        _artKey = key;
        _ = LoadArtAsync(key);
    }

    private async Task LoadArtAsync((string AppId, int Version) key)
    {
        byte[]? bytes = null;
        try { bytes = await _media.ReadThumbnailAsync(); }
        catch (Exception ex) { Log.Warn("multimedia: falló la portada del panel", ex); }
        if (_artKey != key || !_subscribed) return; // llegó tarde: otra canción o el panel se cerró

        ImageBrush? brush = null;
        if (bytes is not null)
        {
            double scale = Math.Max(1, _dpiScale());
            brush = MediaArt.CreateBrush(bytes, (int)Math.Ceiling(FlyoutHost.ContentWidth * scale), (int)Math.Ceiling(CoverHeight * scale));
        }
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
        Motion.FadeIn(_cover, PopMs);
    }
}
