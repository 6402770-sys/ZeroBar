using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ZeroBar.App.Tasks;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Tasks;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Widget de tareas (SPEC §Diseño → Tareas): una celda de 40 por app (fijadas primero), con la lista que arma <see cref="TasksModel"/>.
/// La barra lo comprime: <see cref="MeasureInfo"/> dice cuánto necesita, <c>BarController.Render</c> calcula el ajuste con
/// <see cref="ZoneLayout.FitTasks(BarGeometryInput, BarZone, double, TasksMeasure)"/> y se lo da a <see cref="ApplyFit"/>; lo que no
/// entra va a un botón de desborde con un popup. Un cambio de estado de las ventanas (título, parpadeo, ícono) se aplica en el
/// lugar; uno de estructura (botones que aparecen, desaparecen o se reordenan) lo aplica la barra en su próximo dibujo
/// (<see cref="Sync"/>), para no mostrar un cuadro con un ajuste viejo.
/// </summary>
internal sealed class TasksView : WidgetView
{
    // Columnas máximas del popup de desborde.
    private const int PopupColumns = 8;

    private readonly TasksModel _model;
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private Dictionary<string, TaskButtonView> _views = [];
    private IReadOnlyList<TaskButton> _all = [];
    private IReadOnlyList<TaskButton> _visible = [];
    private IReadOnlyList<TaskButton> _hidden = [];
    private TasksFit? _fit;

    private Border? _overflowButton;
    private TextBlock? _overflowGlyph;
    private Popup? _popup;
    private WrapPanel? _popupPanel;
    private PopupMotion? _popupMotion;
    private Border? _popupFrame;
    private bool _popupHeld;
    private long _popupClosedAt;

    // Vista previa de ventanas (T18): null si el ajuste está apagado (los botones llevan su tooltip de siempre).
    private readonly TaskPreviewController? _preview;

    public TasksView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        _model = context.Services.Tasks;
        if (WidgetOptions.TaskPreview(instance))
            _preview = new TaskPreviewController(_model, context.Services, this, key => _views.GetValueOrDefault(key));
        Child = _row;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        Apply(_model.Buttons);
    }

    /// <summary>Lo que necesita para <see cref="ZoneLayout.FitTasks(BarGeometryInput, BarZone, double, TasksMeasure)"/>: un botón por app, solo íconos.</summary>
    public TasksMeasure MeasureInfo => TaskMetrics.Measure(_all.Count);

    /// <summary>La vista previa de ventanas de este widget; null si el ajuste está apagado.</summary>
    internal TaskPreviewController? Preview => _preview;

    // ---- Arrastrar algo de otra ventana sobre un botón ----

    private readonly DragSpring _spring = new();

    /// <summary>Un arrastre entró al botón: si se queda, trae su ventana al frente (o muestra la vista previa si tiene varias).</summary>
    internal void FileDragEnter(TaskButtonView view)
    {
        _preview?.DragEnter(view);
        _spring.Start(DragSpring.Activate, () =>
        {
            if (!view.IsLoaded) return;
            TaskAction action = _model.DragHover(view.Button, view.CanPreview);
            if (action.Kind == TaskActionKind.Preview) _preview?.OpenForDrag(view);
            else if (action.Kind == TaskActionKind.Activate) _model.ActivateFromDrag(action.Handle);
        });
    }

    /// <summary>El arrastre salió del botón (o se canceló).</summary>
    internal void FileDragLeave()
    {
        _spring.Cancel();
        _preview?.DragLeave();
    }

    /// <summary>
    /// Toma la lista vigente del modelo (la barra lo llama en cada dibujo, antes de medir) y pone el chevron del desborde según el
    /// borde actual: la barra puede cambiar de borde sin recrear las vistas (mismo alto).
    /// </summary>
    public void Sync()
    {
        Apply(_model.Buttons);
        string glyph = OverflowGlyph();
        if (_overflowGlyph is not null && _overflowGlyph.Text != glyph) _overflowGlyph.Text = glyph;
    }

    /// <summary>Cuántos botones se ven y si el resto va al desborde. El mismo ajuste no hace nada.</summary>
    public void ApplyFit(TasksFit fit)
    {
        if (_fit == fit) return;
        _fit = fit;
        Rebuild(_all);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _model.Changed -= OnModelChanged;
        _model.Changed += OnModelChanged;
        _model.RectProvider = ButtonRectFor;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _model.Changed -= OnModelChanged;
        _spring.Cancel();
        EndDropPending();
        if (_model.RectProvider == (Func<long, PixelRect?>)ButtonRectFor) _model.RectProvider = null;
        _preview?.Shutdown();
        if (_popup is not null) _popup.IsOpen = false;
        SetPopupHeld(false);
    }

    private void OnModelChanged()
    {
        IReadOnlyList<TaskButton> buttons = _model.Buttons;
        if (SameStructure(buttons)) Apply(buttons);
        else Context.Services.RequestRender(); // la estructura la aplica Render (Sync) con el ajuste nuevo en la misma tanda
    }

    // ---- Estructura ----

    private (IReadOnlyList<TaskButton> Visible, IReadOnlyList<TaskButton> Hidden) SplitFor(IReadOnlyList<TaskButton> buttons) =>
        _fit is { } fit ? TaskMetrics.Split(buttons, fit) : (buttons, []);

    private bool SameStructure(IReadOnlyList<TaskButton> buttons)
    {
        var (visible, hidden) = SplitFor(buttons);
        return SameKeys(visible, _visible) && SameKeys(hidden, _hidden);
    }

    private static bool SameKeys(IReadOnlyList<TaskButton> a, IReadOnlyList<TaskButton> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Key != b[i].Key || a[i].PinIndex != b[i].PinIndex) return false;
        return true;
    }

    private void Apply(IReadOnlyList<TaskButton> buttons)
    {
        if (SameStructure(buttons)) UpdateInPlace(buttons);
        else Rebuild(buttons);
        _preview?.Refresh(buttons);
    }

    private void UpdateInPlace(IReadOnlyList<TaskButton> buttons)
    {
        _all = buttons;
        var (visible, hidden) = SplitFor(buttons);
        _visible = visible;
        _hidden = hidden;
        foreach (TaskButton b in visible)
            if (_views.TryGetValue(b.Key, out TaskButtonView? view)) view.Bind(b, _model.IconFor(b));
        if (_popupPanel is not null)
            foreach (TaskButtonView view in _popupPanel.Children.OfType<TaskButtonView>())
                if (hidden.FirstOrDefault(h => h.Key == view.Button.Key) is { } b) view.Bind(b, _model.IconFor(b));
    }

    private void Rebuild(IReadOnlyList<TaskButton> buttons)
    {
        _all = buttons;
        var (visible, hidden) = SplitFor(buttons);
        _visible = visible;
        _hidden = hidden;

        // FLIP: un arrastre en curso se corta (el orden cambió bajo el mouse) y se anota dónde se ve cada botón ahora.
        EndDropPending();
        foreach (TaskButtonView v in _views.Values) v.AbortDrag();
        var before = new Dictionary<string, double>(_views.Count, StringComparer.Ordinal);
        int old = 0;
        foreach (UIElement child in _row.Children)
        {
            if (child is TaskButtonView v) before[v.Button.Key] = old * TaskMetrics.Cell + v.Offset.X;
            old++;
        }

        var next = new Dictionary<string, TaskButtonView>(visible.Count, StringComparer.Ordinal);
        _row.Children.Clear();
        int j = 0;
        foreach (TaskButton b in visible)
        {
            bool reused = _views.TryGetValue(b.Key, out TaskButtonView? view);
            if (!reused) view = new TaskButtonView(_model, Context, inPopup: false, afterClick: null, owner: this);
            view!.Bind(b, _model.IconFor(b));
            Panel.SetZIndex(view, 0);
            if (reused && before.TryGetValue(b.Key, out double was)) view.FlipFrom(was - j * TaskMetrics.Cell);
            next[b.Key] = view;
            _row.Children.Add(view);
            j++;
        }
        _views = next;

        if (hidden.Count > 0)
        {
            _overflowButton ??= CreateOverflowButton();
            _row.Children.Add(_overflowButton);
            if (_popup is { IsOpen: true }) FillPopup();
        }
        else if (_popup is not null)
        {
            _popup.IsOpen = false;
        }
    }

    // ---- Reordenar arrastrando ----

    // Respaldo si el modelo no llega a reconstruir tras soltar (el movimiento no cambió nada): todo vuelve a su lugar.
    private static readonly TimeSpan DropFallback = TimeSpan.FromSeconds(1);
    private System.Windows.Threading.DispatcherTimer? _dropTimer;

    /// <summary>Se soltó un botón y se espera la reconstrucción del modelo: no se arrastra otro hasta entonces.</summary>
    public bool DropPending { get; private set; }

    /// <summary>Corre los botones entre <paramref name="origin"/> y <paramref name="target"/> una celda para abrir el hueco; el resto vuelve a 0.</summary>
    public void PreviewShift(TaskButtonView dragged, int origin, int target)
    {
        int i = 0;
        foreach (UIElement child in _row.Children)
        {
            if (child is TaskButtonView view && !ReferenceEquals(view, dragged))
                view.ShiftTo(PinList.DragShift(origin, target, i) * TaskMetrics.Cell);
            i++;
        }
    }

    /// <summary>Todos los botones (menos <paramref name="except"/>) vuelven a su lugar.</summary>
    public void ResetShifts(TaskButtonView? except)
    {
        foreach (UIElement child in _row.Children)
            if (child is TaskButtonView view && !ReferenceEquals(view, except)) view.ShiftTo(0);
    }

    public void BeginDropPending()
    {
        DropPending = true;
        _dropTimer ??= CreateDropTimer();
        _dropTimer.Interval = DropFallback;
        _dropTimer.Stop();
        _dropTimer.Start();
    }

    private System.Windows.Threading.DispatcherTimer CreateDropTimer()
    {
        var timer = new System.Windows.Threading.DispatcherTimer();
        timer.Tick += (_, _) =>
        {
            if (!DropPending) { timer.Stop(); return; }
            EndDropPending();
            ResetShifts(null); // nunca llegó la reconstrucción: el soltado no cambió nada
        };
        return timer;
    }

    private void EndDropPending()
    {
        DropPending = false;
        _dropTimer?.Stop();
    }

    // ---- Desborde ----

    private Border CreateOverflowButton()
    {
        var glyph = _overflowGlyph = Cells.Glyph(OverflowGlyph(), 12);
        var button = new Border
        {
            Width = TaskMetrics.Overflow,
            Height = Context.CellHeight,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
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

    // Chevron hacia donde se abre el popup: arriba si la barra está abajo, abajo si está arriba.
    private string OverflowGlyph() => Context.Services.Edge() == BarEdge.Bottom ? "" : "";

    private void ToggleOverflow()
    {
        if (_overflowButton is null) return;
        _preview?.Dismiss();
        // Con StaysOpen = false un clic en el botón con el popup abierto lo cierra al apretar y, al soltar, lo volvería a abrir.
        if (_popup is { IsOpen: false } && Environment.TickCount64 - _popupClosedAt < 250) return;
        if (_popup is { IsOpen: true })
        {
            _popup.IsOpen = false;
            return;
        }

        EnsurePopup();
        FillPopup();
        bool above = Context.Services.Edge() == BarEdge.Bottom;
        _popup!.Placement = above ? PlacementMode.Top : PlacementMode.Bottom;
        // El marco lleva PopupMotion.Slack de margen transparente hacia la barra (lugar del desplazamiento): se descuenta para que quede pegado como antes.
        _popup.VerticalOffset = above ? PopupMotion.Slack : -PopupMotion.Slack;
        // Como el menú del área vacía: sin la barra en primer plano el popup no se cierra con Esc ni con un clic afuera.
        Context.Services.BringBarToForeground();
        BarResources.ApplyFlyoutBackground(_popupFrame!, WidgetTypes.Tasks); // la opacidad propia puede haber cambiado desde la última vez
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
        BarResources.ApplyFlyoutBackground(frame, WidgetTypes.Tasks);
        frame.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        TextElement.SetFontFamily(frame, Cells.TextFont);
        TextElement.SetFontSize(frame, 13);
        frame.SetResourceReference(TextElement.ForegroundProperty, BarResources.Text);

        _popup = new Popup
        {
            StaysOpen = false,
            AllowsTransparency = true,
            PlacementTarget = _overflowButton,
            Child = frame,
        };
        _popupFrame = frame;
        var motion = _popupMotion = new PopupMotion(frame); // aparición con fundido y desplazamiento; el cierre es instantáneo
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
        _popupPanel.Children.Clear();
        _popupPanel.Width = Math.Min(_hidden.Count, PopupColumns) * TaskMetrics.Cell;
        foreach (TaskButton b in _hidden)
        {
            var view = new TaskButtonView(_model, Context, inPopup: true, afterClick: () => { if (_popup is not null) _popup.IsOpen = false; });
            view.Bind(b, _model.IconFor(b));
            _popupPanel.Children.Add(view);
        }
    }

    // Una sola retención por popup aunque Opened/Closed se repitan.
    private void SetPopupHeld(bool held)
    {
        if (_popupHeld == held) return;
        _popupHeld = held;
        Context.Services.HoldBar(held);
    }

    // ---- Animación de minimizar ----

    /// <summary>Rect en píxeles físicos de pantalla del botón que tiene la ventana <paramref name="handle"/> (o del de desborde si está escondido).</summary>
    private PixelRect? ButtonRectFor(long handle)
    {
        TaskButton? button = _all.FirstOrDefault(b => b.Windows.Any(w => w.Handle == handle));
        if (button is null) return null;
        FrameworkElement? target = _views.TryGetValue(button.Key, out TaskButtonView? view) ? view : _overflowButton;
        if (target is null || !target.IsLoaded || PresentationSource.FromVisual(target) is null) return null;
        Point topLeft = target.PointToScreen(new Point(0, 0));
        DpiScale dpi = VisualTreeHelper.GetDpi(target);
        return new PixelRect(
            (int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y),
            (int)Math.Round(target.ActualWidth * dpi.DpiScaleX), (int)Math.Round(target.ActualHeight * dpi.DpiScaleY));
    }
}

/// <summary>
/// Un botón de tareas: celda de 40 × alto con el ícono de 24 y una raya de 16 × 3 abajo (acento si la app está en primer plano, gris si
/// está abierta, naranja si pide atención). Clic izquierdo, del medio y Mayús+clic; clic derecho con menú; se arrastran para
/// reordenarlas (las abiertas sin fijar también, y soltadas entre las fijadas se fijan). Un arrastre de otra ventana que se queda encima
/// trae la app al frente, y los archivos soltados se abren con ella. Todo lo que cambia (estado, título, ícono) se actualiza en el lugar con <see cref="Bind"/>.
/// </summary>
internal sealed class TaskButtonView : Border
{
    private static readonly Brush Orange = Frozen(Color.FromRgb(0xF7, 0x63, 0x0C));

    private readonly TasksModel _model;
    private readonly WidgetServices _services;
    private readonly bool _inPopup;
    private readonly Action? _afterClick;
    private readonly Image _icon;
    private readonly Border _placeholder;
    private readonly Border _stripe;
    private readonly TranslateTransform _drag = new();

    private TaskButton _button = null!;
    private readonly PressVisual _press;
    private bool _pressed, _dragging, _middlePressed, _menuHeld;
    private double _startX;
    private string? _stripeKey;
    private readonly TasksView? _owner; // la fila que coordina quién se corre al arrastrar (null en el popup)
    private double _shiftTarget; // a dónde va el desplazamiento; NaN = lo mueve el arrastre directo
    private int _lastTarget;

    public TaskButtonView(TasksModel model, WidgetContext context, bool inPopup, Action? afterClick, TasksView? owner = null)
    {
        _owner = owner;
        _model = model;
        _services = context.Services;
        _inPopup = inPopup;
        _afterClick = afterClick;

        Width = TaskMetrics.Cell;
        Height = context.CellHeight;
        CornerRadius = new CornerRadius(6);
        Background = Brushes.Transparent; // no nulo: así recibe el mouse
        AllowDrop = owner is not null; // el popup de desborde no se puede abrir durante un arrastre
        VerticalAlignment = VerticalAlignment.Center;
        UseLayoutRounding = true;
        RenderTransform = _drag;
        // Hover y apretado (fondo + ícono achicado). La app activa mantiene el fondo de hover; apretado manda sobre ambos.
        _press = new PressVisual(this, PressStyle.Icon, paintBackground: true, () => _button is { IsActive: true });

        _icon = new Image
        {
            Width = TaskMetrics.Icon,
            Height = TaskMetrics.Icon,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        RenderOptions.SetBitmapScalingMode(_icon, BitmapScalingMode.HighQuality);
        _placeholder = Cells.Box(TaskMetrics.Icon, 4, BarResources.Gray);
        _placeholder.HorizontalAlignment = HorizontalAlignment.Center;
        _placeholder.VerticalAlignment = VerticalAlignment.Center;
        _stripe = Cells.Bar(16, 3, 1.5, BarResources.Gray);
        _stripe.HorizontalAlignment = HorizontalAlignment.Center;
        _stripe.VerticalAlignment = VerticalAlignment.Bottom;
        _stripe.Margin = new Thickness(0, 0, 0, 2); // a 2 px del borde inferior de la celda

        var content = new Grid { IsHitTestVisible = false };
        content.Children.Add(_placeholder);
        content.Children.Add(_icon);
        content.Children.Add(_stripe);
        Child = content;
    }

    public TaskButton Button => _button;

    /// <summary>Este botón muestra la vista previa de ventanas en lugar del tooltip: es de la fila (no del desborde), tiene ventanas y el ajuste está encendido.</summary>
    internal bool CanPreview => PreviewEnabledFor(_button);

    private bool PreviewEnabledFor(TaskButton? button) => !_inPopup && _owner?.Preview is not null && button is { Windows.Count: > 0 };

    /// <summary>Apretado, arrastrando o con el menú abierto: no es momento de abrir la vista previa.</summary>
    internal bool PreviewBlocked => _pressed || _dragging || _middlePressed || _menuHeld || _menuPending;

    /// <summary>Pone el estado vigente del botón (ícono, raya, tooltip, fondo). Si cambia la fijada que se estaba arrastrando, corta el arrastre.</summary>
    public void Bind(TaskButton button, ImageSource? icon)
    {
        if (_dragging && _button is not null && _button.Key != button.Key) CancelDrag();
        _button = button;

        if (!ReferenceEquals(_icon.Source, icon)) _icon.Source = icon;
        _icon.Visibility = icon is null ? Visibility.Hidden : Visibility.Visible;
        _placeholder.Visibility = icon is null ? Visibility.Visible : Visibility.Hidden;

        _stripe.Visibility = button.IsRunning ? Visibility.Visible : Visibility.Hidden;
        string key = button.IsFlashing ? "flash" : button.IsActive ? BarResources.Accent : BarResources.Gray;
        if (_stripeKey != key)
        {
            _stripeKey = key;
            if (key == "flash") _stripe.Background = Orange;
            else _stripe.SetResourceReference(Border.BackgroundProperty, key);
        }

        string tip = PreviewEnabledFor(button) ? "" : button.ToolTip; // con vista previa no hay tooltip (la reemplaza)
        if ((ToolTip as string ?? "") != tip) ToolTip = tip.Length == 0 ? null : tip;
        UpdateBackground();
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void UpdateBackground() => _press.Refresh();

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _press.SetOver(true);
        _owner?.Preview?.HoverEnter(this);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _press.Leave();
        _owner?.Preview?.HoverLeave(this);
    }

    // ---- Arrastrar algo de otra ventana encima ----

    private IReadOnlyList<FileOpen> _dropPlan = []; // qué se abre si se suelta acá; se arma una vez al entrar (leer los datos cruza de proceso)

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        _dropPlan = [];
        if (DragPayload.IsOwnWidget(e.Data)) return;
        _dropPlan = TasksModel.PlanDrop(_button, DragPayload.Files(e.Data));
        e.Effects = DragPayload.EffectFor(e, _dropPlan.Count > 0);
        _press.SetOver(true);
        _owner?.FileDragEnter(this);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Handled = true;
        e.Effects = DragPayload.EffectFor(e, _dropPlan.Count > 0);
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        e.Handled = true;
        EndFileDrag();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Handled = true;
        IReadOnlyList<FileOpen> plan = _dropPlan;
        e.Effects = DragPayload.EffectFor(e, plan.Count > 0);
        EndFileDrag();
        _owner?.Preview?.Dismiss();
        if (e.Effects != DragDropEffects.None) _model.OpenDropped(plan);
    }

    private void EndFileDrag()
    {
        _dropPlan = [];
        _press.Leave();
        _owner?.FileDragLeave();
    }

    // ---- Clics y arrastre ----

    // Un botón se arrastra solo si está en su lugar de la fila: mismo índice que en la lista completa (no en el popup, ni el botón
    // activo que sube del desborde al último lugar visible).
    private bool CanDrag
    {
        get
        {
            if (_inPopup || Parent is not Panel row || _owner?.DropPending == true) return false;
            int index = row.Children.IndexOf(this);
            IReadOnlyList<TaskButton> all = _model.Buttons;
            return index >= 0 && index < all.Count && all[index].Key == _button.Key;
        }
    }

    // Botones de tareas visibles en la fila (sin el de desborde).
    private static int VisibleCount(Panel row) => row.Children.OfType<TaskButtonView>().Count();

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _owner?.Preview?.Dismiss();
        _pressed = true;
        _dragging = false;
        if (CanDrag && Parent is Panel row) _startX = e.GetPosition(row).X;
        CaptureMouse();
        e.Handled = true;
        _press.SetDown(true); // solo visual: el ícono se achica; el arrastre y el clic siguen su lógica
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressed && IsMouseCaptured && !_dragging) _press.Track(e.GetPosition(this)); // con captura no hay Enter/Leave
        if (!_pressed || !IsMouseCaptured || !CanDrag || Parent is not Panel row) return;
        double dx = e.GetPosition(row).X - _startX;
        if (!_dragging)
        {
            if (Math.Abs(dx) < SystemParameters.MinimumHorizontalDragDistance) return;
            _dragging = true;
            _owner?.Preview?.Dismiss();
            _press.Suppressed = true; // al empezar a arrastrar el ícono vuelve a escala 1 al instante
            Panel.SetZIndex(this, 1);
            Motion.Set(_drag, TranslateTransform.XProperty, _drag.X); // corta una animación en curso: de acá en más X va directo
            _shiftTarget = double.NaN;
            _lastTarget = row.Children.IndexOf(this);
        }
        // Fijada: dentro de la zona de las fijadas. Abierta: de la fila entera hasta el último botón visible (no sobre el de desborde).
        int origin = row.Children.IndexOf(this);
        double slot = origin * TaskMetrics.Cell;
        int pinned = PinnedCount();
        int visibleOpen = VisibleCount(row) - pinned;
        int lastIndex = _button.IsPinned ? pinned - 1 : VisibleCount(row) - 1;
        double max = lastIndex * TaskMetrics.Cell;
        _drag.X = Math.Clamp(dx, -slot, Math.Max(-slot, max - slot));

        // Los botones del medio abren el hueco donde va a caer este (solo cuando cambia el destino).
        int target = PinList.DragSlot(_button.IsPinned, slot + TaskMetrics.Cell / 2 + _drag.X, TaskMetrics.Cell, pinned, visibleOpen);
        if (target != _lastTarget)
        {
            _lastTarget = target;
            _owner?.PreviewShift(this, origin, target);
        }
    }

    // ---- Desplazamiento animado (arrastre, hueco y FLIP comparten la misma transformación) ----

    internal TranslateTransform Offset => _drag;

    /// <summary>Anima el desplazamiento a <paramref name="to"/>; no reinicia nada si ya va para ahí.</summary>
    internal void ShiftTo(double to)
    {
        if (_shiftTarget == to) return;
        _shiftTarget = to;
        Motion.Animate(_drag, TranslateTransform.XProperty, to, Motion.ReleaseMs, Motion.EaseOut, done: () =>
        {
            if (to == 0 && !_dragging && _owner?.DropPending != true) Panel.SetZIndex(this, 0);
        });
    }

    /// <summary>Tras una reconstrucción: parte de <paramref name="offset"/> (donde se veía) y vuelve a 0, para que el cambio de lugar no salte.</summary>
    internal void FlipFrom(double offset)
    {
        _shiftTarget = 0;
        if (Math.Abs(offset) <= 0.5)
        {
            Motion.Set(_drag, TranslateTransform.XProperty, 0);
            return;
        }
        Motion.Set(_drag, TranslateTransform.XProperty, offset);
        Motion.Animate(_drag, TranslateTransform.XProperty, 0, Motion.ReleaseMs, Motion.EaseOut);
    }

    /// <summary>Corta el arrastre en curso (la fila cambió de orden) y suelta el mouse.</summary>
    internal void AbortDrag()
    {
        if (!_dragging) return;
        CancelDrag();
        _pressed = false;
        _press.SetDown(false);
        ReleaseMouseCapture();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;
        _pressed = false;
        _press.SetDown(false);
        bool wasDragging = _dragging;
        int slotIndex = Parent is Panel row ? row.Children.IndexOf(this) : 0;
        int visibleOpen = Parent is Panel row2 ? VisibleCount(row2) - PinnedCount() : 0;
        double center = slotIndex * TaskMetrics.Cell + TaskMetrics.Cell / 2 + _drag.X;
        bool inside = new Rect(RenderSize).Contains(e.GetPosition(this));
        _dragging = false; // antes de soltar el mouse: OnLostMouseCapture no debe cancelar un soltado válido
        ReleaseMouseCapture();
        e.Handled = true;

        if (wasDragging)
        {
            CompleteDrop(slotIndex, center, visibleOpen);
        }
        else if (inside)
        {
            _model.Click(_button, NativeWindow.IsShiftDown() ? TaskClick.ShiftPrimary : TaskClick.Primary);
            _afterClick?.Invoke();
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Middle) return;
        _owner?.Preview?.Dismiss();
        _middlePressed = true;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton != MouseButton.Middle || !_middlePressed) return;
        _middlePressed = false;
        bool inside = new Rect(RenderSize).Contains(e.GetPosition(this));
        ReleaseMouseCapture();
        e.Handled = true;
        if (!inside) return;
        _model.Click(_button, TaskClick.Middle);
        _afterClick?.Invoke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _pressed = false;
        _press.SetDown(false);
        _middlePressed = false;
        if (_dragging) CancelDrag();
    }

    // Soltó un arrastre: el botón se desliza al lugar destino (sin volver al origen) y recién después se le pide el cambio al modelo.
    private void CompleteDrop(int origin, double center, int visibleOpen)
    {
        int pinned = PinnedCount();
        int target = PinList.DragSlot(_button.IsPinned, center, TaskMetrics.Cell, pinned, visibleOpen);
        Action? commit = null;
        if (_button.IsPinned)
        {
            if (target != _button.PinIndex) commit = () => _model.MovePin(_button.PinIndex, target);
        }
        else
        {
            var (toPinned, index) = PinList.OpenDragTarget(center, TaskMetrics.Cell, pinned, visibleOpen);
            TaskButton button = _button;
            if (toPinned)
            {
                if (TaskActions.LaunchTarget(button) is not null) commit = () => _model.PinAt(button, index);
            }
            else if (target != origin)
            {
                commit = () => _model.MoveOpen(origin - pinned, index);
            }
        }

        if (commit is null)
        {
            target = origin; // sin cambio: todo vuelve a su lugar
        }
        _lastTarget = target;
        _owner?.PreviewShift(this, origin, target);
        ShiftTo((target - origin) * TaskMetrics.Cell);
        if (commit is null) return;
        _owner?.BeginDropPending(); // antes del modelo: la reconstrucción lo da por cumplido
        commit();
    }

    // Se cortó el arrastre (perdió el mouse, cambió el botón): todo vuelve a su lugar con animación.
    private void CancelDrag()
    {
        _dragging = false;
        _owner?.ResetShifts(this);
        ShiftTo(0);
    }

    private int PinnedCount() => _model.Buttons.Count(b => b.IsPinned);

    // ---- Menú ----

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        e.Handled = true; // el widget maneja su menú: que no suba al del área vacía
        OpenMenu();
    }

    /// <summary>Lo más que se espera a la jump list antes de abrir el menú sin ella (la lectura sigue y queda en caché).</summary>
    private static readonly TimeSpan JumpListWait = TimeSpan.FromMilliseconds(150);

    private bool _menuPending;

    // La jump list casi siempre sale de la caché (tarea ya completada); si hay que leerla, se espera hasta 150 ms.
    private async void OpenMenu()
    {
        if (_menuPending) return;
        _menuPending = true;
        _owner?.Preview?.Dismiss();
        try
        {
            TaskButton button = _button;
            Task<JumpList> pending = _model.JumpListFor(button);
            if (!pending.IsCompleted) await Task.WhenAny(pending, Task.Delay(JumpListWait));
            JumpList jumpList = pending.IsCompletedSuccessfully ? pending.Result : JumpList.Empty;
            if (!IsLoaded) return;
            ShowMenu(button, jumpList);
        }
        catch (Exception ex) { Log.Error("tareas: no se pudo abrir el menú", ex); }
        finally { _menuPending = false; }
    }

    private void ShowMenu(TaskButton button, JumpList jumpList)
    {
        IReadOnlyList<TaskMenuItem> items = TaskActions.MenuFor(button);
        IReadOnlyList<JumpListRow> rows = JumpListMenu.Rows(jumpList);
        if (items.Count == 0 && rows.Count == 0) return;

        // FontFamily/FontSize explícitos: no heredar nada de la barra.
        var menu = new ContextMenu { FontFamily = Cells.TextFont, FontSize = 14, PlacementTarget = this, Placement = PlacementMode.MousePoint };
        menu.Opened += (_, _) => SetMenuHeld(true);
        menu.Closed += (_, _) => SetMenuHeld(false);
        // Como Windows 11: arriba la jump list (encabezado por categoría, entradas y separadores de la app) y una línea.
        foreach (JumpListRow row in rows)
        {
            switch (row.Kind)
            {
                case JumpListRowKind.Header:
                    // Deshabilitado = no se puede clickear ni enfocar con el teclado; el estilo es el de un ítem deshabilitado.
                    menu.Items.Add(new MenuItem { Header = CategoryHeader(row.Category), IsEnabled = false });
                    break;
                case JumpListRowKind.Separator:
                    menu.Items.Add(new Separator());
                    break;
                case JumpListRowKind.Item when row.Item is { } jumpItem:
                    var entry = new MenuItem { Header = jumpItem.Title.Replace("_", "__"), Icon = JumpListIcon(jumpItem, button) };
                    entry.Click += (_, _) => _model.Launch(jumpItem);
                    menu.Items.Add(entry);
                    break;
            }
        }
        if (rows.Count > 0 && items.Count > 0) menu.Items.Add(new Separator());
        for (int i = 0; i < items.Count; i++)
        {
            TaskMenuItem item = items[i];
            var entry = new MenuItem { Header = Header(item, button), Icon = MenuIcon(item, button) };
            entry.Click += (_, _) => _model.Execute(button, item);
            menu.Items.Add(entry);
            // Como Windows 11: el nombre de la app, una línea y después las demás.
            if (item == TaskMenuItem.OpenApp && i < items.Count - 1) menu.Items.Add(new Separator());
        }
        // Como el menú del área vacía: sin la barra en primer plano el menú no se cierra con Esc ni con un clic afuera.
        _services.BringBarToForeground();
        menu.IsOpen = true;
    }

    // Una sola retención por menú aunque Opened/Closed se repitan.
    private void SetMenuHeld(bool held)
    {
        if (_menuHeld == held) return;
        _menuHeld = held;
        _services.HoldBar(held);
    }

    private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";

    /// <summary>Ícono del ítem: el del botón (16 px) para el nombre de la app; un glifo de Segoe Fluent Icons para el resto.</summary>
    private object? MenuIcon(TaskMenuItem item, TaskButton button)
    {
        string? glyph = item switch
        {
            TaskMenuItem.Pin => "",
            TaskMenuItem.Unpin => "",
            TaskMenuItem.EndTask => "",
            TaskMenuItem.CloseWindow or TaskMenuItem.CloseAll => "",
            _ => null,
        };
        if (glyph is not null) return new TextBlock { Text = glyph, FontFamily = new FontFamily(IconFont), FontSize = 16 };
        if (item != TaskMenuItem.OpenApp || _model.IconFor(button) is not { } source) return null;
        var image = new Image { Source = source, Width = 16, Height = 16, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private static string CategoryHeader(JumpListCategory category) =>
        category.Kind == JumpListFileCategoryKind.Tasks || category.Name.Length == 0
            ? L.T("Tareas", "Tasks")
            : category.Name.Replace("_", "__");

    // El de la entrada; si no tiene (o su imagen no se encontró), el de la app, no uno genérico.
    private Image? JumpListIcon(JumpListItem item, TaskButton button)
    {
        if ((_model.IconFor(item) ?? _model.IconFor(button)) is not { } source) return null;
        var image = new Image { Source = source, Width = TasksModel.JumpListIconSize, Height = TasksModel.JumpListIconSize, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    // "_" marca una tecla de acceso en el Header de un MenuItem: en el nombre de la app va duplicado para verse tal cual.
    private static string Header(TaskMenuItem item, TaskButton button) => item switch
    {
        TaskMenuItem.OpenApp => button.Name.Length > 0 ? button.Name.Replace("_", "__") : L.T("Abrir", "Open"),
        TaskMenuItem.Pin => L.T("Fijar a la barra", "Pin to the bar"),
        TaskMenuItem.Unpin => L.T("Desfijar de la barra", "Unpin from the bar"),
        TaskMenuItem.EndTask => L.T("Finalizar tarea", "End task"),
        TaskMenuItem.CloseWindow => L.T("Cerrar ventana", "Close window"),
        TaskMenuItem.CloseAll => L.T("Cerrar todas las ventanas", "Close all windows"),
        _ => item.ToString(),
    };
}
