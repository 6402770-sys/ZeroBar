using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Tasks;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Tasks;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Vista previa de ventanas de un widget de Tareas (T18): al dejar el mouse sobre un botón con ventanas abiertas muestra un panel con una
/// tarjeta por ventana (miniatura en vivo de DWM, ícono, título y una × al pasar el mouse) en lugar del tooltip. Uno por <see cref="TasksView"/>,
/// compartido por sus botones.
/// <list type="bullet">
/// <item>Se abre tras <see cref="ShowDelay"/> con el mouse quieto sobre un botón; con el panel abierto, entrar a otro botón con ventanas
/// cambia el contenido al instante. Se cierra <see cref="HideDelay"/> después de salir del botón y del panel (volver a cualquiera lo
/// cancela), y de inmediato con clic, arrastre, menú o al descargarse la vista (<see cref="Dismiss"/>, <see cref="Shutdown"/>).</item>
/// <item>Mientras está abierto retiene la barra (<see cref="WidgetServices.HoldBar"/>, una vez por apertura).</item>
/// <item>Sin timers de sondeo: solo los dos de un disparo de arriba; DWM se encarga de refrescar las miniaturas.</item>
/// </list>
/// </summary>
internal sealed class TaskPreviewController
{
    private static readonly TimeSpan ShowDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(300);

    private readonly TasksModel _model;
    private readonly WidgetServices _services;
    private readonly FrameworkElement _row;
    private readonly Func<string, TaskButtonView?> _viewOf;

    private TaskPreviewWindow? _window;
    private DispatcherTimer? _showTimer, _hideTimer;
    private TaskButtonView? _candidate;
    private string? _currentKey;
    private bool _held;

    /// <param name="row">El widget de tareas: su alto es el de la barra (de ahí sale dónde está el borde de la barra).</param>
    /// <param name="viewOf">La vista visible (no la del desborde) de un botón por su clave, o null.</param>
    public TaskPreviewController(TasksModel model, WidgetServices services, FrameworkElement row, Func<string, TaskButtonView?> viewOf)
    {
        _model = model;
        _services = services;
        _row = row;
        _viewOf = viewOf;
    }

    public bool IsOpen => _currentKey is not null;

    /// <summary>El mouse entró a <paramref name="view"/>. Abierto: cambia el contenido ya; cerrado: arma la espera.</summary>
    public void HoverEnter(TaskButtonView view)
    {
        _hideTimer?.Stop();
        if (!view.CanPreview)
        {
            // Sin ventanas: ese botón lleva su tooltip y el panel (si había) se va como al salir de cualquier botón.
            _candidate = null;
            _showTimer?.Stop();
            if (IsOpen) StartHide();
            return;
        }
        if (IsOpen)
        {
            if (_currentKey != view.Button.Key) Open(view);
            return;
        }
        _candidate = view;
        StartTimer(ref _showTimer, ShowDelay, OnShowTick);
    }

    /// <summary>El mouse salió de <paramref name="view"/>.</summary>
    public void HoverLeave(TaskButtonView view)
    {
        if (ReferenceEquals(_candidate, view))
        {
            _candidate = null;
            _showTimer?.Stop();
        }
        if (IsOpen && _currentKey == view.Button.Key) StartHide();
    }

    /// <summary>Un arrastre de otra ventana entró a <paramref name="view"/>. Abierto: cambia a ese botón si tiene varias ventanas; si no, se va.</summary>
    public void DragEnter(TaskButtonView view)
    {
        _candidate = null;
        _showTimer?.Stop();
        _hideTimer?.Stop();
        if (!IsOpen || _currentKey == view.Button.Key) return;
        if (view.CanPreview && view.Button.Windows.Count > 1) Open(view);
        else StartHide();
    }

    public void DragLeave()
    {
        if (IsOpen) StartHide();
    }

    /// <summary>Un arrastre se quedó sobre un botón con varias ventanas: muestra el panel para elegir en cuál soltar.</summary>
    public void OpenForDrag(TaskButtonView view)
    {
        if (_currentKey != view.Button.Key) Open(view); // ya abierto al pasar desde otro botón: no se rearma
    }

    /// <summary>Cierra ya y cancela lo que estaba en espera (clic, arrastre, menú).</summary>
    public void Dismiss()
    {
        _candidate = null;
        _showTimer?.Stop();
        _hideTimer?.Stop();
        if (_currentKey is null) return;
        _currentKey = null;
        _window?.HidePanel();
        SetHeld(false);
    }

    /// <summary>La vista se descargó: cierra y destruye la ventana (se recrea si hace falta).</summary>
    public void Shutdown()
    {
        Dismiss();
        _window?.Destroy();
        _window = null;
    }

    /// <summary>
    /// La lista de botones cambió (la llama la vista tras aplicarla). Si el mostrado ya no tiene ventanas o no está visible, cierra; si
    /// cambiaron sus ventanas, rearma el contenido; si solo cambiaron los títulos, los actualiza en el lugar.
    /// </summary>
    public void Refresh(IReadOnlyList<TaskButton> buttons)
    {
        if (_currentKey is not { } key || _window is null) return;
        TaskButton? button = buttons.FirstOrDefault(b => b.Key == key);
        TaskButtonView? view = _viewOf(key);
        if (button is null || button.Windows.Count == 0 || view is null)
        {
            Dismiss();
            return;
        }
        if (_window.SameWindows(button)) _window.UpdateTitles(button);
        else Open(view);
    }

    private void OnShowTick()
    {
        _showTimer?.Stop();
        TaskButtonView? view = _candidate;
        _candidate = null;
        if (view is null || IsOpen || !view.IsLoaded || !view.IsMouseOver || !view.CanPreview || view.PreviewBlocked) return;
        Open(view);
    }

    private void OnHideTick()
    {
        _hideTimer?.Stop();
        Dismiss();
    }

    private void StartHide() => StartTimer(ref _hideTimer, HideDelay, OnHideTick);

    // Un disparo: se rearma desde cero cada vez.
    private static void StartTimer(ref DispatcherTimer? timer, TimeSpan interval, Action tick)
    {
        if (timer is null)
        {
            timer = new DispatcherTimer();
            DispatcherTimer created = timer;
            created.Tick += (_, _) => tick();
        }
        timer.Stop();
        timer.Interval = interval;
        timer.Start();
    }

    private void Open(TaskButtonView view)
    {
        try
        {
            TaskButton button = view.Button;
            if (button.Windows.Count == 0 || !view.IsLoaded || PresentationSource.FromVisual(view) is null) return;
            _window ??= CreateWindow();

            DpiScale dpi = VisualTreeHelper.GetDpi(view);
            Point topLeft = view.PointToScreen(new Point(0, 0));
            int centerX = (int)Math.Round(topLeft.X + view.ActualWidth * dpi.DpiScaleX / 2);
            Point barTop = _row.PointToScreen(new Point(0, 0));
            var bar = new PixelRect(
                (int)Math.Round(barTop.X), (int)Math.Round(barTop.Y),
                (int)Math.Round(_row.ActualWidth * dpi.DpiScaleX), (int)Math.Round(_row.ActualHeight * dpi.DpiScaleY));
            System.Drawing.Rectangle wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(centerX, bar.Y + bar.Height / 2)).WorkingArea;
            var work = new PixelRect(wa.Left, wa.Top, wa.Width, wa.Height);

            bool above = _services.Edge() == BarEdge.Bottom;
            _currentKey = button.Key;
            SetHeld(true);
            _window.Present(button, _model.IconFor(button), centerX, bar, work, above, dpi.DpiScaleX);
        }
        catch (Exception ex)
        {
            Log.Error("tareas: no se pudo mostrar la vista previa", ex);
            Dismiss();
        }
    }

    private TaskPreviewWindow CreateWindow()
    {
        var window = new TaskPreviewWindow();
        window.ActivateRequested += handle =>
        {
            _model.ActivateWindow(handle);
            Dismiss();
        };
        window.DragActivateRequested += handle =>
        {
            _model.ActivateFromDrag(handle);
            Dismiss();
        };
        window.CloseRequested += handle => _model.CloseWindow(handle); // el panel se queda; la tarjeta se va con la próxima actualización
        window.PointerEntered += () => _hideTimer?.Stop();
        window.PointerLeft += () =>
        {
            if (IsOpen) StartHide();
        };
        return window;
    }

    // Una sola retención por apertura aunque Open se repita al cambiar de botón.
    private void SetHeld(bool held)
    {
        if (_held == held) return;
        _held = held;
        _services.HoldBar(held);
    }
}

/// <summary>
/// El panel de <see cref="TaskPreviewController"/>: una ventana de WPF <b>opaca</b> (no <c>AllowsTransparency</c>: DWM no compone bien
/// miniaturas sobre ventanas en capas, y un <c>Popup</c> transparente lo es), sin marco, siempre arriba y que nunca toma el foco
/// (<c>WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW</c>, <c>ShowActivated = false</c>). Esquinas redondeadas de Windows 11 (<see cref="Glass.ApplyRoundedFrame"/>)
/// y el marco de los flyouts dibujado por WPF. Se crea una vez y se reusa (ocultar / mostrar); sin animación de entrada: la opacidad no
/// funciona en ventanas que no son en capas.
/// <para>
/// Se ubica en píxeles físicos (<see cref="PreviewLayout.Place"/> + <c>SetWindowPos</c>), como las otras ventanas de la barra. Las
/// miniaturas (<see cref="WindowThumbnail"/>) se registran después de mostrarla y de armar el layout, y se desregistran al cambiar el
/// contenido y al ocultarla.
/// </para>
/// </summary>
internal sealed class TaskPreviewWindow : Window
{
    private static readonly Brush CloseHover = FrozenBrush(Color.FromRgb(0xC4, 0x2B, 0x1C));

    private sealed class Card
    {
        public required long Handle { get; init; }
        public required bool IsMinimized { get; init; }
        public required TextBlock Title { get; init; }
        public Border? Slot { get; init; }
        public Image? SlotIcon { get; init; }
    }

    private readonly Border _frame;
    private readonly List<Card> _cards = [];
    private readonly List<WindowThumbnail> _thumbnails = [];
    private nint _hwnd;

    public TaskPreviewWindow()
    {
        Title = "ZeroBar (vista previa)";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        AllowsTransparency = false;
        Focusable = false;
        UseLayoutRounding = true;
        SizeToContent = SizeToContent.Manual;
        WindowStartupLocation = WindowStartupLocation.Manual;
        // Detrás del marco redondeado: el color del flyout (opaco), así las esquinas no muestran negro.
        SetResourceReference(BackgroundProperty, BarResources.FlyoutOpaque);

        _frame = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(PanelBorder),
            Padding = new Thickness(PreviewLayout.PanelPadding),
            UseLayoutRounding = true,
        };
        _frame.SetResourceReference(Border.BackgroundProperty, BarResources.FlyoutOpaque);
        _frame.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        TextElement.SetFontFamily(_frame, Cells.TextFont);
        TextElement.SetFontSize(_frame, 12);
        _frame.SetResourceReference(TextElement.ForegroundProperty, BarResources.Text);
        Content = _frame;

        MouseEnter += (_, _) => PointerEntered?.Invoke();
        MouseLeave += (_, _) => PointerLeft?.Invoke();

        // Un arrastre de otra ventana: el panel no acepta nada, solo se elige una tarjeta quedándose encima. Al pasar de un elemento a otro
        // WPF avisa la salida y la entrada juntas, así que la espera de cierre no llega a correr.
        AllowDrop = true;
        PreviewDragEnter += (_, _) => PointerEntered?.Invoke();
        PreviewDragLeave += (_, _) => PointerLeft?.Invoke();
        DragEnter += RejectDrop;
        DragOver += RejectDrop;
    }

    private static void RejectDrop(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private readonly DragSpring _spring = new();

    private const double PanelBorder = 1;

    /// <summary>Clic en una tarjeta: activar esa ventana.</summary>
    public event Action<long>? ActivateRequested;

    /// <summary>Un arrastre de otra ventana se quedó sobre una tarjeta: activar esa ventana.</summary>
    public event Action<long>? DragActivateRequested;

    /// <summary>Clic en la × de una tarjeta: cerrar esa ventana.</summary>
    public event Action<long>? CloseRequested;

    public event Action? PointerEntered;
    public event Action? PointerLeft;

    private static Brush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    // Crea el hwnd sin mostrar la ventana y le pone los estilos: sin botón en la barra de tareas, sin robar el foco, esquinas de Windows 11.
    private void EnsureCreated()
    {
        if (_hwnd != 0) return;
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        NativeWindow.AddToolWindowStyles(_hwnd);
        foreach (string step in Glass.ApplyRoundedFrame(_hwnd)) Log.Warn($"vista previa: falló {step}");
    }

    // ---- Contenido ----

    /// <summary>¿Las ventanas de <paramref name="button"/> son las mismas (y en el mismo estado de minimizado) que las que se muestran?</summary>
    public bool SameWindows(TaskButton button)
    {
        if (!IsVisible || button.Windows.Count != _cards.Count) return false;
        for (int i = 0; i < _cards.Count; i++)
            if (_cards[i].Handle != button.Windows[i].Handle || _cards[i].IsMinimized != IsMinimized(button.Windows[i])) return false;
        return true;
    }

    /// <summary>Pone los títulos vigentes en las tarjetas (mismas ventanas).</summary>
    public void UpdateTitles(TaskButton button)
    {
        for (int i = 0; i < _cards.Count && i < button.Windows.Count; i++)
        {
            string title = TitleOf(button.Windows[i], button);
            if (_cards[i].Title.Text != title) _cards[i].Title.Text = title;
        }
    }

    private static string TitleOf(TaskWindow window, TaskButton button) => window.Title.Length > 0 ? window.Title : button.Name;

    private static bool IsMinimized(TaskWindow window) => window.IsMinimized || WindowThumbnail.IsMinimized((nint)window.Handle);

    /// <summary>
    /// Arma las tarjetas de <paramref name="button"/>, deja la ventana en su lugar (centrada en <paramref name="anchorCenterX"/>, pegada a la barra
    /// <paramref name="bar"/>, dentro de <paramref name="work"/>), la muestra y registra las miniaturas. Si ya estaba abierta, cambia el contenido.
    /// </summary>
    /// <param name="scale">Escala de DPI (1 = 96) del monitor de la barra.</param>
    public void Present(TaskButton button, ImageSource? icon, int anchorCenterX, PixelRect bar, PixelRect work, bool above, double scale)
    {
        EnsureCreated();
        _spring.Cancel();
        ClearThumbnails();
        _cards.Clear();

        double chrome = 2 * (PreviewLayout.PanelPadding + PanelBorder);
        double maxWidth = Math.Max(PreviewLayout.CardWidth, work.Width / scale - chrome);
        double availableHeight = above ? bar.Y - PreviewLayout.Gap - work.Y : work.Bottom - (bar.Bottom + PreviewLayout.Gap);
        double maxHeight = Math.Max(PreviewLayout.ListRowHeight, availableHeight / scale - chrome);
        _frame.Child = Build(button, icon, maxWidth, maxHeight);

        _frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size desired = _frame.DesiredSize;
        int width = (int)Math.Ceiling(desired.Width * scale), height = (int)Math.Ceiling(desired.Height * scale);
        PixelRect rect = PreviewLayout.Place(anchorCenterX, bar, width, height, work, above);

        Reposition(rect);
        if (!IsVisible) Show();
        Reposition(rect);
        UpdateLayout();
        RegisterThumbnails();
    }

    /// <summary>Esconde la ventana y suelta las miniaturas.</summary>
    public void HidePanel()
    {
        _spring.Cancel();
        ClearThumbnails();
        if (IsVisible) Hide();
    }

    /// <summary>Cierra la ventana de verdad (la vista se descargó).</summary>
    public void Destroy()
    {
        _spring.Cancel();
        ClearThumbnails();
        try { Close(); }
        catch (Exception ex) { Log.Warn("vista previa: error al cerrar la ventana", ex); }
    }

    // Mueve y dimensiona en píxeles físicos. Al pasar a un monitor de otro DPI, WPF responde a WM_DPICHANGED con su propio rect: se repite.
    private void Reposition(PixelRect rect)
    {
        if (_hwnd == 0) return;
        NativeWindow.SetBounds(_hwnd, rect);
        if (NativeWindow.GetBounds(_hwnd) != rect) NativeWindow.SetBounds(_hwnd, rect);
    }

    private UIElement Build(TaskButton button, ImageSource? icon, double maxWidth, double maxHeight)
    {
        bool list = PreviewLayout.UseList(button.Windows.Count);
        double spacing = PreviewLayout.CardSpacing;
        if (list)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical };
            for (int i = 0; i < button.Windows.Count; i++)
            {
                Border row = BuildEntry(button.Windows[i], button, icon, list: true);
                if (i < button.Windows.Count - 1) row.Margin = new Thickness(0, 0, 0, 2);
                stack.Children.Add(row);
            }
            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = maxHeight, Content = stack };
        }

        // Las tarjetas llevan 4 a la derecha y abajo; el contenedor lo descuenta con margen negativo para que el relleno del marco quede parejo.
        var wrap = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, -spacing, -spacing),
            MaxWidth = maxWidth + spacing,
        };
        foreach (TaskWindow window in button.Windows)
        {
            Border card = BuildEntry(window, button, icon, list: false);
            card.Margin = new Thickness(0, 0, spacing, spacing);
            wrap.Children.Add(card);
        }
        return wrap;
    }

    // Tarjeta (encabezado + hueco de miniatura) o fila de lista (solo encabezado).
    private Border BuildEntry(TaskWindow window, TaskButton button, ImageSource? icon, bool list)
    {
        long handle = window.Handle;
        bool minimized = IsMinimized(window);

        TextBlock title = Cells.Label(TitleOf(window, button), 12);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.NoWrap;

        FrameworkElement appIcon;
        if (icon is not null)
        {
            var image = new Image { Source = icon, Width = 16, Height = 16, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            appIcon = image;
        }
        else
        {
            appIcon = Cells.Box(16, 4, BarResources.Gray);
        }
        appIcon.VerticalAlignment = VerticalAlignment.Center;
        appIcon.Margin = new Thickness(0, 0, 8, 0);

        Border close = CreateCloseButton(handle);
        close.Visibility = Visibility.Hidden; // solo con el mouse sobre la tarjeta (Hidden: no mueve el título)

        var header = new Grid { Height = list ? PreviewLayout.ListRowHeight : PreviewLayout.CardHeaderHeight };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        close.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(title, 1);
        Grid.SetColumn(close, 2);
        header.Children.Add(appIcon);
        header.Children.Add(title);
        header.Children.Add(close);

        Border? slot = null;
        Image? slotIcon = null;
        UIElement content = header;
        if (!list)
        {
            slot = new Border
            {
                Width = PreviewLayout.ThumbWidth,
                Height = PreviewLayout.ThumbHeight,
                CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Center,
                UseLayoutRounding = true,
            };
            slot.SetResourceReference(Border.BackgroundProperty, BarResources.Pressed);
            if (icon is not null)
            {
                slotIcon = new Image
                {
                    Source = icon,
                    Width = 32,
                    Height = 32,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    // Solo si DWM no da la miniatura (la de una minimizada suele ser su última imagen, como en Alt+Tab).
                    Visibility = Visibility.Collapsed,
                };
                RenderOptions.SetBitmapScalingMode(slotIcon, BitmapScalingMode.HighQuality);
                slot.Child = slotIcon;
            }
            var stack = new StackPanel();
            stack.Children.Add(header);
            stack.Children.Add(slot);
            content = stack;
        }

        var card = new Border
        {
            Width = list ? PreviewLayout.ListWidth : PreviewLayout.CardWidth,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent, // no nulo: así recibe el mouse
            Padding = list ? new Thickness(8, 0, 4, 0) : new Thickness(4, 6, 6, 8),
            Child = content,
            UseLayoutRounding = true,
        };
        void Highlight() => card.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
        void Unhighlight()
        {
            card.ClearValue(Border.BackgroundProperty);
            card.Background = Brushes.Transparent;
        }
        card.MouseEnter += (_, _) =>
        {
            Highlight();
            close.Visibility = Visibility.Visible;
        };
        card.MouseLeave += (_, _) =>
        {
            Unhighlight();
            close.Visibility = Visibility.Hidden;
        };
        card.DragEnter += (_, _) =>
        {
            Highlight();
            _spring.Start(DragSpring.Activate, () => DragActivateRequested?.Invoke(handle));
        };
        card.DragLeave += (_, _) =>
        {
            Unhighlight();
            _spring.Cancel();
        };
        Cells.OnClick(card, () => ActivateRequested?.Invoke(handle));

        _cards.Add(new Card { Handle = handle, IsMinimized = minimized, Title = title, Slot = slot, SlotIcon = slotIcon });
        return card;
    }

    // × de 24 × 24, radio 4; al pasar el mouse se pone roja con el glifo blanco.
    private Border CreateCloseButton(long handle)
    {
        TextBlock glyph = Cells.Glyph("", 10);
        var button = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Child = glyph,
            UseLayoutRounding = true,
        };
        AutomationProperties.SetName(button, L.T("Cerrar ventana", "Close window"));
        button.MouseEnter += (_, _) =>
        {
            button.Background = CloseHover;
            glyph.Foreground = Brushes.White;
        };
        button.MouseLeave += (_, _) =>
        {
            button.Background = Brushes.Transparent;
            glyph.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
        };
        Cells.OnClick(button, () => CloseRequested?.Invoke(handle));
        return button;
    }

    // ---- Miniaturas ----

    private void RegisterThumbnails()
    {
        if (_hwnd == 0) return;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        foreach (Card card in _cards)
        {
            if (card.Slot is null) continue; // fila de lista: sin miniatura
            WindowThumbnail? thumbnail = null;
            try
            {
                thumbnail = WindowThumbnail.Register(_hwnd, (nint)card.Handle);
                if (thumbnail is null) Log.Info($"vista previa: DWM no dio la miniatura de 0x{card.Handle:X} (minimizada: {card.IsMinimized})");
                if (thumbnail is not null && ShowThumbnail(thumbnail, card.Slot, dpi))
                {
                    _thumbnails.Add(thumbnail);
                    continue;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("vista previa: no se pudo mostrar una miniatura", ex);
            }
            thumbnail?.Dispose();
            if (card.SlotIcon is not null) card.SlotIcon.Visibility = Visibility.Visible; // sin miniatura: el ícono
        }
    }

    // El rect del hueco (DIP, relativo a la ventana) pasa a píxeles físicos del cliente y la miniatura entra en él con su proporción.
    private bool ShowThumbnail(WindowThumbnail thumbnail, Border slot, DpiScale dpi)
    {
        if (thumbnail.SourceSize() is not { } source)
        {
            Log.Info("vista previa: sin tamaño de origen para la miniatura");
            return false;
        }
        // Una minimizada sin imagen guardada da solo su barra de título (unos 160 × 28): mejor el ícono.
        if (source.Width < 100 || source.Height < 60)
        {
            Log.Info($"vista previa: miniatura demasiado chica ({source.Width} × {source.Height}), va el ícono");
            return false;
        }
        Rect bounds = slot.TransformToAncestor(this).TransformBounds(new Rect(0, 0, slot.ActualWidth, slot.ActualHeight));
        int x = (int)Math.Round(bounds.X * dpi.DpiScaleX), y = (int)Math.Round(bounds.Y * dpi.DpiScaleY);
        int w = (int)Math.Round(bounds.Width * dpi.DpiScaleX), h = (int)Math.Round(bounds.Height * dpi.DpiScaleY);
        PixelRect fit = PreviewLayout.FitThumbnail(source.Width, source.Height, w, h);
        if (fit.IsEmpty) return false;
        return thumbnail.Update(new PixelRect(x + fit.X, y + fit.Y, fit.Width, fit.Height));
    }

    private void ClearThumbnails()
    {
        foreach (WindowThumbnail thumbnail in _thumbnails) thumbnail.Dispose();
        _thumbnails.Clear();
    }
}
