using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Notificaciones (T17d2), de <see cref="PanelWidth"/> px: encabezado "Notificaciones" con "Borrar todo" a la derecha (solo si hay y
/// Windows deja borrar), la lista en un <see cref="ThinScrollViewer"/> (hasta <see cref="ListMaxHeight"/>) y un pie con el interruptor de "No molestar"
/// y el enlace al centro de Windows. La lista agrupa por app (<see cref="NotificationListText.Group"/>): encabezado con el logo de 16 px, el nombre y
/// "Borrar" de esa app, y debajo una tarjeta por notificación (título en seminegrita de una línea, cuerpo gris de hasta 3 líneas, hora de 11 y una
/// × arriba a la derecha que aparece con el mouse encima). Clic en la tarjeta: abre la app y quita la notificación
/// (<see cref="NotificationListSource.Activate"/>) y cierra el panel.
/// <para>
/// Estados (<see cref="PanelState"/>): vacío "No hay notificaciones nuevas"; sin permiso (candado, texto y "Abrir privacidad" →
/// <c>ms-settings:privacy-notifications</c>); no disponible (mensaje y enlace al centro de Windows). "No molestar" reutiliza
/// <see cref="DoNotDisturbView.ClickAsync"/> y el <see cref="DoNotDisturbWatcher"/>, como el Centro de control.
/// </para>
/// <para>
/// Datos: al abrir se consulta el permiso (<see cref="NotificationListSource.EnsureAccessAsync"/>, que lo pide una sola vez) y se lee la lista; mientras
/// está abierto se relee cada vez que <see cref="NotificationCountWatcher"/> avisa un cambio (WNF; el evento de la API de lista no anda sin
/// identidad). Sin timers. Cada lectura sube <c>_seq</c>: las que llegan tarde (otra lectura más nueva o el panel se cerró) se ignoran. Al cerrarse se
/// suelta el contenido (títulos y cuerpos no quedan en memoria con el panel cerrado). Borrar es optimista: la tarjeta se va al instante y, si Windows
/// no deja borrar, se vuelve a leer la lista y se esconden los controles de borrar.
/// </para>
/// </summary>
internal sealed class NotificationCenterPanel : FlyoutContent
{
    public const double PanelWidth = 360;

    private const double ListMaxHeight = 420, RowHeight = 56, LogoSize = 16, BodyLineHeight = 16;

    private enum PanelState { Loading, List, Empty, Denied, Unavailable }

    private readonly WidgetServices _s;
    private readonly NotificationListSource _source;
    private readonly Border _body = new() { MinHeight = 48 };
    private readonly StackPanel _list = new();
    private readonly ToggleSwitch _dnd = new();
    private Border _clearAll = null!;
    private ThinScrollViewer _scroll = null!;
    private FlyoutHost? _host;
    private IReadOnlyList<NotificationItem> _items = [];
    private PanelState _state = PanelState.Loading;
    private bool _open, _subscribed, _dndBusy;
    private int _seq;

    public NotificationCenterPanel(WidgetServices services)
    {
        _s = services;
        _source = services.NotificationList;
    }

    // ---- Armado ----

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();

        // Encabezado (32): título y "Borrar todo".
        var header = new Grid { Height = 32 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock title = Cells.Label(NotificationListText.Title(L.Current), 13);
        title.FontWeight = FontWeights.SemiBold;
        _clearAll = Link(NotificationListText.ClearAll(L.Current), ClearAll);
        _clearAll.Visibility = Visibility.Collapsed;
        Grid.SetColumn(_clearAll, 1);
        header.Children.Add(title);
        header.Children.Add(_clearAll);
        root.Children.Add(header);

        _scroll = new ThinScrollViewer(RowHeight, ListMaxHeight) { Content = _list };
        root.Children.Add(_body);

        // Pie: "No molestar" con su interruptor y el enlace al centro de Windows.
        var separator = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 4), SnapsToDevicePixels = true };
        separator.SetResourceReference(Border.BackgroundProperty, BarResources.Separator);
        root.Children.Add(separator);
        var dndRow = new Grid { Height = 32, Margin = new Thickness(8, 0, 8, 0) };
        dndRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dndRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _dnd.VerticalAlignment = VerticalAlignment.Center;
        _dnd.Clicked += OnDndClick;
        Grid.SetColumn(_dnd, 1);
        dndRow.Children.Add(Cells.Label(NotificationListText.DoNotDisturb(L.Current), 13));
        dndRow.Children.Add(_dnd);
        root.Children.Add(dndRow);
        root.Children.Add(host.CreateFooter(NotificationListText.WindowsCenter(L.Current), ShellLauncher.NotificationCenterUri));
        return root;
    }

    // ---- Apertura y cierre ----

    public override void OnOpening()
    {
        _open = true;
        _dndBusy = false;
        if (!_subscribed)
        {
            _subscribed = true;
            _s.Notifications.Changed += OnCountChanged;
            _s.DoNotDisturb.Changed += OnDnd;
        }
        _dnd.Refresh(); // el acento pudo cambiar con el tema
        OnDnd(_s.DoNotDisturb.Current);

        _items = [];
        _state = PanelState.Loading;
        Render();
        _ = LoadAsync(ensureAccess: true);
    }

    public override void OnClosed()
    {
        _open = false;
        _seq++; // lo que llegue ahora se ignora
        _dndBusy = false;
        if (_subscribed)
        {
            _subscribed = false;
            _s.Notifications.Changed -= OnCountChanged;
            _s.DoNotDisturb.Changed -= OnDnd;
        }
        _items = [];
        _list.Children.Clear();
        _body.Child = null;
    }

    // WNF avisó un cambio (alta, baja o abrir el centro de Windows): se relee, solo si hay permiso.
    private void OnCountChanged(NotificationSnapshot snapshot)
    {
        if (_open && _source.Access == NotificationAccess.Allowed) _ = LoadAsync(ensureAccess: false);
    }

    // ---- Lectura ----

    private async Task LoadAsync(bool ensureAccess)
    {
        int seq = ++_seq;
        try
        {
            NotificationAccess access = ensureAccess ? await _source.EnsureAccessAsync() : _source.Access;
            if (seq != _seq) return;
            if (access != NotificationAccess.Allowed)
            {
                Show(access == NotificationAccess.Denied ? PanelState.Denied : PanelState.Unavailable);
                return;
            }

            IReadOnlyList<NotificationItem>? items = await _source.ReadAsync();
            if (seq != _seq) return;
            if (items is null)
            {
                Show(_source.Access == NotificationAccess.Denied ? PanelState.Denied : PanelState.Unavailable);
                return;
            }
            _items = items;
            Show(items.Count == 0 ? PanelState.Empty : PanelState.List);
        }
        catch (Exception ex)
        {
            Log.Warn("panel de notificaciones: falló la lectura", ex);
            if (seq == _seq) Show(PanelState.Unavailable);
        }
    }

    private void Show(PanelState state)
    {
        _state = state;
        Render();
    }

    // ---- Dibujo ----

    private void Render()
    {
        Lang lang = L.Current;
        _clearAll.Visibility = _state == PanelState.List && _source.CanRemove ? Visibility.Visible : Visibility.Collapsed;
        switch (_state)
        {
            case PanelState.List:
                BuildList(lang);
                _body.Child = _scroll;
                break;
            case PanelState.Empty:
                _list.Children.Clear();
                _body.Child = Message(NotificationListText.Empty(lang));
                break;
            case PanelState.Denied:
                _list.Children.Clear();
                _body.Child = Denied(lang);
                break;
            case PanelState.Unavailable:
                _list.Children.Clear();
                _body.Child = Unavailable(lang);
                break;
            default:
                _list.Children.Clear();
                _body.Child = null;
                break;
        }
    }

    private void BuildList(Lang lang)
    {
        _list.Children.Clear();
        DateTimeOffset now = DateTimeOffset.Now;
        bool first = true;
        foreach (NotificationGroup group in NotificationListText.Group(_items))
        {
            _list.Children.Add(GroupHeader(group, lang, first));
            first = false;
            foreach (NotificationItem item in group.Items) _list.Children.Add(Card(item, lang, now));
        }
    }

    private UIElement GroupHeader(NotificationGroup group, Lang lang, bool first)
    {
        var grid = new Grid { Height = 28, Margin = new Thickness(0, first ? 0 : 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        UIElement logo;
        if (_source.LogoFor(group.AppId) is { } source)
        {
            var image = new Image { Source = source, Width = LogoSize, Height = LogoSize, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            logo = image;
        }
        else
        {
            TextBlock glyph = Cells.Glyph(NotificationListText.AppGlyph, 14);
            glyph.Width = LogoSize;
            glyph.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            logo = glyph;
        }
        ((FrameworkElement)logo).Margin = new Thickness(4, 0, 8, 0);
        ((FrameworkElement)logo).VerticalAlignment = VerticalAlignment.Center;

        TextBlock name = Cells.Label(NotificationListText.AppLabel(group, lang), 12);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        Grid.SetColumn(name, 1);

        grid.Children.Add(logo);
        grid.Children.Add(name);
        if (_source.CanRemove)
        {
            Border clear = Link(NotificationListText.ClearApp(lang), () => ClearGroup(group));
            Grid.SetColumn(clear, 2);
            grid.Children.Add(clear);
        }
        return grid;
    }

    private UIElement Card(NotificationItem item, Lang lang, DateTimeOffset now)
    {
        TextBlock title = Cells.Label(NotificationListText.DisplayTitle(item), 13);
        title.FontWeight = FontWeights.SemiBold;
        title.TextTrimming = TextTrimming.CharacterEllipsis;

        var texts = new StackPanel { Margin = new Thickness(10, 7, 4, 7) };
        texts.Children.Add(title);
        string body = NotificationListText.DisplayBody(item);
        if (body.Length > 0)
        {
            TextBlock text = Cells.Label(body, 12);
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            // WPF no tiene MaxLines: con altura de línea fija, 3 líneas de alto cortan con puntos suspensivos al final de la tercera.
            text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            text.LineHeight = BodyLineHeight;
            text.MaxHeight = 3 * BodyLineHeight;
            text.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            texts.Children.Add(text);
        }
        TextBlock time = Cells.Label(NotificationListText.RelativeTime(item.Time, now, lang), 11);
        time.Margin = new Thickness(0, 2, 0, 0);
        time.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        texts.Children.Add(time);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(texts);

        Border? dismiss = null;
        if (_source.CanRemove)
        {
            dismiss = FlyoutHost.CreateGlyphButton(NotificationListText.DismissGlyph, NotificationListText.Dismiss(lang), () => RemoveOne(item));
            dismiss.VerticalAlignment = VerticalAlignment.Top;
            dismiss.Margin = new Thickness(0, 4, 4, 0);
            dismiss.Visibility = Visibility.Hidden; // aparece con el mouse sobre la tarjeta
            Grid.SetColumn(dismiss, 1);
            grid.Children.Add(dismiss);
        }

        Border card = Cells.Cell(double.NaN, double.NaN, grid, PressStyle.Row);
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Margin = new Thickness(0, 0, 0, 4);
        card.BorderThickness = new Thickness(1);
        card.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        card.Cursor = System.Windows.Input.Cursors.Hand;
        if (dismiss is not null)
        {
            card.MouseEnter += (_, _) => dismiss.Visibility = Visibility.Visible;
            card.MouseLeave += (_, _) => dismiss.Visibility = Visibility.Hidden;
        }
        if (_source.CanRemove) AttachSwipe(card, () => Activate(item), () => RemoveOne(item));
        else Cells.OnClick(card, () => Activate(item));
        return card;
    }

    // Fracción del ancho de la tarjeta que hay que arrastrarla a la derecha para descartarla al soltar.
    private const double SwipeDismissFraction = 0.4;
    private static readonly Duration SwipeDuration = new(TimeSpan.FromMilliseconds(150));

    /// <summary>
    /// Clic = <paramref name="click"/>. Arrastrar a la derecha mueve la tarjeta (se va desvaneciendo); soltada más allá de
    /// <see cref="SwipeDismissFraction"/> de su ancho sale de la vista y se descarta (<paramref name="dismiss"/>), si no vuelve a su lugar.
    /// Hacia la izquierda no se mueve. El mouse queda capturado por la tarjeta mientras se arrastra.
    /// </summary>
    private static void AttachSwipe(Border card, Action click, Action dismiss)
    {
        var shift = new TranslateTransform();
        card.RenderTransform = shift;
        bool pressed = false, dragging = false, done = false;
        double startX = 0;

        void Animate(double toX, double toOpacity, Action? then)
        {
            if (!Motion.Enabled)
            {
                shift.X = toX;
                card.Opacity = toOpacity;
                then?.Invoke();
                return;
            }
            var move = new System.Windows.Media.Animation.DoubleAnimation(toX, SwipeDuration) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
            move.Completed += (_, _) =>
            {
                shift.X = toX;
                then?.Invoke();
            };
            var fade = new System.Windows.Media.Animation.DoubleAnimation(toOpacity, SwipeDuration) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
            fade.Completed += (_, _) => card.Opacity = toOpacity;
            shift.BeginAnimation(TranslateTransform.XProperty, move);
            card.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        void Reset()
        {
            pressed = false;
            if (!dragging) return;
            dragging = false;
            Animate(0, 1, null);
        }

        card.MouseLeftButtonDown += (_, e) =>
        {
            if (done) return;
            pressed = true;
            dragging = false;
            startX = e.GetPosition(null).X;
            card.CaptureMouse();
            e.Handled = true;
        };
        card.MouseMove += (_, e) =>
        {
            if (!pressed || done) return;
            double dx = e.GetPosition(null).X - startX;
            if (!dragging && Math.Abs(dx) < SystemParameters.MinimumHorizontalDragDistance) return;
            dragging = true;
            double offset = Math.Max(0, dx);
            double width = Math.Max(1, card.ActualWidth);
            shift.X = offset;
            card.Opacity = 1 - 0.7 * Math.Min(1, offset / width);
        };
        card.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed || done) return;
            e.Handled = true;
            bool wasDragging = dragging;
            double offset = shift.X, width = Math.Max(1, card.ActualWidth);
            pressed = false;
            dragging = false;
            card.ReleaseMouseCapture();
            if (!wasDragging)
            {
                if (new Rect(card.RenderSize).Contains(e.GetPosition(card))) click();
                return;
            }
            if (offset >= width * SwipeDismissFraction)
            {
                done = true;
                Animate(width, 0, dismiss);
            }
            else Animate(0, 1, null);
        };
        card.LostMouseCapture += (_, _) => { if (!done) Reset(); };
    }

    private static UIElement Message(string text)
    {
        TextBlock label = Cells.Label(text, 13);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        label.TextWrapping = TextWrapping.Wrap;
        label.TextAlignment = TextAlignment.Center;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border { MinHeight = 48, Padding = new Thickness(8, 0, 8, 0), Child = label };
    }

    private UIElement Denied(Lang lang)
    {
        TextBlock lockGlyph = Cells.Glyph(NotificationListText.LockGlyph, 24);
        lockGlyph.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        lockGlyph.Margin = new Thickness(0, 8, 0, 8);
        Border button = FlyoutHost.CreateTextButton(NotificationListText.OpenPrivacy(lang), () =>
        {
            _host?.Close();
            ShellLauncher.OpenUri(NotificationListText.PrivacyUri);
        }, primary: true);
        button.HorizontalAlignment = HorizontalAlignment.Center;
        button.Margin = new Thickness(0, 12, 0, 8);

        var stack = new StackPanel();
        stack.Children.Add(lockGlyph);
        stack.Children.Add(Message(NotificationListText.DeniedMessage(lang)));
        stack.Children.Add(button);
        return stack;
    }

    private UIElement Unavailable(Lang lang)
    {
        Border button = FlyoutHost.CreateTextButton(NotificationListText.OpenWindowsCenter(lang), () =>
        {
            _host?.Close();
            ShellLauncher.OpenUri(ShellLauncher.NotificationCenterUri);
        });
        button.HorizontalAlignment = HorizontalAlignment.Center;
        button.Margin = new Thickness(0, 8, 0, 8);

        var stack = new StackPanel();
        stack.Children.Add(Message(NotificationListText.UnavailableMessage(lang)));
        stack.Children.Add(button);
        return stack;
    }

    /// <summary>Enlace de texto de 12 (alto 24, hover de fila) para "Borrar todo" y "Borrar".</summary>
    private static Border Link(string text, Action onClick)
    {
        TextBlock label = Cells.Label(text, 12);
        label.Margin = new Thickness(8, 0, 8, 0);
        Border link = Cells.Cell(double.NaN, 24, label, PressStyle.Row);
        link.HorizontalAlignment = HorizontalAlignment.Right;
        link.Cursor = System.Windows.Input.Cursors.Hand;
        Cells.OnClick(link, onClick);
        return link;
    }

    // ---- Acciones ----

    private void Activate(NotificationItem item)
    {
        _host?.Close();
        _source.Activate(item); // abre la app y quita la notificación
    }

    private void RemoveOne(NotificationItem item)
    {
        _seq++; // una lectura en vuelo traería de vuelta lo que se acaba de sacar
        _items = [.. _items.Where(i => i.Id != item.Id)];
        Show(_items.Count == 0 ? PanelState.Empty : PanelState.List);
        _ = FinishRemoveAsync(_source.RemoveAsync(item.Id));
    }

    private void ClearGroup(NotificationGroup group)
    {
        _seq++;
        HashSet<uint> ids = [.. group.Items.Select(i => i.Id)];
        _items = [.. _items.Where(i => !ids.Contains(i.Id))];
        Show(_items.Count == 0 ? PanelState.Empty : PanelState.List);
        _ = FinishRemoveAsync(_source.RemoveManyAsync(ids));
    }

    private void ClearAll()
    {
        _seq++;
        _items = [];
        Show(PanelState.Empty);
        _ = FinishRemoveAsync(_source.ClearAllAsync());
    }

    // Si Windows no dejó borrar, lo que se sacó de la vista sigue en el centro: se vuelve a leer y se esconden los controles de borrar.
    private async Task FinishRemoveAsync(Task<bool> removal)
    {
        try
        {
            if (!await removal && _open) await LoadAsync(ensureAccess: false);
        }
        catch (Exception ex)
        {
            Log.Warn("panel de notificaciones: falló al borrar", ex);
        }
    }

    // ---- No molestar ----

    private void OnDnd(DoNotDisturbState state) => _dnd.IsOn = state.IsOn;

    private void OnDndClick()
    {
        if (_dndBusy) return;
        _ = DndClickAsync();
    }

    private async Task DndClickAsync()
    {
        _dndBusy = true;
        try
        {
            await DoNotDisturbView.ClickAsync(_s.DoNotDisturb);
        }
        finally
        {
            _dndBusy = false;
            if (_open) OnDnd(_s.DoNotDisturb.Current);
        }
    }
}
