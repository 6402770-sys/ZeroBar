using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Menú de apagado (T17a): celda de 32 con el glifo de encendido (16 px). El clic abre <see cref="PowerMenuPanel"/> (bloquear, cerrar sesión,
/// suspender, hibernar, reiniciar y apagar). La opción <c>confirm</c> (default sí) se lee al crear la vista: cambiarla reconstruye las vistas.
/// </summary>
internal sealed class PowerMenuView : ClickableCellView
{
    private readonly FlyoutHost _flyout;

    public PowerMenuView(WidgetInstance instance, WidgetContext context)
        : base(instance, context, 32, Cells.Glyph(PowerMenuText.Glyph, 16))
    {
        _flyout = new FlyoutHost(context, Cell, new PowerMenuPanel(WidgetOptions.PowerConfirm(instance)));
        SetTip(PowerMenuText.Tooltip(L.Current));
        Cell.MouseEnter += (_, _) => SetTip(PowerMenuText.Tooltip(L.Current)); // el idioma pudo cambiar
    }

    protected override void OnClick() => _flyout.Toggle();
}
