using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.App.Tray;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Tray;
using ZeroBar.Platform.Tray;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Widget de bandeja (SPEC §Diseño → Bandeja), como la de Windows 11: un botón chevron (solo si hay íconos en el desplegable) y las
/// celdas de los íconos que están en la barra; el resto se abre en un popup. La lista la arma <see cref="TrayModel"/>; un
/// cambio de imagen o de título se aplica en el lugar y uno de estructura rehace la fila y, si cambió el ancho, pide redibujar la
/// barra. Los clics se reenvían a la app dueña del ícono (<see cref="TrayCellView"/>). El reparto lo decide el usuario arrastrando
/// (<see cref="ITrayDragOwner"/>): un ícono soltado sobre el chevron o el desplegable abierto va al desplegable; soltado en cualquier
/// parte de la barra, a la barra en ese lugar (también reordena); en cualquier otro lado el arrastre se cancela.
/// </summary>
internal sealed class TrayView : WidgetView, ITrayDragOwner
{
    private readonly TrayModel _model;
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private Dictionary<TrayItem, TrayCellView> _cells = [];
    private IReadOnlyList<TrayItem> _promoted = [];
    private IReadOnlyList<TrayItem> _overflow = [];
    private IReadOnlyList<TrayItem> _popupItems = [];
    private double _width;

    private Border? _chevron;
    private TextBlock? _chevronGlyph;
    private Popup? _popup;
    private WrapPanel? _popupPanel;
    private Border? _popupFrame;
    private PopupMotion? _popupMotion;
    private bool _popupHeld, _dragHeld;
    private long _popupClosedAt;

    public TrayView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        _model = context.Services.Tray;
        Child = _row;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        Apply(notifyWidth: false);
    }

    /// <summary>Pone el chevron según el borde actual (la barra puede cambiar de borde sin recrear las vistas: mismo alto). La barra lo llama en cada dibujo.</summary>
    public void Sync()
    {
        string glyph = ChevronGlyph();
        if (_chevronGlyph is not null && _chevronGlyph.Text != glyph) _chevronGlyph.Text = glyph;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _model.Changed -= OnModelChanged;
        _model.Changed += OnModelChanged;
        Apply(notifyWidth: true); // pudo cambiar entre que se creó la vista y que se la mostró
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _model.Changed -= OnModelChanged;
        if (_popup is not null) _popup.IsOpen = false;
        SetPopupHeld(false);
        SetDragHeld(false);
    }

    private void OnModelChanged() => Apply(notifyWidth: true);

    // ---- Estructura ----

    private void Apply(bool notifyWidth)
    {
        IReadOnlyList<TrayItem> promoted = _model.Promoted;
        IReadOnlyList<TrayItem> overflow = _model.Overflow;
        bool sameRow = SameItems(promoted, _promoted) && (overflow.Count > 0) == (_overflow.Count > 0);
        _promoted = promoted;
        _overflow = overflow;

        if (sameRow) Refresh();
        else Rebuild();
        ApplyPopup();

        double width = TrayMetrics.ViewWidth(promoted.Count, overflow.Count > 0);
        if (width == _width) return;
        _width = width;
        // El contenido cambió de ancho: la barra se vuelve a medir (si no, esperaría a que se redibuje por otra cosa).
        if (notifyWidth) Context.Services.RequestRender();
    }

    private static bool SameItems(IReadOnlyList<TrayItem> a, IReadOnlyList<TrayItem> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }

    private void Refresh()
    {
        foreach (TrayCellView cell in _cells.Values) cell.Refresh();
    }

    private void Rebuild()
    {
        var next = new Dictionary<TrayItem, TrayCellView>(_promoted.Count);
        _row.Children.Clear();
        if (_overflow.Count > 0)
        {
            _chevron ??= CreateChevron();
            _row.Children.Add(_chevron);
        }
        foreach (TrayItem item in _promoted)
        {
            if (!_cells.TryGetValue(item, out TrayCellView? cell)) cell = new TrayCellView(item, Context, this, inPopup: false, afterClick: null);
            cell.Refresh();
            next[item] = cell;
            _row.Children.Add(cell);
        }
        _cells = next;
    }

    // Sigue abierto lo que se pueda: cierra si ya no hay nada, rehace las celdas si cambió cuáles son y si no solo las refresca.
    private void ApplyPopup()
    {
        if (_popup is not { IsOpen: true }) return;
        if (_overflow.Count == 0) _popup.IsOpen = false;
        else if (!SameItems(_overflow, _popupItems)) FillPopup();
        else if (_popupPanel is not null)
            foreach (TrayCellView cell in _popupPanel.Children.OfType<TrayCellView>()) cell.Refresh();
    }

    // ---- Desplegable ----

    private Border CreateChevron()
    {
        var glyph = _chevronGlyph = Cells.Glyph(ChevronGlyph(), 12);
        var button = new Border
        {
            Width = TrayMetrics.Chevron,
            Height = Context.CellHeight,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent, // no nulo: así recibe el mouse
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true,
            Child = glyph,
        };
        Motion.AttachPress(button, PressStyle.Icon);
        button.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            ToggleOverflow();
        };
        button.MouseRightButtonUp += (_, e) => e.Handled = true; // sin menú propio, y que no abra el del área vacía
        return button;
    }

    // Chevron hacia donde se abre el popup: arriba si la barra está abajo, abajo si está arriba (E70E / E70D).
    private string ChevronGlyph() => Context.Services.Edge() == BarEdge.Bottom ? "" : "";

    private void ToggleOverflow()
    {
        if (_chevron is null) return;
        // Con StaysOpen = false un clic en el botón con el popup abierto lo cierra al apretar y, al soltar, lo volvería a abrir.
        if (_popup is { IsOpen: false } && Environment.TickCount64 - _popupClosedAt < 250) return;
        if (_popup is { IsOpen: true })
        {
            _popup.IsOpen = false;
            return;
        }
        if (_overflow.Count == 0) return;

        EnsurePopup();
        FillPopup();
        bool above = Context.Services.Edge() == BarEdge.Bottom;
        _popup!.Placement = above ? PlacementMode.Top : PlacementMode.Bottom;
        // El marco lleva PopupMotion.Slack de margen transparente hacia la barra (lugar del desplazamiento): se descuenta para que quede pegado como antes.
        _popup.VerticalOffset = above ? PopupMotion.Slack : -PopupMotion.Slack;
        // Centrado sobre el chevron (WPF lo corre solo si se sale de la pantalla).
        _popup.HorizontalOffset = (TrayMetrics.Chevron - TrayMetrics.PopupWidth(_overflow.Count)) / 2;
        // Como el menú del área vacía: sin la barra en primer plano el popup no se cierra con Esc ni con un clic afuera.
        Context.Services.BringBarToForeground();
        BarResources.ApplyFlyoutBackground(_popupFrame!, WidgetTypes.Tray); // la opacidad propia puede haber cambiado desde la última vez
        _popupMotion!.Show(above);
        _popup.IsOpen = true;
    }

    private void EnsurePopup()
    {
        if (_popup is not null) return;
        _popupPanel = new WrapPanel { Orientation = Orientation.Horizontal };
        var frame = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Child = _popupPanel,
            UseLayoutRounding = true,
        };
        BarResources.ApplyFlyoutBackground(frame, WidgetTypes.Tray);
        frame.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        TextElement.SetFontFamily(frame, Cells.TextFont);
        TextElement.SetFontSize(frame, 13);
        frame.SetResourceReference(TextElement.ForegroundProperty, BarResources.Text);

        _popupFrame = frame;
        var motion = _popupMotion = new PopupMotion(frame); // aparición con fundido y desplazamiento; el cierre es instantáneo
        _popup = new Popup
        {
            StaysOpen = false,
            AllowsTransparency = true,
            PlacementTarget = _chevron,
            Child = frame,
        };
        PopupDismiss.Attach(_popup, frame);
        _popup.Opened += (_, _) => SetPopupHeld(true);
        _popup.Closed += (_, _) =>
        {
            motion.Reset();
            _popupClosedAt = Environment.TickCount64;
            SetPopupHeld(false);
        };
    }

    private void FillPopup()
    {
        if (_popupPanel is null) return;
        _popupItems = _overflow;
        _popupPanel.Children.Clear();
        _popupPanel.Width = TrayMetrics.PopupColumnsFor(_overflow.Count) * TrayMetrics.PopupCell;
        foreach (TrayItem item in _overflow)
        {
            var cell = new TrayCellView(item, Context, this, inPopup: true, afterClick: () => { if (_popup is not null) _popup.IsOpen = false; });
            cell.Refresh();
            _popupPanel.Children.Add(cell);
        }
    }

    // Una sola retención por popup aunque Opened/Closed se repitan.
    private void SetPopupHeld(bool held)
    {
        if (_popupHeld == held) return;
        _popupHeld = held;
        Context.Services.HoldBar(held);
    }

    // ---- Arrastre ----

    // El auto-ocultar no esconde la barra mientras se arrastra un ícono: una sola retención por arrastre.
    private void SetDragHeld(bool held)
    {
        if (_dragHeld == held) return;
        _dragHeld = held;
        Context.Services.HoldBar(held);
    }

    void ITrayDragOwner.DragStarted(TrayCellView cell) => SetDragHeld(true);

    void ITrayDragOwner.DragEnded(TrayCellView cell) => SetDragHeld(false);

    // Dónde cayó el ícono (píxeles físicos de pantalla; el mouse está capturado por la celda, así que llega aunque esté sobre otra ventana):
    //  a) sobre el chevron o el desplegable abierto → al desplegable (nada si ya estaba ahí);
    //  b) sobre la ventana de la barra (en cualquier parte, de arriba a abajo) → a la barra, en el hueco más cercano a la x;
    //  c) en otro lado → se cancela.
    void ITrayDragOwner.Dropped(TrayItem item, Point screenPx)
    {
        try { ResolveDrop(item, screenPx); }
        catch (Exception ex) { Log.Error($"bandeja: no se pudo resolver el soltado de '{item.Title}'", ex); }
    }

    private void ResolveDrop(TrayItem item, Point px)
    {
        string key = TrayModel.KeyOf(item);
        if (key.Length == 0) return;
        bool fromBar = _promoted.Any(i => ReferenceEquals(i, item));

        // Sobre el chevron: al final del desplegable (nada si ya estaba ahí).
        if (Contains(ScreenRect(_chevron), px))
        {
            if (fromBar) _model.MoveToFlyout(item, int.MaxValue);
            return;
        }

        // Sobre el desplegable abierto: en el hueco de la grilla más cercano (también reordena dentro del desplegable). Se mide desde el
        // panel de celdas, no desde el marco con su relleno; sobre el relleno el hueco se acota a la primera o la última fila y columna.
        if (_popup is { IsOpen: true } && Contains(ScreenRect(_popupFrame), px))
        {
            if (ScreenRect(_popupPanel) is not { } panel) return;
            DpiScale flyoutDpi = VisualTreeHelper.GetDpi(_popupPanel!);
            int flyoutGap = TrayPlacement.FlyoutGap((px.X - panel.X) / flyoutDpi.DpiScaleX, (px.Y - panel.Y) / flyoutDpi.DpiScaleY,
                TrayMetrics.PopupCell, TrayMetrics.PopupColumnsFor(_popupItems.Count), _popupItems.Count);
            int slot = fromBar ? flyoutGap : TrayPlacement.InsertIndex(flyoutGap, _popupItems.Select(TrayModel.KeyOf).ToList(), key);
            _model.MoveToFlyout(item, slot);
            return;
        }

        if (!Contains(ScreenRect(Window.GetWindow(this)), px)) return;
        if (ScreenRect(_row) is not { } row) return;
        double dpi = VisualTreeHelper.GetDpi(_row).DpiScaleX;
        // El primer hueco empieza justo después del chevron (si hay).
        double firstSlot = row.X + (_overflow.Count > 0 ? TrayMetrics.Chevron * dpi : 0);
        int gap = TrayPlacement.DropIndex((px.X - firstSlot) / dpi, TrayMetrics.Cell, _promoted.Count);
        int index = TrayPlacement.InsertIndex(gap, _promoted.Select(TrayModel.KeyOf).ToList(), key);
        _model.MoveToBar(item, index);
    }

    private static bool Contains(Rect? rect, Point px) => rect is { } r && r.Contains(px);

    // Rect del elemento en píxeles físicos de pantalla; null si no está en pantalla (el chevron sin desplegable, el popup cerrado).
    private static Rect? ScreenRect(FrameworkElement? element)
    {
        if (element is null || !element.IsLoaded || PresentationSource.FromVisual(element) is null) return null;
        Point topLeft = element.PointToScreen(new Point(0, 0));
        DpiScale dpi = VisualTreeHelper.GetDpi(element);
        return new Rect(topLeft.X, topLeft.Y, element.ActualWidth * dpi.DpiScaleX, element.ActualHeight * dpi.DpiScaleY);
    }
}

/// <summary>Quien decide qué pasa con un ícono arrastrado (<see cref="TrayView"/>); lo llama <see cref="TrayCellView"/>.</summary>
internal interface ITrayDragOwner
{
    /// <summary>Empezó un arrastre.</summary>
    void DragStarted(TrayCellView cell);

    /// <summary>Terminó el arrastre, soltado o cancelado (se llama antes de <see cref="Dropped"/>).</summary>
    void DragEnded(TrayCellView cell);

    /// <summary>Se soltó el ícono con el mouse en <paramref name="screenPx"/> (píxeles físicos de pantalla).</summary>
    void Dropped(TrayItem item, Point screenPx);
}

/// <summary>
/// La celda de un ícono de bandeja: el ícono de 16 × 16 (se actualiza en vivo con <see cref="Refresh"/>), fondo de hover y tooltip con
/// el título. Reenvía a la app dueña el mouse down y up de los tres botones (<see cref="TrayItem.MouseDown"/>/<see cref="TrayItem.MouseUp"/>;
/// el doble clic lo resuelve ManagedShell), y también entrar, salir y mover (algunas apps muestran su flyout al pasar el mouse). El clic
/// derecho nunca sube al menú del área vacía de la barra.
/// <para>
/// Botón izquierdo: no se reenvía al apretar sino al soltar (clic completo: down + up). Si antes de soltar el mouse se aleja más que el
/// umbral de arrastre de Windows y el ícono tiene clave (<see cref="TrayModel.KeyOf"/>), es un arrastre: nada llega a la app, la celda
/// queda a 0,4 de opacidad y un fantasma del ícono sigue al cursor; al soltar, <see cref="ITrayDragOwner.Dropped"/> decide. El mouse
/// queda capturado por la celda, así que el arrastre sigue aunque el cursor pase de la ventana del desplegable a la de la barra.
/// </para>
/// </summary>
internal sealed class TrayCellView : Border
{
    private const double GhostOpacity = 0.9;

    private readonly TrayItem _item;
    private readonly ITrayDragOwner _owner;
    private readonly Action? _afterClick;
    private readonly Image _icon;
    private readonly HashSet<MouseButton> _down = [];

    private bool _leftPending; // botón izquierdo abajo y todavía sin reenviar a la app
    private bool _dragging;
    private Point _pressScreen; // píxeles físicos de pantalla
    private Popup? _ghost;
    private readonly PressVisual _press;

    public TrayCellView(TrayItem item, WidgetContext context, ITrayDragOwner owner, bool inPopup, Action? afterClick)
    {
        _item = item;
        _owner = owner;
        _afterClick = afterClick;

        Width = inPopup ? TrayMetrics.PopupCell : TrayMetrics.Cell;
        Height = inPopup ? TrayMetrics.PopupCell : context.CellHeight;
        CornerRadius = new CornerRadius(6);
        Background = Brushes.Transparent; // no nulo: así recibe el mouse
        VerticalAlignment = VerticalAlignment.Center;
        UseLayoutRounding = true;
        _press = new PressVisual(this, PressStyle.Icon, paintBackground: true, restHover: null);

        _icon = new Image
        {
            Width = TrayMetrics.Icon,
            Height = TrayMetrics.Icon,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        RenderOptions.SetBitmapScalingMode(_icon, BitmapScalingMode.HighQuality);
        Child = _icon;
        Unloaded += (_, _) =>
        {
            FinishDrag();
            _press.Reset();
        };
    }

    /// <summary>Toma el ícono y el título vigentes del ícono de la bandeja.</summary>
    public void Refresh()
    {
        ImageSource? icon = _item.Icon;
        if (!ReferenceEquals(_icon.Source, icon)) _icon.Source = icon;
        if (_ghost?.Child is Image ghost && !ReferenceEquals(ghost.Source, icon)) ghost.Source = icon;
        string title = _item.Title;
        if ((ToolTip as string ?? "") != title) ToolTip = title.Length == 0 ? null : title;
    }

    // ---- Mouse ----

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (_dragging) return;
        _press.HoverEnabled = true;
        _press.SetOver(true);
        UpdatePlacement();
        _item.MouseEnter();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _press.Leave();
        if (!_dragging) _item.MouseLeave();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            MoveGhost(ScreenPoint(e));
            return;
        }
        if (_press.IsDown && IsMouseCaptured) _press.Track(e.GetPosition(this)); // con captura no hay Enter/Leave
        if (_leftPending && PassedDragThreshold(ScreenPoint(e)) && TrayModel.KeyOf(_item).Length > 0)
        {
            StartDrag(ScreenPoint(e));
            return;
        }
        _item.MouseMove();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right or MouseButton.Middle)) return;
        _down.Add(e.ChangedButton);
        CaptureMouse(); // el mouse up llega acá aunque se suelte afuera, y se sabe si fue adentro
        e.Handled = true;
        UpdatePlacement();
        if (e.ChangedButton == MouseButton.Left)
        {
            _press.SetDown(true); // solo visual: el ícono se achica; el reenvío y el arrastre siguen su lógica
            // El clic izquierdo se reenvía al soltar: si el mouse se mueve antes, es un arrastre y la app no se entera.
            _leftPending = true;
            _pressScreen = ScreenPoint(e);
            return;
        }
        _item.MouseDown(e.ChangedButton);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_down.Remove(e.ChangedButton)) return;
        e.Handled = true;
        if (e.ChangedButton == MouseButton.Left) _press.SetDown(false);

        if (e.ChangedButton == MouseButton.Left && _dragging)
        {
            Point drop = ScreenPoint(e);
            FinishDrag();
            if (_down.Count == 0) ReleaseMouseCapture();
            _owner.Dropped(_item, drop);
            return;
        }

        bool inside = new Rect(RenderSize).Contains(e.GetPosition(this));
        if (_down.Count == 0) ReleaseMouseCapture();
        if (!inside) return;
        if (e.ChangedButton == MouseButton.Left && _leftPending)
        {
            _leftPending = false;
            UpdatePlacement();
            _item.MouseDown(MouseButton.Left);
        }
        _item.MouseUp(e.ChangedButton);
        _afterClick?.Invoke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _down.Clear();
        _leftPending = false;
        _press.SetDown(false);
        FinishDrag(); // el arrastre se cancela si algo le quita el mouse (cierra el popup, se rehace la fila)
    }

    // El clic derecho es de la celda: que no suba al menú del área vacía (WidgetView: contrato del clic derecho).
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        e.Handled = true;
    }

    // ---- Arrastre ----

    private Point ScreenPoint(MouseEventArgs e) => PointToScreen(e.GetPosition(this));

    private bool PassedDragThreshold(Point screen) =>
        Math.Abs(screen.X - _pressScreen.X) >= SystemParameters.MinimumHorizontalDragDistance
        || Math.Abs(screen.Y - _pressScreen.Y) >= SystemParameters.MinimumVerticalDragDistance;

    private void StartDrag(Point screen)
    {
        _dragging = true;
        _leftPending = false;
        _item.MouseLeave(); // si la app abrió algo al pasar el mouse, que lo cierre
        Opacity = 0.4;
        _press.Suppressed = true; // el ícono vuelve a escala 1 al instante y la celda no muestra hover mientras se arrastra
        _press.HoverEnabled = false;
        ToolTipService.SetIsEnabled(this, false);
        _owner.DragStarted(this);
        OpenGhost();
        MoveGhost(screen);
    }

    // El fantasma: el ícono de 16 × 16 pegado al cursor, en un popup que no se activa ni recibe el mouse (no le roba el foco del teclado
    // al desplegable: PopupDismiss lo cerraría).
    private void OpenGhost()
    {
        _ghost = new Popup
        {
            AllowsTransparency = true,
            StaysOpen = true,
            IsHitTestVisible = false,
            Placement = PlacementMode.Absolute,
            PlacementTarget = this, // para la escala (DPI) de las medidas
            Child = new Image
            {
                Source = _item.Icon,
                Width = TrayMetrics.Icon,
                Height = TrayMetrics.Icon,
                Stretch = Stretch.Uniform,
                Opacity = GhostOpacity,
                IsHitTestVisible = false,
            },
        };
        _ghost.IsOpen = true;
    }

    private void MoveGhost(Point screen)
    {
        if (_ghost is null) return;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        _ghost.HorizontalOffset = screen.X / dpi.DpiScaleX - TrayMetrics.Icon / 2;
        _ghost.VerticalOffset = screen.Y / dpi.DpiScaleY - TrayMetrics.Icon / 2;
    }

    // Termina el arrastre (soltado o cancelado). Idempotente.
    private void FinishDrag()
    {
        if (!_dragging) return;
        _dragging = false;
        if (_ghost is not null)
        {
            _ghost.IsOpen = false;
            _ghost.Child = null;
            _ghost = null;
        }
        Opacity = 1;
        ToolTipService.SetIsEnabled(this, true);
        _owner.DragEnded(this);
    }

    // Rect de la celda en píxeles físicos de pantalla para Shell_NotifyIconGetRect (la app ancla su flyout ahí).
    private void UpdatePlacement()
    {
        if (!IsLoaded || PresentationSource.FromVisual(this) is null) return;
        Point topLeft = PointToScreen(new Point(0, 0));
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        _item.SetPlacement(new PixelRect(
            (int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y),
            (int)Math.Round(ActualWidth * dpi.DpiScaleX), (int)Math.Round(ActualHeight * dpi.DpiScaleY)));
    }
}
