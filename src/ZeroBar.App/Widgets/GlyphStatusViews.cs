using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets;

/// <summary>Base de volumen, red y batería: celda de 32 con un glifo de 16 px que se cambia en el lugar. Se engancha al vigilante al cargarse y se suelta al descargarse.</summary>
internal abstract class GlyphStatusView : ClickableCellView
{
    private readonly TextBlock _glyph;

    protected GlyphStatusView(WidgetInstance instance, WidgetContext context, string glyph) : this(instance, context, Cells.Glyph(glyph, 16)) { }

    private GlyphStatusView(WidgetInstance instance, WidgetContext context, TextBlock glyph) : base(instance, context, 32, glyph)
    {
        _glyph = glyph;
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    /// <summary>Se carga en el árbol visual: enganchar el vigilante y pintar su estado actual.</summary>
    protected abstract void Attach();

    /// <summary>Se descarga: soltar el vigilante (las vistas se recrean al recargar los ajustes y los eventos estáticos no sueltan solos).</summary>
    protected abstract void Detach();

    protected void Show(string glyph, string tip, bool dimmed = false)
    {
        if (_glyph.Text != glyph) _glyph.Text = glyph;
        double opacity = dimmed ? 0.4 : 1; // sin dispositivo (micrófono, brillo): glifo atenuado
        if (_glyph.Opacity != opacity) _glyph.Opacity = opacity;
        SetTip(tip);
    }
}

/// <summary>Volumen: glifo por nivel, tooltip con dispositivo y nivel, rueda = ±2 por muesca, clic = panel propio (<see cref="VolumePanel"/>: nivel, silencio, salidas de audio y mezclador).</summary>
internal sealed class VolumeView : GlyphStatusView
{
    private readonly Platform.Status.AudioEndpointWatcher _audio;
    private readonly FlyoutHost? _flyout; // null en el "X de Windows"
    private VolumeSnapshot? _shown;
    private int _wheel;

    public VolumeView(WidgetInstance instance, WidgetContext context) : base(instance, context, VolumeText.Glyph(VolumeSnapshot.NoDevice))
    {
        _audio = context.Services.Audio;
        _flyout = IsNativeTwin ? null : new FlyoutHost(context, Cell, new VolumePanel(_audio));
        Cell.MouseWheel += OnWheel;
    }

    protected override void Attach()
    {
        _audio.Changed -= Apply;
        _audio.Changed += Apply;
        Apply(_audio.Current);
    }

    protected override void Detach() => _audio.Changed -= Apply;

    private void Apply(VolumeSnapshot snapshot)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        Show(VolumeText.Glyph(snapshot), VolumeText.Tooltip(snapshot, L.Current));
    }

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

    protected override void OnClick() => _flyout?.Toggle();
}

/// <summary>Red: glifo por tipo y barras de señal, tooltip con el nombre y el acceso a Internet, clic = panel propio (<see cref="WifiPanel"/>: interruptor del radio, conexión actual y redes cercanas). Las barras no avisan: se relee al pasar el mouse.</summary>
internal sealed class NetworkView : GlyphStatusView
{
    private readonly Platform.Status.NetworkStatusWatcher _network;
    private readonly FlyoutHost? _flyout; // null en el "X de Windows"
    private NetworkSnapshot? _shown;

    public NetworkView(WidgetInstance instance, WidgetContext context) : base(instance, context, NetworkText.Glyph(NetworkSnapshot.Disconnected))
    {
        _network = context.Services.Network;
        _flyout = IsNativeTwin ? null : new FlyoutHost(context, Cell, new WifiPanel(context.Services.Wifi, _network));
        Cell.MouseEnter += (_, _) => _network.Refresh();
    }

    protected override void Attach()
    {
        _network.Changed -= Apply;
        _network.Changed += Apply;
        Apply(_network.Current);
    }

    protected override void Detach() => _network.Changed -= Apply;

    private void Apply(NetworkSnapshot snapshot)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        Show(NetworkText.Glyph(snapshot), NetworkText.Tooltip(snapshot, L.Current));
    }

    protected override void OnClick() => _flyout?.Toggle();
}

/// <summary>
/// Batería: glifo por carga y estado, tooltip con el porcentaje y la autonomía, clic = Configuración rápida. Sin batería la celda se
/// colapsa (la vista queda con ancho 0) y, si cambia su presencia, se pide redibujar la barra para que se vuelva a medir.
/// </summary>
internal sealed class BatteryView : GlyphStatusView
{
    private readonly Platform.Status.PowerStatusWatcher _power;
    private PowerSnapshot? _shown;
    private bool? _present;

    public BatteryView(WidgetInstance instance, WidgetContext context) : base(instance, context, PowerText.Glyph(PowerSnapshot.NoBattery))
    {
        _power = context.Services.Power;
        // Lectura de una sola vez: así el ancho ya es el correcto en la primera medida (sin batería no ocupa nada).
        Apply(_power.Current, notifyWidth: false);
        Cell.MouseEnter += (_, _) => _power.Refresh(); // la autonomía estimada cambia sin avisar
    }

    protected override void Attach()
    {
        _power.Changed -= OnChanged;
        _power.Changed += OnChanged;
        Apply(_power.Current, notifyWidth: true);
    }

    protected override void Detach() => _power.Changed -= OnChanged;

    private void OnChanged(PowerSnapshot snapshot) => Apply(snapshot, notifyWidth: true);

    private void Apply(PowerSnapshot snapshot, bool notifyWidth)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        Show(PowerText.Glyph(snapshot), PowerText.Tooltip(snapshot, L.Current));
        if (_present == snapshot.Present) return;
        _present = snapshot.Present;
        Cell.Visibility = snapshot.Present ? Visibility.Visible : Visibility.Collapsed;
        if (notifyWidth) Context.Services.RequestRender();
    }

    protected override void OnClick() => ShellLauncher.OpenUri(ShellLauncher.QuickSettingsUri);
}
