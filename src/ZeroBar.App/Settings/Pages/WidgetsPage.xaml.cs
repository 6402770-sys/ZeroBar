using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroBar.App.Settings.Pages;

/// <summary>
/// Widgets: tres columnas (Izquierda / Centro / Derecha) con una ficha por widget (<see cref="WidgetCard"/>), los ajustes del widget
/// elegido y el catálogo para agregar. Todo cambio va por <see cref="SettingsContext.Update"/> sobre <see cref="ZoneLayout"/> (puro y
/// testeado); la barra reconstruye solo las zonas cuyo contenido o ajustes cambiaron.
/// <para>
/// <b>Arrastrar y soltar</b> con el DragDrop de WPF: el clic izquierdo sobre una ficha (no sobre la ×) arma un candidato; al moverse
/// más que el umbral del sistema empieza <see cref="DragDrop.DoDragDrop"/> con el id del widget. Cada columna es destino: calcula el hueco
/// de inserción por las posiciones de las fichas, dibuja una línea de acento de 2 px (superpuesta, sin mover nada) y rechaza (cursor de
/// prohibido) soltar un tipo no repetible en una zona donde ya está. Al soltar, <see cref="ZoneLayout.MoveToSlot"/> y se redibuja la página
/// (diferido: no se destruye el origen del arrastre dentro de su propio drop). Sin arrastre, el clic elige la ficha. El teclado también
/// mueve: Enter/Espacio elige, Supr quita, Alt + flechas mueve.
/// </para>
/// <para>
/// El <b>catálogo</b> también es origen (T15e): un botón del catálogo agrega con el clic (al final de la columna elegida) y, si se lo
/// arrastra, se suelta en cualquier columna en el hueco marcado (<see cref="ZoneLayout.Add"/> con índice), con las mismas reglas de tipos
/// no repetibles. El widget nuevo queda elegido.
/// </para>
/// </summary>
public partial class WidgetsPage : Page
{
    internal const string DragFormat = "ZeroBar.WidgetId";

    private static readonly BarZone[] AllZones = [BarZone.Left, BarZone.Center, BarZone.Right];

    private readonly Dictionary<BarZone, Column> _columns = [];
    private string? _selectedId;
    private WidgetCard? _pressed;
    private Point _pressPoint;
    /// <summary>El arrastre en curso: una ficha (Id y zona de origen) o un tipo del catálogo (Id y From null).</summary>
    private (string? Id, string Type, BarZone? From)? _drag;
    private (string Type, ButtonBase Button)? _catalogPress;
    /// <summary>Los recuadros de grupo de la página (uno por ficha de grupo, debajo de ella), para los indicadores y las fichas de adentro.</summary>
    private readonly List<GroupContainer> _groupBoxes = [];

    public SettingsContext Ctx { get; }

    public WidgetsPage(SettingsContext ctx)
    {
        Ctx = ctx;
        InitializeComponent();
        BuildColumns();
        Refresh();
        FocusRequested();
        Loaded += (_, _) =>
        {
            Ctx.FocusWidgetRequested -= FocusRequested;
            Ctx.FocusWidgetRequested += FocusRequested;
            FocusRequested(); // un pedido que llegó entre que se creó la página y se cargó
        };
        Unloaded += (_, _) => Ctx.FocusWidgetRequested -= FocusRequested;
    }

    /// <summary>Un widget sin configurar pidió que lo eligieran (clic en la barra): se elige su ficha, se muestran sus ajustes y se lleva a la vista.</summary>
    private void FocusRequested()
    {
        if (Ctx.TakeFocusWidget() is not { } id || Find(Ctx.Current.Zones, id) is null) return;
        SelectWidget(id);
        if (Cards().FirstOrDefault(c => c.WidgetId == id) is { } card)
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => card.BringIntoView());
    }

    // ---- Columnas ----

    private sealed class Column
    {
        public required BarZone Zone { get; init; }
        public required Grid Root { get; init; }
        public required StackPanel Cards { get; init; }
        public required Grid Body { get; init; }
        public required Grid EmptyBox { get; init; }
        public required System.Windows.Controls.Border Indicator { get; init; }
    }

    private static string ZoneName(BarZone zone) => zone switch
    {
        BarZone.Left => L.T("Izquierda", "Left"),
        BarZone.Right => L.T("Derecha", "Right"),
        _ => L.T("Centro", "Center"),
    };

    private void BuildColumns()
    {
        for (int i = 0; i < AllZones.Length; i++)
        {
            BarZone zone = AllZones[i];
            Columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var header = new TextBlock { Text = ZoneName(zone), FontSize = 12, Margin = new Thickness(2, 0, 0, 6) };
            header.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");

            var cards = new StackPanel();

            // Zona vacía: borde punteado con el texto. Nunca captura el mouse (el destino es la columna entera).
            var dashed = new Rectangle { RadiusX = 6, RadiusY = 6, StrokeThickness = 1, StrokeDashArray = [4, 4], Fill = System.Windows.Media.Brushes.Transparent };
            dashed.SetResourceReference(Shape.StrokeProperty, "ControlStrokeColorDefaultBrush");
            var hint = new TextBlock
            {
                Text = L.T("Soltá widgets acá", "Drop widgets here"),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0),
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            var empty = new Grid { Height = 56, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            empty.Children.Add(dashed);
            empty.Children.Add(hint);

            // Indicador de inserción: línea de 2 px de acento, superpuesta (no cambia el layout de las fichas).
            var indicator = new System.Windows.Controls.Border
            {
                Height = 2,
                CornerRadius = new CornerRadius(1),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            indicator.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "AccentFillColorDefaultBrush");

            var body = new Grid { MinHeight = 56 };
            body.Children.Add(cards);
            body.Children.Add(empty);
            body.Children.Add(indicator);

            var stack = new StackPanel();
            stack.Children.Add(header);
            stack.Children.Add(body);

            // Fondo transparente: así toda la columna (también el hueco bajo la última ficha) recibe el soltar.
            var root = new Grid { AllowDrop = true, Background = System.Windows.Media.Brushes.Transparent, Margin = new Thickness(i == 0 ? 0 : 6, 0, i == AllZones.Length - 1 ? 0 : 6, 0) };
            root.Children.Add(stack);
            Grid.SetColumn(root, i);
            Columns.Children.Add(root);

            var column = new Column { Zone = zone, Root = root, Cards = cards, Body = body, EmptyBox = empty, Indicator = indicator };
            _columns[zone] = column;
            root.DragEnter += (_, e) => OnDragOver(column, e);
            root.DragOver += (_, e) => OnDragOver(column, e);
            root.DragLeave += (_, _) => column.Indicator.Visibility = Visibility.Collapsed;
            root.Drop += (_, e) => OnDrop(column, e);
        }
    }

    // ---- Redibujar la página desde el modelo ----

    private void Refresh()
    {
        ZoneSettings zones = Ctx.Current.Zones;
        if (_selectedId is not null && Find(zones, _selectedId) is null) _selectedId = null;

        _groupBoxes.Clear();
        foreach (var zone in AllZones)
        {
            Column column = _columns[zone];
            column.Cards.Children.Clear();
            column.Indicator.Visibility = Visibility.Collapsed;
            foreach (var widget in zones[zone])
            {
                column.Cards.Children.Add(CreateCard(widget, zone, null));
                if (widget.Type != WidgetTypes.Group) continue;

                // El grupo: su ficha y, debajo, el recuadro con las fichas de sus widgets (o el texto de vacío).
                var box = new GroupContainer(widget.Id, L.T("Arrastrá widgets acá", "Drag widgets here"));
                foreach (var child in widget.Children ?? []) box.Cards.Children.Add(CreateCard(child, zone, widget.Id));
                box.SetEmpty((widget.Children?.Count ?? 0) == 0);
                box.DragEnter += (_, e) => OnGroupDragOver(box, e);
                box.DragOver += (_, e) => OnGroupDragOver(box, e);
                box.DragLeave += (_, e) => { e.Handled = true; box.Indicator.Visibility = Visibility.Collapsed; };
                box.Drop += (_, e) => OnGroupDrop(box, e);
                _groupBoxes.Add(box);
                column.Cards.Children.Add(box);
            }
            column.EmptyBox.Visibility = zones[zone].Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        BuildSettings();
        BuildCatalog();
    }

    private WidgetCard CreateCard(WidgetInstance widget, BarZone zone, string? groupId)
    {
        bool isGroup = widget.Type == WidgetTypes.Group;
        string name = WidgetCatalog.Name(widget.Type);
        var card = new WidgetCard(widget.Id, widget.Type, zone, isGroup ? $"{name} · {widget.Children?.Count ?? 0}" : name, WidgetCatalog.Glyph(widget.Type),
            isGroup ? L.T("Quitar el grupo (sus widgets quedan en la zona)", "Remove the group (its widgets stay in the zone)") : L.T("Quitar de la barra", "Remove from the bar"),
            groupId);
        card.SetSelected(widget.Id == _selectedId);
        card.PreviewMouseLeftButtonDown += Card_PreviewMouseLeftButtonDown;
        card.PreviewMouseMove += Card_PreviewMouseMove;
        card.MouseLeftButtonUp += Card_MouseLeftButtonUp;
        card.KeyDown += Card_KeyDown;
        card.RemoveButton.Click += (_, _) => RemoveWidget(widget.Id);
        return card;
    }

    // También busca dentro de los grupos.
    private static (WidgetInstance Widget, BarZone Zone)? Find(ZoneSettings zones, string id)
    {
        foreach (var zone in AllZones)
            foreach (var w in ZoneLayout.Flatten(zones[zone]))
                if (w.Id == id) return (w, zone);
        return null;
    }

    // Todas las fichas, también las de adentro de los grupos.
    private IEnumerable<WidgetCard> Cards() =>
        _columns.Values.SelectMany(c => c.Cards.Children.OfType<WidgetCard>()).Concat(_groupBoxes.SelectMany(b => b.Cards.Children.OfType<WidgetCard>()));

    /// <summary>La rueda durante un arrastre (<see cref="DragWheelHook"/>): scrollea la página como lo haría WPF (WheelScrollLines × 16 px por muesca).</summary>
    private void ScrollOnWheel(int delta)
    {
        DependencyObject? node = this;
        while ((node = System.Windows.Media.VisualTreeHelper.GetParent(node)) is not null and not ScrollViewer) { }
        if (node is ScrollViewer scroller)
            scroller.ScrollToVerticalOffset(scroller.VerticalOffset - delta / 120.0 * SystemParameters.WheelScrollLines * 16);
    }

    // ---- Elegir, quitar, mover ----

    private void SelectWidget(string id)
    {
        _selectedId = id;
        foreach (var card in Cards()) card.SetSelected(card.WidgetId == id);
        BuildSettings();
    }

    private void RemoveWidget(string id)
    {
        Ctx.Update(s => s with { Zones = ZoneLayout.Remove(s.Zones, id) });
        if (_selectedId == id) _selectedId = null;
        Refresh();
    }

    private void MoveWidget(string id, BarZone zone, int slot, bool keepFocus)
    {
        Ctx.Update(s => s with { Zones = ZoneLayout.MoveToSlot(s.Zones, id, zone, slot) });
        Refresh();
        if (keepFocus) Cards().FirstOrDefault(c => c.WidgetId == id)?.Focus();
    }

    // ---- Mouse: clic para elegir, arrastre para mover ----

    private void Card_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var card = (WidgetCard)sender;
        _pressed = card.IsOnRemove(e.OriginalSource) ? null : card;
        _pressPoint = e.GetPosition(this);
        if (_pressed is not null) card.Focus();
    }

    private void Card_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } card || !ReferenceEquals(card, sender)) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _pressed = null;
            return;
        }
        Vector moved = e.GetPosition(this) - _pressPoint;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _pressed = null;
        _drag = (card.WidgetId, card.WidgetType, card.Zone);
        card.Opacity = 0.5;
        using var wheel = DragWheelHook.Start(ScrollOnWheel); // el bucle de arrastre descarta la rueda: sin esto no se puede scrollear arrastrando
        try { DragDrop.DoDragDrop(card, new DataObject(DragFormat, card.WidgetId), DragDropEffects.Move); }
        finally
        {
            _drag = null;
            card.Opacity = 1;
            HideIndicators();
        }
    }

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressed is not { } card || !ReferenceEquals(card, sender)) return;
        _pressed = null;
        SelectWidget(card.WidgetId);
    }

    // ---- Destino del arrastre ----

    // Un grupo lleva sus hijos: todos los tipos de adentro tienen que poder ir a la zona destino.
    private bool CanDropIn(BarZone zone)
    {
        if (_drag is not { } d) return false;
        if (d.From == zone) return true;
        ZoneSettings zones = Ctx.Current.Zones;
        if (d.Id is { } id && Find(zones, id) is { } found)
            return ZoneLayout.Flatten([found.Widget]).All(w => ZoneLayout.CanAdd(zones, zone, w.Type));
        return ZoneLayout.CanAdd(zones, zone, d.Type);
    }

    // Dentro de un grupo no entran tasks ni otro grupo; un tipo no repetible, solo si la zona del grupo no lo tiene (salvo que ya venga de ella).
    private bool CanDropInGroup(string groupId)
    {
        if (_drag is not { } d || d.Type is WidgetTypes.Group or WidgetTypes.Tasks) return false;
        if (Find(Ctx.Current.Zones, groupId) is not { } group || group.Widget.Type != WidgetTypes.Group) return false;
        return d.From == group.Zone || ZoneLayout.CanAddToGroup(Ctx.Current.Zones, groupId, d.Type);
    }

    private void OnGroupDragOver(GroupContainer box, DragEventArgs e)
    {
        e.Handled = true; // no sube a la columna: dentro del recuadro manda el grupo
        HideIndicators();
        if (!e.Data.GetDataPresent(DragFormat) || !CanDropInGroup(box.GroupId))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        e.Effects = _drag is { Id: null } ? DragDropEffects.Copy : DragDropEffects.Move;
        ShowGroupIndicator(box, SlotAt(box.Cards, e.GetPosition(box.Cards)));
    }

    private void OnGroupDrop(GroupContainer box, DragEventArgs e)
    {
        e.Handled = true;
        HideIndicators();
        if (!e.Data.GetDataPresent(DragFormat) || !CanDropInGroup(box.GroupId) || _drag is not { } d) return;
        int slot = SlotAt(box.Cards, e.GetPosition(box.Cards));
        string groupId = box.GroupId;
        if (d.Id is { } id) Ctx.Update(s => s with { Zones = ZoneLayout.MoveIntoGroupToSlot(s.Zones, id, groupId, slot) });
        else
        {
            // Del catálogo: el id nuevo es el que no estaba antes entre los hijos del grupo.
            HashSet<string> before = Find(Ctx.Current.Zones, groupId) is { } g ? [.. g.Widget.Children.Select(w => w.Id)] : [];
            Ctx.Update(s => s with { Zones = ZoneLayout.AddToGroup(s.Zones, groupId, d.Type, slot) });
            if (Find(Ctx.Current.Zones, groupId) is { } after && after.Widget.Children.FirstOrDefault(w => !before.Contains(w.Id)) is { } added)
                _selectedId = added.Id;
        }
        Dispatcher.BeginInvoke(new Action(Refresh), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnDragOver(Column column, DragEventArgs e)
    {
        e.Handled = true;
        if (!e.Data.GetDataPresent(DragFormat) || !CanDropIn(column.Zone))
        {
            e.Effects = DragDropEffects.None;
            HideIndicators();
            return;
        }
        e.Effects = _drag is { Id: null } ? DragDropEffects.Copy : DragDropEffects.Move;
        ShowIndicator(column, SlotAt(column.Cards, e.GetPosition(column.Cards)));
    }

    private void OnDrop(Column column, DragEventArgs e)
    {
        e.Handled = true;
        HideIndicators();
        if (!e.Data.GetDataPresent(DragFormat) || !CanDropIn(column.Zone) || _drag is not { } d) return;
        int slot = SlotAt(column.Cards, e.GetPosition(column.Cards));
        if (d.Id is { } id) Ctx.Update(s => s with { Zones = ZoneLayout.MoveToSlot(s.Zones, id, column.Zone, slot) });
        else
        {
            // Del catálogo: se agrega en el hueco y queda elegido (el id nuevo es el que no estaba antes en la columna).
            HashSet<string> before = [.. Ctx.Current.Zones[column.Zone].Select(w => w.Id)];
            Ctx.Update(s => s with { Zones = ZoneLayout.Add(s.Zones, column.Zone, d.Type, slot) });
            if (Ctx.Current.Zones[column.Zone].FirstOrDefault(w => !before.Contains(w.Id)) is { } added) _selectedId = added.Id;
        }
        // Redibujar después: el origen del arrastre sigue en la pila de DoDragDrop y no se lo destruye acá adentro.
        Dispatcher.BeginInvoke(new Action(Refresh), System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>
    /// Hueco de inserción (0..n) según la altura del mouse respecto del centro de cada ficha de <paramref name="cards"/> (la columna o un grupo).
    /// En una columna solo cuentan las fichas de la zona (los recuadros de grupo no son fichas).
    /// </summary>
    private static int SlotAt(Panel cards, Point inCards)
    {
        int slot = 0;
        foreach (WidgetCard card in cards.Children.OfType<WidgetCard>())
        {
            double center = card.TranslatePoint(new Point(0, card.ActualHeight / 2), cards).Y;
            if (inCards.Y < center) break;
            slot++;
        }
        return slot;
    }

    private void ShowIndicator(Column column, int slot)
    {
        foreach (var other in _columns.Values.Where(c => c != column)) other.Indicator.Visibility = Visibility.Collapsed;
        var cards = column.Cards.Children.OfType<WidgetCard>().ToList();
        double y;
        if (cards.Count == 0) y = 0;
        else if (slot < cards.Count) y = cards[slot].TranslatePoint(new Point(0, 0), column.Body).Y - 3;
        else
        {
            // Al final: debajo del último elemento de la columna (si es un grupo, debajo de su recuadro).
            var last = column.Cards.Children.OfType<FrameworkElement>().Last();
            y = last.TranslatePoint(new Point(0, last.ActualHeight), column.Body).Y + 1;
        }
        column.Indicator.Margin = new Thickness(0, Math.Max(0, y), 0, 0);
        column.Indicator.Visibility = Visibility.Visible;
    }

    private static void ShowGroupIndicator(GroupContainer box, int slot)
    {
        var cards = box.Cards.Children.OfType<WidgetCard>().ToList();
        double y;
        if (cards.Count == 0) y = 0;
        else if (slot < cards.Count) y = cards[slot].TranslatePoint(new Point(0, 0), box.Body).Y - 3;
        else y = cards[^1].TranslatePoint(new Point(0, cards[^1].ActualHeight), box.Body).Y + 1;
        box.Indicator.Margin = new Thickness(0, Math.Max(0, y), 0, 0);
        box.Indicator.Visibility = Visibility.Visible;
    }

    private void HideIndicators()
    {
        foreach (var column in _columns.Values) column.Indicator.Visibility = Visibility.Collapsed;
        foreach (var box in _groupBoxes) box.Indicator.Visibility = Visibility.Collapsed;
    }

    // ---- Teclado ----

    private void Card_KeyDown(object sender, KeyEventArgs e)
    {
        var card = (WidgetCard)sender;
        if (!ReferenceEquals(e.OriginalSource, card)) return;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            if (key is Key.Enter or Key.Space) SelectWidget(card.WidgetId);
            else if (key == Key.Delete) RemoveWidget(card.WidgetId);
            else return;
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Alt) return;

        var zones = Ctx.Current.Zones;
        // La posición cuenta dentro de su lista: la zona o, si está en un grupo, los hijos del grupo.
        string? groupId = card.GroupId;
        var siblings = groupId is not null && Find(zones, groupId) is { } group ? group.Widget.Children : zones[card.Zone];
        int index = siblings.ToList().FindIndex(w => w.Id == card.WidgetId);
        int zoneIndex = Array.IndexOf(AllZones, card.Zone);
        switch (key)
        {
            case Key.Up when index > 0:
                if (groupId is null) MoveWidget(card.WidgetId, card.Zone, index - 1, keepFocus: true);
                else MoveInGroup(card.WidgetId, groupId, index - 1);
                break;
            case Key.Down when index < siblings.Count - 1:
                if (groupId is null) MoveWidget(card.WidgetId, card.Zone, index + 2, keepFocus: true);
                else MoveInGroup(card.WidgetId, groupId, index + 2);
                break;
            case Key.Left or Key.Right:
                int next = zoneIndex + (key == Key.Left ? -1 : 1);
                if (next < 0 || next >= AllZones.Length || !CanMoveCard(card.WidgetId, AllZones[next])) break;
                // Un widget de un grupo sale del grupo (queda al final de la otra zona).
                MoveWidget(card.WidgetId, AllZones[next], groupId is null ? Math.Min(index, zones[AllZones[next]].Count) : zones[AllZones[next]].Count, keepFocus: true);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void MoveInGroup(string id, string groupId, int slot)
    {
        Ctx.Update(s => s with { Zones = ZoneLayout.MoveIntoGroupToSlot(s.Zones, id, groupId, slot) });
        Refresh();
        Cards().FirstOrDefault(c => c.WidgetId == id)?.Focus();
    }

    // ¿Puede ir el widget (con lo que lleve adentro, si es un grupo) a esa zona?
    private bool CanMoveCard(string id, BarZone zone)
    {
        ZoneSettings zones = Ctx.Current.Zones;
        return Find(zones, id) is { } found && ZoneLayout.Flatten([found.Widget]).All(w => ZoneLayout.CanAdd(zones, zone, w.Type));
    }

    // ---- Ajustes del widget elegido ----

    private void BuildSettings()
    {
        SettingsHost.Children.Clear();
        if (_selectedId is null || Find(Ctx.Current.Zones, _selectedId) is not { } found) return;
        WidgetInstance widget = found.Widget;
        string id = widget.Id;
        string name = WidgetCatalog.Name(widget.Type);

        var header = new TextBlock { Text = L.T($"Ajustes de {name}", $"{name} settings"), Style = (Style)FindResource("GroupHeader") };
        SettingsHost.Children.Add(header);

        // Un "X de Windows" muestra los ajustes de su widget propio que afectan a la celda (los del panel de ZeroBar no van: ese panel no existe).
        bool nativeTwin = WidgetTypes.IsNativeTwin(widget.Type);
        switch (WidgetTypes.NativeTwinOf(widget.Type) ?? widget.Type)
        {
            case WidgetTypes.Media:
            {
                var toggle = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = WidgetOptions.MediaVisualizer(widget) };
                System.Windows.Automation.AutomationProperties.SetName(toggle, "Visualizer");
                void Changed(object? s, RoutedEventArgs e) =>
                    SetSetting(id, WidgetOptions.VisualizerKey, WidgetOptions.VisualizerValue(toggle.IsChecked == true));
                toggle.Checked += Changed;
                toggle.Unchecked += Changed;
                SettingsHost.Children.Add(new SettingCard
                {
                    Title = "Visualizer",
                    Description = L.T("Barritas que se mueven con el audio", "Bars that move with the audio"),
                    Content = toggle,
                });
                break;
            }
            case WidgetTypes.Tasks:
            {
                var toggle = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = WidgetOptions.TaskPreview(widget) };
                System.Windows.Automation.AutomationProperties.SetName(toggle, L.T("Vista previa de ventanas", "Window preview"));
                void Changed(object? s, RoutedEventArgs e) =>
                    SetSetting(id, WidgetOptions.PreviewKey, WidgetOptions.PreviewValue(toggle.IsChecked == true));
                toggle.Checked += Changed;
                toggle.Unchecked += Changed;
                SettingsHost.Children.Add(new SettingCard
                {
                    Title = L.T("Vista previa de ventanas", "Window preview"),
                    Description = L.T("Miniaturas al pasar el mouse por una app abierta", "Thumbnails when hovering an open app"),
                    Content = toggle,
                });
                break;
            }
            case WidgetTypes.Clock:
                SettingsHost.Children.Add(ChoiceCard(
                    L.T("Fecha", "Date"), id, WidgetOptions.DateKey, WidgetOptions.ClockDateValue(WidgetOptions.ClockDate(widget)),
                    (WidgetOptions.ClockDateValue(ClockDateMode.Auto), L.T("Automática (según el alto)", "Automatic (depends on the height)")),
                    (WidgetOptions.ClockDateValue(ClockDateMode.Always), L.T("Siempre", "Always")),
                    (WidgetOptions.ClockDateValue(ClockDateMode.Never), L.T("Nunca", "Never"))));
                if (!nativeTwin) BuildClockZonesSettings(widget, id); // "Otros relojes" es del panel de ZeroBar
                break;
            case WidgetTypes.Stats:
                SettingsHost.Children.Add(ChoiceCard(
                    L.T("Mostrar", "Show"), id, WidgetOptions.ShowKey, WidgetOptions.StatsShowValue(WidgetOptions.StatsShow(widget)),
                    (WidgetOptions.StatsShowValue(StatsShowMode.Both), L.T("CPU y RAM", "CPU and RAM")),
                    (WidgetOptions.StatsShowValue(StatsShowMode.Cpu), L.T("Solo CPU", "CPU only")),
                    (WidgetOptions.StatsShowValue(StatsShowMode.Ram), L.T("Solo RAM", "RAM only"))));
                break;
            case WidgetTypes.Disk:
            {
                string current = WidgetOptions.DriveValue(WidgetOptions.DiskDrive(widget));
                var choices = new List<(string Value, string Text)> { (WidgetOptions.SystemDriveValue, L.T("Unidad del sistema", "System drive")) };
                foreach (DiskInfo disk in DiskReader.ReadFixed()) choices.Add((disk.Letter, DiskText.Name(disk, L.Current)));
                if (current != WidgetOptions.SystemDriveValue && choices.All(c => c.Value != current))
                    choices.Add((current, $"{current} " + L.T("(no disponible)", "(not available)")));
                SettingsHost.Children.Add(ChoiceCard(L.T("Unidad", "Drive"), id, WidgetOptions.DriveKey, current, [.. choices]));
                break;
            }
            case WidgetTypes.WinTitle:
                SettingsHost.Children.Add(ChoiceCard(
                    L.T("Ancho máximo", "Maximum width"), id, WidgetOptions.WidthKey, WidgetOptions.TitleWidthValue(WidgetOptions.TitleWidth(widget)),
                    [.. WindowTitleText.Widths.Select(w => (WidgetOptions.TitleWidthValue(w), $"{w} px"))]));
                break;
            case WidgetTypes.Pomodoro:
            {
                PomodoroDurations d = WidgetOptions.PomodoroDurationsOf(widget);
                SettingsHost.Children.Add(PomodoroChoice(L.T("Enfoque", "Focus"), id, WidgetOptions.FocusKey, d.FocusMin, PomodoroOptions.FocusChoices, "min"));
                SettingsHost.Children.Add(PomodoroChoice(L.T("Descanso corto", "Short break"), id, WidgetOptions.ShortKey, d.ShortMin, PomodoroOptions.ShortChoices, "min"));
                SettingsHost.Children.Add(PomodoroChoice(L.T("Descanso largo", "Long break"), id, WidgetOptions.LongKey, d.LongMin, PomodoroOptions.LongChoices, "min"));
                SettingsHost.Children.Add(PomodoroChoice(L.T("Sesiones antes del descanso largo", "Sessions before the long break"), id, WidgetOptions.SessionsKey, d.SessionsBeforeLong, PomodoroOptions.SessionChoices, ""));
                SettingsHost.Children.Add(ChoiceCard(
                    L.T("Sonido al terminar", "Sound when finished"), id, WidgetOptions.SoundKey, WidgetOptions.SoundValue(WidgetOptions.PomodoroSound(widget)),
                    (WidgetOptions.SoundValue(true), L.T("Sí", "On")),
                    (WidgetOptions.SoundValue(false), L.T("No", "Off"))));
                break;
            }
            case WidgetTypes.PowerMenu:
                SettingsHost.Children.Add(ChoiceCard(
                    L.T("Pedir confirmación", "Ask for confirmation"), id, PowerMenuText.ConfirmKey, PowerMenuText.ConfirmValue(WidgetOptions.PowerConfirm(widget)),
                    (PowerMenuText.ConfirmValue(true), L.T("Sí", "On")),
                    (PowerMenuText.ConfirmValue(false), L.T("No", "Off"))));
                break;
            case WidgetTypes.Apps:
                BuildAppsSettings(widget, id);
                break;
            case WidgetTypes.Custom:
                BuildCustomSettings(widget, id);
                break;
            case WidgetTypes.Servers:
                BuildServersSettings(widget, id);
                break;
            case WidgetTypes.Wallpaper:
                BuildWallpaperSettings(widget, id);
                break;
            case WidgetTypes.VsCode:
                SettingsHost.Children.Add(ChoiceCard(
                    L.T("Cantidad máxima", "Maximum items"), id, VsCodeText.MaxKey, WidgetOptions.VsCodeMax(widget).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    [.. VsCodeText.MaxChoices.Select(n => (n.ToString(System.Globalization.CultureInfo.InvariantCulture), n.ToString(System.Globalization.CultureInfo.InvariantCulture)))]));
                break;
            case WidgetTypes.Weather:
                BuildWeatherSettings(widget, id);
                break;
            case WidgetTypes.Group:
                SettingsHost.Children.Add(new TextBlock
                {
                    Text = L.T("Arrastrá widgets adentro del grupo para juntarlos en una cápsula. Al quitar el grupo, sus widgets quedan en la zona.",
                        "Drag widgets into the group to gather them in a capsule. When you remove the group, its widgets stay in the zone."),
                    Style = (Style)FindResource("Secondary"),
                    TextWrapping = TextWrapping.Wrap,
                });
                break;
            default:
            {
                var none = new TextBlock { Text = L.T("Este widget no tiene ajustes.", "This widget has no settings."), Style = (Style)FindResource("Secondary") };
                SettingsHost.Children.Add(none);
                break;
            }
        }
    }


    // ---- Reloj: otros relojes del panel ----

    private void BuildClockZonesSettings(WidgetInstance widget, string id)
    {
        var zones = WidgetOptions.ClockZonesOf(widget).ToList();
        IReadOnlyList<TimeZoneInfo> all = TimeZoneInfo.GetSystemTimeZones();
        var host = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        SettingsHost.Children.Add(host);

        void Commit()
        {
            string value = ClockZones.Serialize(zones);
            Ctx.Update(s => s with { Zones = ZoneLayout.SetWidgetSetting(s.Zones, id, ClockZones.Key, value.Length == 0 ? null : value) });
        }

        void Render()
        {
            host.Children.Clear();
            host.Children.Add(new TextBlock { Text = L.T("Otros relojes", "Other clocks"), Margin = new Thickness(0, 0, 0, 4) });
            host.Children.Add(new TextBlock
            {
                Text = L.T($"Se muestran en el panel del reloj (hasta {ClockZones.Max})", $"Shown in the clock panel (up to {ClockZones.Max})"),
                Style = (Style)FindResource("Secondary"),
                Margin = new Thickness(0, 0, 0, 8),
            });

            for (int i = 0; i < zones.Count; i++)
            {
                int index = i;
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
                System.Windows.Automation.AutomationProperties.SetName(combo, L.T("Zona horaria", "Time zone"));
                foreach (TimeZoneInfo tz in all)
                {
                    var item = new ComboBoxItem { Tag = tz.Id, Content = tz.DisplayName };
                    combo.Items.Add(item);
                    if (tz.Id == zones[i].Id) combo.SelectedItem = item;
                }
                var label = new Wpf.Ui.Controls.TextBox { MaxLength = ClockZones.MaxLabel, Text = zones[i].Label, Margin = new Thickness(6, 0, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(label, L.T("Nombre", "Name"));

                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedItem is not ComboBoxItem { Tag: string zoneId } || zoneId == zones[index].Id) return;
                    // Si el nombre era el de la zona anterior (no lo tocó), pasa al de la nueva.
                    string oldDefault = TimeZoneInfo.TryFindSystemTimeZoneById(zones[index].Id, out TimeZoneInfo? old) ? ClockZones.DefaultLabel(old.DisplayName) : "";
                    string text = label.Text.Trim();
                    if (text.Length == 0 || text == oldDefault)
                        text = TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out TimeZoneInfo? fresh) ? ClockZones.DefaultLabel(fresh.DisplayName) : text;
                    label.Text = text;
                    zones[index] = new ClockZone(zoneId, text);
                    Commit();
                };
                void SaveLabel()
                {
                    string text = label.Text.Trim();
                    if (text.Length == 0 && TimeZoneInfo.TryFindSystemTimeZoneById(zones[index].Id, out TimeZoneInfo? zone))
                    {
                        text = ClockZones.DefaultLabel(zone.DisplayName);
                        label.Text = text;
                    }
                    if (text == zones[index].Label) return;
                    zones[index] = zones[index] with { Label = text };
                    Commit();
                }
                label.LostFocus += (_, _) => SaveLabel();
                label.KeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    e.Handled = true;
                    SaveLabel();
                };

                var remove = new Wpf.Ui.Controls.Button
                {
                    Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 12 },
                    Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary,
                    ToolTip = L.T("Quitar", "Remove"),
                    Padding = new Thickness(6),
                    Margin = new Thickness(4, 0, 0, 0),
                };
                System.Windows.Automation.AutomationProperties.SetName(remove, L.T("Quitar", "Remove"));
                remove.Click += (_, _) =>
                {
                    zones.RemoveAt(index);
                    Commit();
                    Render();
                };

                Grid.SetColumn(label, 1);
                Grid.SetColumn(remove, 2);
                row.Children.Add(combo);
                row.Children.Add(label);
                row.Children.Add(remove);
                host.Children.Add(row);
            }

            if (zones.Count >= ClockZones.Max) return;
            var add = new Wpf.Ui.Controls.Button { Content = L.T("Agregar reloj", "Add clock"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary };
            add.Click += (_, _) =>
            {
                // La primera zona que todavía no está (UTC si se puede); después la cambia con el desplegable.
                TimeZoneInfo pick = all.Prepend(TimeZoneInfo.Utc).FirstOrDefault(z => zones.All(x => x.Id != z.Id)) ?? TimeZoneInfo.Utc;
                zones.Add(new ClockZone(pick.Id, ClockZones.DefaultLabel(pick.DisplayName)));
                Commit();
                Render();
            };
            host.Children.Add(add);
        }

        Render();
    }

    // ---- Aplicaciones: lista de botones (T17b) ----

    private void BuildAppsSettings(WidgetInstance widget, string id)
    {
        IReadOnlyList<LauncherItem> items = WidgetOptions.LauncherItems(widget);
        var host = new StackPanel();
        SettingsHost.Children.Add(host);

        void Commit(IReadOnlyList<LauncherItem> next)
        {
            if (ReferenceEquals(next, items)) return;
            items = next;
            SetSetting(id, AppLauncherText.ItemsKey, WidgetOptions.LauncherItemsValue(items)); // una escritura por cambio
            Render();
        }

        Wpf.Ui.Controls.Button IconButton(string glyph, string tip, Action click, bool enabled)
        {
            var button = new Wpf.Ui.Controls.Button
            {
                Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12 },
                Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary,
                ToolTip = tip,
                Padding = new Thickness(6),
                Margin = new Thickness(4, 0, 0, 0),
                IsEnabled = enabled,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, tip);
            button.Click += (_, _) => click();
            return button;
        }

        void Render()
        {
            host.Children.Clear();
            bool full = AppLauncherText.IsFull(items);

            // Lista actual.
            var list = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            if (items.Count == 0)
                list.Children.Add(new TextBlock { Text = L.T("Sin aplicaciones todavía.", "No applications yet."), Style = (Style)FindResource("Secondary") });
            for (int i = 0; i < items.Count; i++)
            {
                int index = i;
                LauncherItem item = items[i];
                var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                UIElement icon = LauncherIcon(item);
                row.Children.Add(icon);
                var text = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = item.Name, TextTrimming = TextTrimming.CharacterEllipsis });
                var target = new TextBlock { Text = item.Target, Style = (Style)FindResource("Secondary"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = item.Target };
                text.Children.Add(target);
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                buttons.Children.Add(IconButton("\uE70E", L.T("Subir", "Move up"), () => Commit(AppLauncherText.Move(items, index, -1)), index > 0));
                buttons.Children.Add(IconButton("\uE70D", L.T("Bajar", "Move down"), () => Commit(AppLauncherText.Move(items, index, 1)), index < items.Count - 1));
                buttons.Children.Add(IconButton("\uE711", L.T("Quitar", "Remove"), () => Commit(AppLauncherText.Remove(items, index)), true));
                Grid.SetColumn(buttons, 2);
                row.Children.Add(buttons);
                list.Children.Add(row);
            }
            host.Children.Add(list);

            // Agregar un programa.
            var pick = new Wpf.Ui.Controls.Button
            {
                Content = L.T("Agregar programa…", "Add program…"),
                Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary,
                IsEnabled = !full,
                Margin = new Thickness(0, 0, 0, 8),
            };
            pick.Click += (_, _) =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = L.T("Programas (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|Todos los archivos (*.*)|*.*",
                        "Programs (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|All files (*.*)|*.*"),
                    CheckFileExists = true,
                };
                if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
                Commit(AppLauncherText.Add(items, AppLauncherText.DefaultName(dialog.FileName), dialog.FileName));
            };
            host.Children.Add(pick);

            // Agregar una dirección o un comando.
            var nameBox = new Wpf.Ui.Controls.TextBox { PlaceholderText = L.T("Nombre (opcional)", "Name (optional)"), MaxLength = AppLauncherText.MaxName, IsEnabled = !full, Margin = new Thickness(0, 0, 0, 6) };
            var targetBox = new Wpf.Ui.Controls.TextBox { PlaceholderText = L.T("https://… o un comando", "https://… or a command"), MaxLength = AppLauncherText.MaxTarget, IsEnabled = !full, Margin = new Thickness(0, 0, 0, 6) };
            System.Windows.Automation.AutomationProperties.SetName(nameBox, L.T("Nombre", "Name"));
            System.Windows.Automation.AutomationProperties.SetName(targetBox, L.T("Destino", "Target"));
            var add = new Wpf.Ui.Controls.Button { Content = L.T("Agregar", "Add"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, IsEnabled = !full };
            var error = new TextBlock { Style = (Style)FindResource("Secondary"), Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
            void TryAdd()
            {
                if (targetBox.Text.Trim().Length == 0)
                {
                    error.Text = L.T("Escribí un destino.", "Enter a target.");
                    error.Visibility = Visibility.Visible;
                    return;
                }
                Commit(AppLauncherText.Add(items, nameBox.Text, targetBox.Text));
            }
            add.Click += (_, _) => TryAdd();
            targetBox.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                TryAdd();
            };
            host.Children.Add(new TextBlock { Text = L.T("Agregar URL o comando", "Add URL or command"), Margin = new Thickness(0, 0, 0, 6) });
            host.Children.Add(nameBox);
            host.Children.Add(targetBox);
            host.Children.Add(add);
            host.Children.Add(error);
            if (full)
                host.Children.Add(new TextBlock { Text = L.T("Máximo 12 aplicaciones", "12 applications maximum"), Style = (Style)FindResource("Secondary"), Margin = new Thickness(0, 6, 0, 0) });
        }

        Render();
    }

    private static readonly System.Windows.Media.FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>Ícono de 16 px de una fila (el mismo criterio que la celda de la barra): el del shell para un programa, globo, comando o página atenuada.</summary>
    private UIElement LauncherIcon(LauncherItem item)
    {
        FrameworkElement Glyph(string glyph, double opacity = 1) => new TextBlock
        {
            Text = glyph, FontFamily = IconFont, FontSize = 14, Width = 16, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = opacity,
        };

        switch (item.Kind(System.IO.File.Exists))
        {
            case LauncherKind.Url:
                return Glyph(AppLauncherText.UrlGlyph);
            case LauncherKind.Command:
                return Glyph(AppLauncherText.CommandGlyph);
            default:
                if (!System.IO.File.Exists(item.Target)) return Glyph(AppLauncherText.MissingGlyph, 0.5);
                var image = new Image { Width = 16, Height = 16, Stretch = System.Windows.Media.Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
                _ = LoadIcon(image, item.Target);
                return image;
        }
    }

    private async Task LoadIcon(Image image, string path)
    {
        System.Windows.Media.ImageSource? icon = await Ctx.FileIcon(path, 16);
        if (icon is not null && IsLoaded) image.Source = icon;
    }
    // ---- Comando personalizado y Monitor de servidores (T17e) ----

    private void BuildCustomSettings(WidgetInstance widget, string id)
    {
        SettingsHost.Children.Add(TextCard(L.T("Comando", "Command"), L.T("Se ejecuta con cmd.exe /c; hasta 10 s por ejecución", "Runs with cmd.exe /c; up to 10 s per run"),
            id, CustomCommandText.CommandKey, WidgetOptions.CustomCommand(widget), CustomCommandText.MaxCommand, L.T("p. ej. powershell -c Get-Date", "e.g. powershell -c Get-Date")));
        SettingsHost.Children.Add(ChoiceCard(
            L.T("Intervalo", "Interval"), id, CustomCommandText.IntervalKey, WidgetOptions.CustomInterval(widget).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [.. CustomCommandText.Intervals.Select(s => (s.ToString(System.Globalization.CultureInfo.InvariantCulture), CustomCommandText.IntervalLabel(s)))]));
        SettingsHost.Children.Add(TextCard(L.T("Ruta JSON", "JSON path"), L.T("Opcional: si la salida es JSON, muestra este valor (data.temp, items.0.name)", "Optional: if the output is JSON, shows this value (data.temp, items.0.name)"),
            id, CustomCommandText.JsonKey, WidgetOptions.CustomJsonPath(widget), CustomCommandText.MaxJson, "data.temp"));
        SettingsHost.Children.Add(TextCard(L.T("Prefijo", "Prefix"), L.T("Opcional: texto antes del valor", "Optional: text shown before the value"),
            id, CustomCommandText.PrefixKey, WidgetOptions.CustomPrefix(widget), CustomCommandText.MaxPrefix, ""));
        SettingsHost.Children.Add(ChoiceCard(
            L.T("Ancho máximo", "Maximum width"), id, CustomCommandText.WidthKey, WidgetOptions.CustomWidth(widget).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [.. CustomCommandText.Widths.Select(w => (w.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{w} px"))]));
    }

    /// <summary>Tarjeta con una caja de texto de una línea y "Guardar" (Enter también guarda). Vacío quita el ajuste.</summary>
    private SettingCard TextCard(string title, string description, string id, string key, string? current, int maxLength, string placeholder)
    {
        var box = new Wpf.Ui.Controls.TextBox { MinWidth = 220, MaxLength = maxLength, Text = current ?? "", PlaceholderText = placeholder };
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        var save = new Wpf.Ui.Controls.Button { Content = L.T("Guardar", "Save"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Margin = new Thickness(8, 0, 0, 0) };
        void Save()
        {
            string text = box.Text.Trim();
            string? value = text.Length == 0 ? null : text;
            if (value == current) return;
            current = value;
            Ctx.Update(s => s with { Zones = ZoneLayout.SetWidgetSetting(s.Zones, id, key, value) });
        }
        save.Click += (_, _) => Save();
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Save();
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(box);
        row.Children.Add(save);
        return new SettingCard { Title = title, Description = description, Content = row };
    }

    private void BuildServersSettings(WidgetInstance widget, string id)
    {
        ServerParseResult parsed = WidgetOptions.ServerHosts(widget);
        var box = new Wpf.Ui.Controls.TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MinHeight = 120,
            MaxHeight = 200,
            MaxLength = ServerMonitorText.MaxHosts,
            Text = parsed.Normalized.Replace("\n", Environment.NewLine),
            PlaceholderText = "https://example.com\n192.168.1.1\nmi-servidor",
            Margin = new Thickness(0, 0, 0, 6),
        };
        System.Windows.Automation.AutomationProperties.SetName(box, L.T("Servidores", "Servers"));
        var save = new Wpf.Ui.Controls.Button { Content = L.T("Guardar", "Save"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary };
        var note = new TextBlock { Style = (Style)FindResource("Secondary"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        string saved = parsed.Normalized;

        void Save()
        {
            ServerParseResult result = ServerMonitorText.Parse(box.Text);
            var notes = new List<string>();
            if (result.Skipped.Count > 0)
                notes.Add(L.T($"Se omitieron {result.Skipped.Count} líneas inválidas: ", $"Skipped {result.Skipped.Count} invalid lines: ") + string.Join(", ", result.Skipped.Take(3)) + (result.Skipped.Count > 3 ? "…" : ""));
            if (result.Overflow > 0)
                notes.Add(L.T($"Máximo {ServerMonitorText.MaxTargets} servidores: se omitieron {result.Overflow}.", $"{ServerMonitorText.MaxTargets} servers maximum: skipped {result.Overflow}."));
            note.Text = string.Join(" ", notes);
            note.Visibility = notes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            box.Text = result.Normalized.Replace("\n", Environment.NewLine);
            string normalized = result.Normalized;
            if (normalized == saved) return;
            saved = normalized;
            Ctx.Update(s => s with { Zones = ZoneLayout.SetWidgetSetting(s.Zones, id, ServerMonitorText.HostsKey, normalized.Length == 0 ? null : normalized) });
        }
        save.Click += (_, _) => Save();

        SettingsHost.Children.Add(new TextBlock { Text = L.T("Servidores (uno por línea, hasta 10)", "Servers (one per line, up to 10)"), Margin = new Thickness(0, 0, 0, 6) });
        SettingsHost.Children.Add(new TextBlock { Text = L.T("URL http(s) (se pide por HTTP) o nombre de host / IP (se hace ping)", "http(s) URL (checked over HTTP) or host name / IP (pinged)"), Style = (Style)FindResource("Secondary"), Margin = new Thickness(0, 0, 0, 6) });
        SettingsHost.Children.Add(box);
        SettingsHost.Children.Add(save);
        SettingsHost.Children.Add(note);
        SettingsHost.Children.Add(ChoiceCard(
            L.T("Intervalo", "Interval"), id, ServerMonitorText.IntervalKey, WidgetOptions.ServerInterval(widget).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [.. ServerMonitorText.Intervals.Select(s => (s.ToString(System.Globalization.CultureInfo.InvariantCulture), ServerMonitorText.IntervalLabel(s)))]));
    }

    // ---- Fondos de pantalla (T17g) ----

    private void BuildWallpaperSettings(WidgetInstance widget, string id)
    {
        string current = WidgetOptions.WallpaperFolder(widget);
        var box = new Wpf.Ui.Controls.TextBox { MinWidth = 220, MaxLength = 260, Text = current, PlaceholderText = WallpaperText.DefaultFolder() };
        System.Windows.Automation.AutomationProperties.SetName(box, L.T("Carpeta", "Folder"));
        var pick = new Wpf.Ui.Controls.Button { Content = L.T("Elegir…", "Choose…"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Margin = new Thickness(8, 0, 0, 0) };
        var save = new Wpf.Ui.Controls.Button { Content = L.T("Guardar", "Save"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Margin = new Thickness(8, 0, 0, 0) };
        void Save()
        {
            string text = box.Text.Trim();
            if (text.Length == 0) text = WallpaperText.DefaultFolder();
            if (text == current) return;
            current = text;
            Ctx.Update(s => s with { Zones = ZoneLayout.SetWidgetSetting(s.Zones, id, WallpaperText.FolderKey, text) });
        }
        save.Click += (_, _) => Save();
        pick.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Carpeta de fondos de pantalla", "Wallpaper folder") };
            if (System.IO.Directory.Exists(box.Text.Trim())) dialog.InitialDirectory = box.Text.Trim();
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            box.Text = dialog.FolderName;
            Save();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Save();
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(box);
        row.Children.Add(pick);
        row.Children.Add(save);
        SettingsHost.Children.Add(new SettingCard { Title = L.T("Carpeta", "Folder"), Description = L.T("Se usan las imágenes de esta carpeta (sin subcarpetas)", "Uses the images in this folder (no subfolders)"), Content = row });
        SettingsHost.Children.Add(ChoiceCard(
            L.T("Cambiar solo", "Change automatically"), id, WallpaperText.IntervalKey, WidgetOptions.WallpaperInterval(widget).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [.. WallpaperText.IntervalChoices.Select(m => (m.ToString(System.Globalization.CultureInfo.InvariantCulture), WallpaperText.IntervalLabel(m, L.Current)))]));
        SettingsHost.Children.Add(ChoiceCard(
            L.T("Orden", "Order"), id, WallpaperText.OrderKey, WallpaperText.OrderValue(WidgetOptions.WallpaperOrderOf(widget)),
            (WallpaperText.OrderValue(WallpaperOrder.Random), WallpaperText.OrderLabel(WallpaperOrder.Random, L.Current)),
            (WallpaperText.OrderValue(WallpaperOrder.Sequential), WallpaperText.OrderLabel(WallpaperOrder.Sequential, L.Current))));
    }

    // ---- Clima: ciudad (buscador de Open-Meteo) y unidades ----

    private void BuildWeatherSettings(WidgetInstance widget, string id)
    {
        WeatherLocation? city = WidgetOptions.WeatherCity(widget);
        string none = L.T("Sin ciudad elegida", "No city chosen");
        var card = new SettingCard { Title = L.T("Ciudad", "City"), Description = city?.Name ?? none };
        var box = new Wpf.Ui.Controls.TextBox { MinWidth = 200, PlaceholderText = L.T("Buscar ciudad", "Search city"), MaxLength = 80 };
        System.Windows.Automation.AutomationProperties.SetName(box, L.T("Ciudad", "City"));
        var search = new Wpf.Ui.Controls.Button { Content = L.T("Buscar", "Search"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Margin = new Thickness(8, 0, 0, 0) };
        var clear = new Wpf.Ui.Controls.Button { Content = L.T("Quitar", "Remove"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Margin = new Thickness(8, 0, 0, 0), IsEnabled = city is not null };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(box);
        row.Children.Add(search);
        row.Children.Add(clear);
        card.Content = row;
        SettingsHost.Children.Add(card);

        var results = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        SettingsHost.Children.Add(results);
        SettingsHost.Children.Add(ChoiceCard(
            L.T("Unidades", "Units"), id, WidgetOptions.UnitsKey, WidgetOptions.WeatherUnitsValue(WidgetOptions.WeatherUnitsOf(widget)),
            (WidgetOptions.WeatherUnitsValue(WeatherUnits.Metric), "°C, km/h"),
            (WidgetOptions.WeatherUnitsValue(WeatherUnits.Imperial), "°F, mph")));
        SettingsHost.Children.Add(new TextBlock
        {
            Text = L.T("Datos del clima: Open-Meteo.com", "Weather data: Open-Meteo.com"),
            Style = (Style)FindResource("Secondary"),
            Margin = new Thickness(0, 4, 0, 0),
        });

        void SetCity(WeatherLocation? location)
        {
            Ctx.Update(s => s with
            {
                Zones = WidgetOptions.WeatherCityValues(location).Aggregate(s.Zones, (zones, kv) => ZoneLayout.SetWidgetSetting(zones, id, kv.Key, kv.Value)),
            });
            card.Description = location?.Name ?? none;
            clear.IsEnabled = location is not null;
        }

        void Note(string text)
        {
            results.Children.Clear();
            results.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Secondary"), Margin = new Thickness(0, 2, 0, 0) });
        }

        bool searching = false;
        async void RunSearch()
        {
            string query = box.Text.Trim();
            if (searching || query.Length == 0) return;
            searching = true;
            search.IsEnabled = false;
            Note(L.T("Buscando…", "Searching…"));
            try
            {
                IReadOnlyList<GeocodingResult> found = await Task.Run(() => WeatherHttp.SearchAsync(query, L.Current));
                if (!IsLoaded) return;
                if (found.Count == 0)
                {
                    Note(L.T("No se encontró esa ciudad.", "City not found."));
                    return;
                }
                results.Children.Clear();
                foreach (GeocodingResult result in found)
                {
                    var pick = new Wpf.Ui.Controls.Button
                    {
                        Content = result.Label,
                        Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        Margin = new Thickness(0, 0, 0, 4),
                    };
                    pick.Click += (_, _) =>
                    {
                        SetCity(result.Location);
                        Note(L.T($"Ciudad elegida: {result.Label}", $"City chosen: {result.Label}"));
                    };
                    results.Children.Add(pick);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                if (IsLoaded) Note(L.T("No se pudo buscar: sin conexión con Open-Meteo.", "Search failed: cannot reach Open-Meteo."));
            }
            finally
            {
                searching = false;
                search.IsEnabled = true;
            }
        }

        search.Click += (_, _) => RunSearch();
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            RunSearch();
        };
        clear.Click += (_, _) =>
        {
            SetCity(null);
            results.Children.Clear();
        };
    }

    private SettingCard PomodoroChoice(string title, string id, string key, int current, IReadOnlyList<int> choices, string unit) =>
        ChoiceCard(title, id, key, PomodoroOptions.Value(current),
            [.. choices.Select(c => (PomodoroOptions.Value(c), unit.Length == 0 ? $"{c}" : $"{c} {unit}"))]);

    private SettingCard ChoiceCard(string title, string id, string key, string current, params (string Value, string Text)[] choices)
    {
        var combo = new ComboBox { MinWidth = 220 };
        System.Windows.Automation.AutomationProperties.SetName(combo, title);
        foreach (var (value, text) in choices)
        {
            var item = new ComboBoxItem { Tag = value, Content = text };
            combo.Items.Add(item);
            if (value == current) combo.SelectedItem = item;
        }
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is ComboBoxItem { Tag: string value } && value != current)
            {
                current = value;
                SetSetting(id, key, value);
            }
        };
        return new SettingCard { Title = title, Content = combo };
    }

    // No redibuja la página: el control que se está tocando es el que quedó mal en la pantalla. La barra sí se reconstruye (solo esa zona).
    private void SetSetting(string id, string key, string value) =>
        Ctx.Update(s => s with { Zones = ZoneLayout.SetWidgetSetting(s.Zones, id, key, value) });

    // ---- Catálogo ----

    private void BuildCatalog()
    {
        Catalog.Children.Clear();
        ZoneSettings zones = Ctx.Current.Zones;
        foreach (string type in WidgetTypes.All)
        {
            bool present = !WidgetTypes.IsRepeatable(type) && ZoneLayout.IsPresent(zones, type);
            string name = WidgetCatalog.Name(type);
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock
            {
                Text = present ? "" : WidgetCatalog.Glyph(type),
                FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            });
            content.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            var button = new Wpf.Ui.Controls.Button
            {
                Content = content,
                Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary,
                IsEnabled = !present,
                Margin = new Thickness(0, 0, 8, 8),
                MinHeight = 36,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, present ? L.T($"{name} (ya está en la barra)", $"{name} (already on the bar)") : name);
            if (!present) button.ToolTip = L.T("Clic para agregar, o arrastralo a una zona", "Click to add, or drag it to a zone");
            button.Click += (_, _) => AddWidget(type);
            button.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _catalogPress = (type, button);
                _pressPoint = e.GetPosition(this);
            };
            button.PreviewMouseMove += (_, e) => Catalog_PreviewMouseMove(button, e);
            Catalog.Children.Add(button);
        }
    }

    /// <summary>
    /// Arrastre desde el catálogo: pasado el umbral del sistema, se suelta la captura del botón (así no hay clic al soltar) y empieza
    /// <see cref="DragDrop.DoDragDrop"/> como copia; las columnas lo reciben igual que a una ficha.
    /// </summary>
    private void Catalog_PreviewMouseMove(ButtonBase button, MouseEventArgs e)
    {
        if (_catalogPress is not { } press || !ReferenceEquals(press.Button, button)) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _catalogPress = null;
            return;
        }
        Vector moved = e.GetPosition(this) - _pressPoint;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _catalogPress = null;
        button.ReleaseMouseCapture();
        _drag = (null, press.Type, null);
        button.Opacity = 0.5;
        using var wheel = DragWheelHook.Start(ScrollOnWheel);
        try { DragDrop.DoDragDrop(button, new DataObject(DragFormat, press.Type), DragDropEffects.Copy); }
        finally
        {
            _drag = null;
            button.Opacity = 1;
            HideIndicators();
        }
    }

    /// <summary>Agrega al final de la columna de la ficha elegida o, si no hay, de la Derecha.</summary>
    private void AddWidget(string type)
    {
        BarZone zone = _selectedId is not null && Find(Ctx.Current.Zones, _selectedId) is { } found ? found.Zone : BarZone.Right;
        Ctx.Update(s => s with { Zones = ZoneLayout.Add(s.Zones, zone, type) });
        Refresh();
    }
}
