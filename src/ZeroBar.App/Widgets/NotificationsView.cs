using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Notificaciones (T17d): glifo de la campana del centro de notificaciones (16 px) y, si hay, el total de notificaciones (12 px, "99+" como tope);
/// con alguna nueva sin ver el número va en el color de acento. Sin conteo disponible (WNF no responde): solo el glifo y el tooltip "Abrir el centro de
/// notificaciones". El clic abre <c>ms-actioncenter:</c> (el centro de notificaciones y calendario de Windows; sin panel propio). Los datos son de
/// <see cref="NotificationCountWatcher"/>, que escucha al sistema solo mientras la vista está cargada; solo se pide redibujar la barra si cambia el texto del número.
/// </summary>
internal sealed class NotificationsView : ClickableCellView
{
    private readonly NotificationCountWatcher _notifications;
    private readonly TextBlock _glyph, _count;
    private NotificationSnapshot? _shown;
    private bool _openAtPress;

    public NotificationsView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Glyph(NotificationText.CatalogGlyph, 16), Cells.Label("", 12)) { }

    private NotificationsView(WidgetInstance instance, WidgetContext context, TextBlock glyph, TextBlock count)
        : base(instance, context, double.NaN, Row(glyph, count))
    {
        _glyph = glyph;
        _count = count;
        _notifications = context.Services.Notifications;
        Apply(_notifications.Current, notifyWidth: false); // el primer ancho ya sale con el número
        Cell.MouseEnter += (_, _) => SetTip(NotificationText.Tooltip(_notifications.Current, L.Current));
        // La barra es WS_EX_NOACTIVATE: al apretar, el centro suele seguir en primer plano. Se anota antes del clic para alternar como la barra de Windows.
        Cell.PreviewMouseLeftButtonDown += (_, _) => _openAtPress = NativeWindow.IsNotificationCenterForeground();
        Loaded += (_, _) =>
        {
            _notifications.Changed -= OnChanged;
            _notifications.Changed += OnChanged;
            Apply(_notifications.Current, notifyWidth: true);
        };
        Unloaded += (_, _) => _notifications.Changed -= OnChanged;
    }

    private static StackPanel Row(TextBlock glyph, TextBlock count)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        row.Children.Add(count);
        return row;
    }

    private void OnChanged(NotificationSnapshot snapshot) => Apply(snapshot, notifyWidth: true);

    private void Apply(NotificationSnapshot snapshot, bool notifyWidth)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        string text = NotificationText.CountText(snapshot);
        bool changed = _count.Text != text;
        if (changed)
        {
            _count.Text = text;
            _count.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _glyph.Margin = new Thickness(0, 0, text.Length == 0 ? 0 : 4, 0);
        }
        _count.SetResourceReference(TextBlock.ForegroundProperty, snapshot.HasUnseen ? BarResources.Accent : BarResources.Text);
        SetTip(NotificationText.Tooltip(snapshot, L.Current));
        if (changed && notifyWidth) Context.Services.RequestRender();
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
