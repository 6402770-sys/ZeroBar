using System.Windows.Input;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Brillo (T15b): glifo de brillo (atenuado si ninguna pantalla se puede ajustar), tooltip con el brillo de la primera pantalla, rueda =
/// ±5 % por muesca sobre todas las ajustables (las escrituras se coalescen en <see cref="BrightnessService"/>), clic = <see cref="BrightnessPanel"/>.
/// Al cargarse pide una lectura (sin polling: después, al abrir el panel y tras escribir).
/// </summary>
internal sealed class BrightnessView : GlyphStatusView
{
    private readonly BrightnessService _brightness;
    private readonly FlyoutHost _flyout;
    private BrightnessSnapshot? _shown;
    private int _wheel;

    public BrightnessView(WidgetInstance instance, WidgetContext context) : base(instance, context, BrightnessText.Glyph)
    {
        _brightness = context.Services.Brightness;
        _flyout = new FlyoutHost(context, Cell, new BrightnessPanel(_brightness));
        Cell.MouseWheel += OnWheel;
    }

    protected override void Attach()
    {
        _brightness.Changed -= Apply;
        _brightness.Changed += Apply;
        Apply(_brightness.Current);
        _brightness.Refresh();
    }

    protected override void Detach() => _brightness.Changed -= Apply;

    private void Apply(BrightnessSnapshot snapshot)
    {
        if (snapshot.Equals(_shown)) return;
        _shown = snapshot;
        Show(BrightnessText.Glyph, BrightnessText.Tooltip(snapshot, L.Current), BrightnessText.IsDimmed(snapshot));
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        _wheel += e.Delta;
        int notches = _wheel / 120;
        if (notches == 0) return;
        _wheel -= notches * 120;
        _brightness.ChangeByWheel(notches);
    }

    protected override void OnClick() => _flyout.Toggle();
}
