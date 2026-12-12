using System.Windows.Media;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Centro de control (T17c): celda de 32 con el glifo de ajustes rápidos (16 px) y el tooltip. El clic abre <see cref="ControlCenterPanel"/>
/// (Wi-Fi, Bluetooth, No molestar, Micrófono, volumen, brillo, multimedia, plan de energía y Configuración). La celda no escucha a ningún
/// vigilante: el panel se engancha a todos solo mientras está abierto.
/// </summary>
internal sealed class ControlCenterView : ClickableCellView
{
    private readonly FlyoutHost? _flyout; // null en el "X de Windows"

    public ControlCenterView(WidgetInstance instance, WidgetContext context)
        : base(instance, context, 32, Cells.Glyph(ControlCenterText.CatalogGlyph, 16))
    {
        _flyout = IsNativeTwin ? null : new FlyoutHost(context, Cell, new ControlCenterPanel(context.Services, () => VisualTreeHelper.GetDpi(this).DpiScaleX));
        SetTip(ControlCenterText.Tooltip(L.Current));
        Cell.MouseEnter += (_, _) => SetTip(ControlCenterText.Tooltip(L.Current)); // el idioma pudo cambiar
    }

    protected override void OnClick() => _flyout?.Toggle();
}
