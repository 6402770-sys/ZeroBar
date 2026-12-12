using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Notificaciones (T17d2): la misma celda que <see cref="NotificationsView"/> (glifo + total por WNF, acento si hay nuevas sin ver, de
/// <see cref="NotificationBellView"/>) pero el clic abre el panel propio <see cref="NotificationCenterPanel"/> con la lista de notificaciones.
/// </summary>
internal sealed class NotificationCenterView : NotificationBellView
{
    private readonly FlyoutHost _flyout;

    public NotificationCenterView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        _flyout = new FlyoutHost(context, Cell, new NotificationCenterPanel(context.Services), NotificationCenterPanel.PanelWidth);
    }

    protected override void OnClick() => _flyout.Toggle();
}
