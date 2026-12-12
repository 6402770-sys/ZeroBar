using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Settings;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Notificaciones de Windows (T17d): la celda de <see cref="NotificationBellView"/> (glifo + total, acento si hay nuevas sin ver) cuyo clic abre
/// <c>ms-actioncenter:</c> (el centro de notificaciones y calendario de Windows; sin panel propio, para eso está <see cref="NotificationCenterView"/>).
/// </summary>
internal sealed class NotificationsView : NotificationBellView
{
    private bool _openAtPress;

    public NotificationsView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        // La barra es WS_EX_NOACTIVATE: al apretar, el centro suele seguir en primer plano. Se anota antes del clic para alternar como la barra de Windows.
        Cell.PreviewMouseLeftButtonDown += (_, _) => _openAtPress = NativeWindow.IsNotificationCenterForeground();
    }

    /// <summary>
    /// Alterna el centro de notificaciones como la barra de Windows: si estaba en primer plano al apretar (la barra es WS_EX_NOACTIVATE, así que
    /// sigue estándolo), lo cierra con Win+N (<see cref="NativeWindow.SendWinN"/>: no se cierra de ninguna otra forma); si no, lo abre con
    /// <c>ms-actioncenter:</c>.
    /// </summary>
    protected override void OnClick()
    {
        bool wasOpen = _openAtPress;
        _openAtPress = false;
        if (wasOpen && NativeWindow.IsNotificationCenterForeground())
        {
            if (!NativeWindow.SendWinN()) Log.Warn("notificaciones: SendInput no mandó Win+N; el centro queda abierto");
            return;
        }
        ShellLauncher.OpenUri(ShellLauncher.NotificationCenterUri);
    }
}
