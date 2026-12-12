using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Selector de ventanas (T17a): celda de 32 con el glifo de ventana (16 px). El clic abre <see cref="WindowSwitcherPanel"/> con las ventanas
/// abiertas que muestra Tareas. No lee nada por su cuenta: el panel escucha a <c>TasksModel</c> solo mientras está abierto.
/// </summary>
internal sealed class WindowSwitcherView : ClickableCellView
{
    private readonly FlyoutHost? _flyout; // null en el "X de Windows"

    public WindowSwitcherView(WidgetInstance instance, WidgetContext context)
        : base(instance, context, 32, Cells.Glyph(WindowSwitcherText.Glyph, 16))
    {
        _flyout = IsNativeTwin ? null : new FlyoutHost(context, Cell, new WindowSwitcherPanel(context.Services.Tasks));
        SetTip(Tip());
        Cell.MouseEnter += (_, _) => SetTip(Tip()); // el idioma pudo cambiar
    }

    protected override void OnClick() => _flyout?.Toggle();

    private string Tip() => IsNativeTwin ? L.T("Vista de tareas", "Task View") : WindowSwitcherText.Title(L.Current);
}
