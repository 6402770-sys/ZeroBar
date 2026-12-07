using System.Windows.Input;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Micrófono (T15b): como el volumen pero sobre el dispositivo de captura predeterminado. Glifo de micrófono (tachado si está silenciado,
/// atenuado sin dispositivo), tooltip con el nivel, rueda = ±2 por muesca, clic = <see cref="VolumePanel"/> en modo entrada (silencio,
/// nivel, medidor de entrada, lista de micrófonos). El volumen no tiene clic medio; este tampoco.
/// </summary>
internal sealed class MicView : GlyphStatusView
{
    private readonly Platform.Status.AudioEndpointWatcher _mic;
    private readonly FlyoutHost _flyout;
    private VolumeSnapshot? _shown;
    private int _wheel;

    public MicView(WidgetInstance instance, WidgetContext context) : base(instance, context, MicText.GlyphOn)
    {
        _mic = context.Services.Mic;
        _flyout = new FlyoutHost(context, Cell, new VolumePanel(_mic, AudioPanelKind.Input));
        Cell.MouseWheel += OnWheel;
    }

    protected override void Attach()
    {
        _mic.Changed -= Apply;
        _mic.Changed += Apply;
        Apply(_mic.Current);
    }

    protected override void Detach() => _mic.Changed -= Apply;

    private void Apply(VolumeSnapshot snapshot)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        Show(MicText.Glyph(snapshot), MicText.Tooltip(snapshot, L.Current), MicText.IsDimmed(snapshot));
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        // Los touchpads mandan deltas parciales: se acumulan hasta completar una muesca (120).
        _wheel += e.Delta;
        int notches = _wheel / 120;
        if (notches == 0) return;
        _wheel -= notches * 120;
        _mic.ChangeVolume(notches);
    }

    protected override void OnClick() => _flyout.Toggle();
}
