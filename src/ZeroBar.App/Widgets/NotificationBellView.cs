using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// La celda de las notificaciones (T17d): glifo de la campana del centro de notificaciones (16 px) y, si hay, el total de notificaciones (12 px,
/// "99+" como tope); con alguna nueva sin ver el número va en el color de acento. Sin conteo disponible (WNF no responde): solo el glifo y el tooltip
/// "Abrir el centro de notificaciones". Los datos son de <see cref="NotificationCountWatcher"/>, que escucha al sistema solo mientras la vista está
/// cargada; solo se pide redibujar la barra si cambia el texto del número. Qué hace el clic lo decide cada widget: <see cref="NotificationsView"/>
/// abre el centro de Windows y <see cref="NotificationCenterView"/> el panel propio.
/// </summary>
internal abstract class NotificationBellView : ClickableCellView
{
    private readonly NotificationCountWatcher _notifications;
    private readonly TextBlock _glyph, _count;
    private NotificationSnapshot? _shown;

    protected NotificationBellView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Glyph(NotificationText.CatalogGlyph, 16), Cells.Label("", 12)) { }

    private NotificationBellView(WidgetInstance instance, WidgetContext context, TextBlock glyph, TextBlock count)
        : base(instance, context, double.NaN, Row(glyph, count))
    {
        _glyph = glyph;
        _count = count;
        _notifications = context.Services.Notifications;
        Apply(_notifications.Current, notifyWidth: false); // el primer ancho ya sale con el número
        Cell.MouseEnter += (_, _) => SetTip(NotificationText.Tooltip(_notifications.Current, L.Current));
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
}
