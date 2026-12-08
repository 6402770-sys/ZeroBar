using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Multimedia (T10a): lo que suena ahora, con portada, visualizer, título/artista y anterior · play/pausa · siguiente. Sin sesión
/// colapsa (ancho 0) y pide redibujar la barra al cambiar de presencia (como <see cref="BatteryView"/>); con sesión el ancho es
/// siempre el mismo (portada + visualizer + texto fijo + 3 botones), cambie o no la canción. Clic en el bloque de información = panel
/// (<see cref="MediaPanel"/>); rueda sobre el widget = volumen ±2 por muesca (como <see cref="VolumeView"/>).
/// <para>
/// Ajuste <c>visualizer</c> en off: sin barras (ni su hueco) y el timer nunca arranca.
/// </para>
/// <para>
/// Escucha al <see cref="MediaWatcher"/> entre Loaded y Unloaded. Mientras hay sesión también mantiene enganchado al vigilante de audio
/// (sin él no hay dispositivo enlazado: ni rueda ni medidor).
/// </para>
/// <para>
/// <b>Excepción al presupuesto de reposo (SPEC §Presupuesto, aprobada):</b> el visualizer usa un <see cref="DispatcherTimer"/> de 50 ms
/// (20 Hz) que lee el pico de audio y mueve las barras con <see cref="Visualizer"/>. Corre solo mientras hay sesión <i>reproduciendo</i>,
/// la vista está cargada y visible, <see cref="Motion.Enabled"/> y la barra no está auto-ocultada. Se detiene al pausar, quedar sin
/// sesión, descargarse la vista, apagarse las animaciones y al ocultarse la barra (<see cref="WidgetServices.BarHiddenChanged"/>); detenido,
/// las barras quedan quietas a la altura mínima. Si las animaciones se apagan con el timer andando, el propio tick lo nota y se detiene;
/// se vuelve a evaluar con cada cambio de la sesión, al pasar el mouse o al cambiar la visibilidad.
/// </para>
/// </summary>
internal sealed class MediaView : WidgetView
{
    private const double CoverSize = 28, TextWidth = 120, BarWidth = 3, BarGap = 2, BarMaxHeight = 16;
    private const double VizWidth = Visualizer.Bars * BarWidth + (Visualizer.Bars - 1) * BarGap; // 18
    private const double InfoPadX = 6, Gap = 6, ButtonWidth = 28;
    private const string NoteGlyph = "", PreviousGlyph = "", PlayGlyph = "", PauseGlyph = "", NextGlyph = "";
    private const int VizIntervalMs = 50, CoverFadeMs = 150;

    private static readonly Action<VolumeSnapshot> KeepAudioAlive = static _ => { }; // solo para que el vigilante de audio quede enganchado

    private readonly MediaWatcher _media;
    private readonly AudioEndpointWatcher _audio;
    private readonly FlyoutHost _flyout;
    private readonly StackPanel _row;
    private readonly Border _info, _cover, _previous, _play, _next;
    private readonly TextBlock _note, _title, _artist, _playGlyph;
    private readonly StackPanel _texts;
    private readonly ScaleTransform[] _scales = new ScaleTransform[Visualizer.Bars];
    private readonly double[] _heights = new double[Visualizer.Bars];
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();

    private MediaSnapshot _shown = MediaSnapshot.None;
    private (string AppId, int Version)? _artKey;
    private double _lastSeconds;
    private int _wheel;
    private readonly bool _vizOn; // ajuste "visualizer" (se lee al construir la vista; cambiarlo la recrea)
    private bool _present, _attached, _audioHeld, _vizAtRest = true, _hasArt;

    public MediaView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        _media = context.Services.Media;
        _audio = context.Services.Audio;
        Array.Fill(_heights, Visualizer.MinHeight);

        int cellHeight = context.CellHeight;
        double infoHeight = Math.Min(CoverSize + 8, cellHeight);
        double vertical = Math.Max(0, Math.Min(4, (cellHeight - CoverSize) / 2));

        // Portada 28×28 radio 4: el pincel de imagen respeta el radio; sin portada, cuadrado de hover con la nota.
        _note = Cells.Glyph(NoteGlyph, 14);
        _cover = new Border { Width = CoverSize, Height = CoverSize, CornerRadius = new CornerRadius(4), Child = _note, UseLayoutRounding = true };
        _cover.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);

        // Visualizer: 4 barras de 3 px, separadas 2 px, de 16 px de alto, ancladas abajo (crecen con ScaleY desde la base).
        // Con el ajuste "visualizer" en off no se crean (ni su hueco: el ancho es el de siempre menos barras y un espacio) y el timer no corre nunca.
        _vizOn = WidgetOptions.MediaVisualizer(instance);
        Canvas? viz = null;
        if (_vizOn)
        {
            viz = new Canvas { Width = VizWidth, Height = BarMaxHeight, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            for (int i = 0; i < Visualizer.Bars; i++)
            {
                _scales[i] = new ScaleTransform(1, Visualizer.MinHeight);
                Border bar = Cells.Bar(BarWidth, BarMaxHeight, BarWidth / 2, BarResources.Accent);
                bar.RenderTransformOrigin = new Point(0.5, 1);
                bar.RenderTransform = _scales[i];
                Canvas.SetLeft(bar, i * (BarWidth + BarGap));
                viz.Children.Add(bar);
            }
        }

        // Texto de ancho fijo: título 12 SemiBold y artista 11 gris. Con la barra baja (< 44), solo el título (centrado).
        _title = Cells.Label("", 12);
        _title.FontWeight = FontWeights.SemiBold;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _artist = Cells.Label("", 11);
        _artist.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _artist.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = _texts = new StackPanel { Width = TextWidth, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(_title);
        if (context.BarHeight >= 44) texts.Children.Add(_artist);

        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(_cover);
        if (viz is not null)
        {
            viz.Margin = new Thickness(Gap, 0, Gap, 0);
            content.Children.Add(viz);
        }
        else texts.Margin = new Thickness(Gap, 0, 0, 0);
        content.Children.Add(texts);
        double vizSpace = _vizOn ? VizWidth + Gap : 0;
        _info = Cells.Cell(InfoPadX * 2 + CoverSize + Gap + vizSpace + TextWidth, infoHeight, content, PressStyle.Row);
        _info.Padding = new Thickness(InfoPadX, vertical, InfoPadX, vertical);
        Cells.OnClick(_info, () => _flyout!.Toggle());

        _playGlyph = Cells.Glyph(PlayGlyph, 14);
        _previous = CreateButton(Cells.Glyph(PreviousGlyph, 14), cellHeight, () => _media.Previous());
        _play = CreateButton(_playGlyph, cellHeight, () => _media.PlayPause());
        _next = CreateButton(Cells.Glyph(NextGlyph, 14), cellHeight, () => _media.Next());

        _row = new StackPanel { Orientation = Orientation.Horizontal, Height = cellHeight, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
        _row.Children.Add(_info);
        _row.Children.Add(_previous);
        _row.Children.Add(_play);
        _row.Children.Add(_next);
        _row.MouseWheel += OnWheel;
        Child = _row;

        _flyout = new FlyoutHost(context, _row, new MediaPanel(_media, () => VisualTreeHelper.GetDpi(this).DpiScaleX));
        _timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(VizIntervalMs) };
        _timer.Tick += OnTick;

        // Lectura de una sola vez: así el ancho ya es el correcto en la primera medida (sin sesión no ocupa nada).
        Apply(_media.Current, notifyWidth: false);
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        IsVisibleChanged += (_, _) => UpdateVisualizer();
        _info.MouseEnter += (_, _) => UpdateVisualizer(); // por si se apagaron o prendieron las animaciones con el timer detenido
    }

    private static Border CreateButton(TextBlock glyph, int cellHeight, Action onClick)
    {
        Border cell = Cells.Cell(ButtonWidth, Math.Min(32, cellHeight), glyph, PressStyle.Icon);
        Cells.OnClick(cell, onClick);
        return cell;
    }

    // ---- Vigilante ----

    private void Attach()
    {
        _attached = true;
        _media.Changed -= OnMedia;
        _media.Changed += OnMedia;
        Context.Services.BarHiddenChanged -= UpdateVisualizer;
        Context.Services.BarHiddenChanged += UpdateVisualizer;
        _artKey = null; // si estuvo descargada, la portada se vuelve a pedir
        Apply(_media.Current, notifyWidth: true);
        SyncAudio();
        EnsureArt();
        UpdateVisualizer();
    }

    private void Detach()
    {
        _attached = false;
        _media.Changed -= OnMedia;
        Context.Services.BarHiddenChanged -= UpdateVisualizer;
        StopVisualizer();
        SyncAudio();
    }

    private void OnMedia(MediaSnapshot snapshot) => Apply(snapshot, notifyWidth: true);

    /// <summary>El vigilante de audio queda enganchado mientras la vista está cargada y hay sesión (la rueda y el medidor lo necesitan).</summary>
    private void SyncAudio()
    {
        bool want = _attached && _present;
        if (want == _audioHeld) return;
        _audioHeld = want;
        if (want) _audio.Changed += KeepAudioAlive;
        else _audio.Changed -= KeepAudioAlive;
    }

    private void Apply(MediaSnapshot snapshot, bool notifyWidth)
    {
        if (snapshot.Equals(_shown) && _present == snapshot.HasSession) return;
        _shown = snapshot;

        if (_present != snapshot.HasSession)
        {
            _present = snapshot.HasSession;
            _row.Visibility = snapshot.HasSession ? Visibility.Visible : Visibility.Collapsed;
            SyncAudio();
            if (notifyWidth) Context.Services.RequestRender();
        }
        if (!snapshot.HasSession)
        {
            StopVisualizer();
            return;
        }

        Lang lang = L.Current;
        SetText(_title, MediaText.DisplayTitle(snapshot));
        SetText(_artist, snapshot.Artist.Trim());
        string tip = MediaText.InfoTooltip(snapshot, lang);
        if (_info.ToolTip as string != tip) _info.ToolTip = tip;

        string glyph = snapshot.IsPlaying ? PauseGlyph : PlayGlyph;
        if (_playGlyph.Text != glyph) _playGlyph.Text = glyph;
        string playTip = snapshot.IsPlaying ? MediaText.Pause(lang) : MediaText.Play(lang);
        if (_play.ToolTip as string != playTip) _play.ToolTip = playTip;
        if (_previous.ToolTip is null) _previous.ToolTip = MediaText.Previous(lang);
        if (_next.ToolTip is null) _next.ToolTip = MediaText.Next(lang);
        SetEnabled(_previous, snapshot.CanPrevious);
        SetEnabled(_play, snapshot.CanPlayPause);
        SetEnabled(_next, snapshot.CanNext);

        EnsureArt();
        UpdateVisualizer();
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    // Deshabilitado: atenuado al 40 % y sin mouse (ni hover, ni apretado, ni clic).
    private static void SetEnabled(Border cell, bool enabled)
    {
        cell.Opacity = enabled ? 1 : 0.4;
        cell.IsHitTestVisible = enabled;
    }

    // ---- Portada ----

    // Pide la portada si es otra sesión o cambió la versión (solo con la vista cargada: decodifica con el DPI de la ventana).
    private void EnsureArt()
    {
        if (!_attached || !_shown.HasSession) return;
        (string, int) key = (_shown.AppId, _shown.ArtVersion);
        if (_artKey == key) return;
        _artKey = key;
        _ = LoadArtAsync(key);
    }

    private async Task LoadArtAsync((string AppId, int Version) key)
    {
        byte[]? bytes = null;
        try { bytes = await _media.ReadThumbnailAsync(); }
        catch (Exception ex) { Log.Warn("multimedia: falló la portada", ex); }
        if (_artKey != key || !_attached) return; // llegó tarde: otra canción o la vista se descargó

        ImageBrush? brush = null;
        if (bytes is not null)
        {
            int px = (int)Math.Ceiling(CoverSize * VisualTreeHelper.GetDpi(this).DpiScaleX);
            brush = MediaArt.CreateBrush(bytes, px, px);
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
        Motion.FadeIn(_cover, CoverFadeMs);
    }

    // ---- Rueda: volumen ----

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        // Los touchpads mandan deltas parciales: se acumulan hasta completar una muesca (120).
        _wheel += e.Delta;
        int notches = _wheel / 120;
        if (notches == 0) return;
        _wheel -= notches * 120;
        _audio.ChangeVolume(notches);
    }

    // ---- Visualizer ----

    private void UpdateVisualizer()
    {
        bool run = _vizOn && _attached && _shown.HasSession && _shown.IsPlaying && IsVisible && Motion.Enabled && !Context.Services.IsBarHidden();
        if (!run)
        {
            StopVisualizer();
            return;
        }
        if (_timer.IsEnabled) return;
        _clock.Restart();
        _lastSeconds = 0;
        _timer.Start();
    }

    private void StopVisualizer()
    {
        _timer.Stop();
        _clock.Reset();
        if (_vizAtRest) return;
        _vizAtRest = true;
        for (int i = 0; i < _heights.Length; i++)
        {
            _heights[i] = Visualizer.MinHeight;
            _scales[i].ScaleY = Visualizer.MinHeight;
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // Las condiciones pueden haber cambiado sin aviso (las animaciones se apagan sin evento): se re-evalúan acá, barato.
        if (!Motion.Enabled || !IsVisible || Context.Services.IsBarHidden())
        {
            StopVisualizer();
            return;
        }
        double seconds = _clock.Elapsed.TotalSeconds;
        double delta = seconds - _lastSeconds;
        _lastSeconds = seconds;
        Visualizer.Step(_heights, _audio.ReadPeak(), seconds, delta);
        _vizAtRest = false;
        for (int i = 0; i < _heights.Length; i++) _scales[i].ScaleY = _heights[i];
    }

    /// <summary>
    /// Sombra de legibilidad en la portada, el texto y los tres botones, pero no en el visualizer: con la sombra encima, sus 20 cuadros
    /// por segundo volvían a renderizar todo el bloque a través del efecto (medido con música: ~2,5× la CPU de Sólido).
    /// </summary>
    public override void SetLegibilityShadow(Effect? shadow)
    {
        foreach (UIElement part in new UIElement[] { _cover, _texts, _previous, _play, _next })
            if (!ReferenceEquals(part.Effect, shadow)) part.Effect = shadow;
    }
}
