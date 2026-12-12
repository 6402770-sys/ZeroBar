using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Bluetooth (T15b): glifo E702 (atenuado con el radio apagado o sin adaptador), tooltip con el estado y los dispositivos conectados, clic =
/// <see cref="BluetoothPanel"/>. Los datos llegan por eventos del <see cref="BluetoothWatcher"/> (radio y dispositivos emparejados), que solo
/// escucha al sistema mientras la celda está cargada.
/// </summary>
internal sealed class BluetoothView : GlyphStatusView
{
    private readonly BluetoothWatcher _bluetooth;
    private readonly FlyoutHost? _flyout; // null en el "X de Windows"
    private BluetoothSnapshot? _shown;

    public BluetoothView(WidgetInstance instance, WidgetContext context) : base(instance, context, BluetoothText.Glyph)
    {
        _bluetooth = context.Services.Bluetooth;
        _flyout = IsNativeTwin ? null : new FlyoutHost(context, Cell, new BluetoothPanel(_bluetooth));
    }

    protected override void Attach()
    {
        _bluetooth.Changed -= Apply;
        _bluetooth.Changed += Apply;
        Apply(_bluetooth.Current);
    }

    protected override void Detach() => _bluetooth.Changed -= Apply;

    private void Apply(BluetoothSnapshot snapshot)
    {
        if (snapshot.Equals(_shown)) return;
        _shown = snapshot;
        Show(BluetoothText.Glyph, BluetoothText.Tooltip(snapshot, L.Current), BluetoothText.IsDimmed(snapshot));
    }

    protected override void OnClick() => _flyout?.Toggle();
}
