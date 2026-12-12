using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ZeroBar.App.Theming;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>Contenido de un panel (reloj, volumen, Wi-Fi). Lo crea <see cref="FlyoutHost"/> la primera vez que se abre.</summary>
internal abstract class FlyoutContent
{
    /// <summary>Arma la vista, una sola vez. Su ancho útil es <see cref="FlyoutHost.ContentWidth"/>.</summary>
    public abstract UIElement Build(FlyoutHost host);

    /// <summary>
    /// Qué elementos del contenido ya armado (<paramref name="built"/>, lo que devolvió <see cref="Build"/>) llevan la sombra de
    /// legibilidad del fondo Transparente. Por defecto, el contenido entero. Un panel con partes que se redibujan más de ~2 veces por
    /// segundo (medidores, barras de progreso) las deja afuera y devuelve el resto: un efecto sobre algo vivo re-renderiza todo su
    /// subárbol en cada cuadro. Se llama una vez, después de <see cref="Build"/>.
    /// </summary>
    public virtual IEnumerable<UIElement> ShadowTargets(UIElement built) => [built];

    /// <summary>Justo antes de mostrarse (ya construido): refrescar lo que cambió desde la última vez.</summary>
    public virtual void OnOpening() { }

    /// <summary>Después de cerrarse (por cualquier motivo).</summary>
    public virtual void OnClosed() { }

    /// <summary>Esc con el panel abierto: true si el contenido lo atendió (cerró algo propio) y el panel debe quedarse abierto.</summary>
    public virtual bool OnEscape() => false;

    /// <summary>Una tecla que nadie atendió dentro del panel (llega por burbujeo al marco): true si el contenido la usó.</summary>
    public virtual bool OnKeyDown(Key key) => false;
}

/// <summary>
/// Panel flotante de un widget de estado: un Popup de WPF (<c>StaysOpen = false</c>, transparente) anclado a la celda del widget, con
/// el marco de la barra (ancho 300, radio 8, borde y fondo del tema). Se abre arriba si la barra está abajo y abajo si no, a 8 px de
/// ella, con su borde derecho alineado al de la celda (WPF lo corre solo si se saldría de la pantalla). Mientras está abierto retiene
/// la barra (<see cref="WidgetServices.HoldBar"/>, una vez por apertura) y se cierra con Esc o al perder el foco
/// (<see cref="PopupDismiss"/>); si la celda se descarga, se cierra y suelta la retención. Un clic en la celda con el panel abierto lo
/// cierra: la guarda de 250 ms evita que el soltar del mismo clic lo vuelva a abrir.
/// <para>
/// Movimiento (<see cref="PopupMotion"/>): aparece con fundido y 12 px desde el lado de la barra; cuando lo cierra nuestro código
/// (<see cref="Close"/>: toggle, Esc, foco perdido, pie) se va con fundido y 8 px hacia la barra y recién entonces cierra el popup
/// (<c>HoldBar(false)</c> y <see cref="FlyoutContent.OnClosed"/> van con el cierre real). El cierre propio de WPF por
/// <c>StaysOpen = false</c> (clic en la barra) es instantáneo. Abrir durante el cierre lo cancela sin parpadeo.
/// </para>
/// </summary>
internal sealed class FlyoutHost
{
    public const double Width = 300, Padding = 12, BorderWidth = 1, Gap = 8;

    /// <summary>Ancho útil del contenido: el del marco menos el borde y el relleno de los dos lados (274).</summary>
    public const double ContentWidth = Width - 2 * (Padding + BorderWidth);

    private readonly WidgetContext _context;
    private readonly FrameworkElement _target;
    private readonly FlyoutContent _content;
    private readonly double _width;
    private Popup? _popup;
    private Border? _frame;
    private PopupMotion? _motion;
    private UIElement[] _shadowTargets = [];
    private bool _built, _held;
    private long _closedAt = long.MinValue / 2;

    /// <param name="width">Ancho del marco; por defecto <see cref="Width"/> (300). Un panel con listas largas (Notificaciones) pide uno más ancho.</param>
    public FlyoutHost(WidgetContext context, FrameworkElement target, FlyoutContent content, double width = Width)
    {
        _context = context;
        _target = target;
        _content = content;
        _width = width;
        target.Unloaded += (_, _) => CloseNow();
    }

    /// <summary>
    /// Tipo del widget dueño del panel (clave de la opacidad propia): el de la primera <see cref="WidgetView"/> que contiene a la celda.
    /// Se busca al abrir (la vista ya está en el árbol) y se recuerda; null si no se encuentra (usa la opacidad general).
    /// </summary>
    private string? WidgetType
    {
        get
        {
            if (_widgetType is null)
            {
                DependencyObject? d = _target;
                while (d is not null and not WidgetView) d = VisualTreeHelper.GetParent(d);
                _widgetType = (d as WidgetView)?.Instance.Type;
            }
            return _widgetType;
        }
    }

    private string? _widgetType;

    /// <summary>Abierto, también mientras se cierra con animación.</summary>
    public bool IsOpen => _popup is { IsOpen: true };

    /// <summary>Clic en la celda: abre el panel o, si está abierto, lo cierra.</summary>
    public void Toggle()
    {
        if (IsOpen && _motion is not { Hiding: true })
        {
            Close();
            return;
        }
        if (Environment.TickCount64 - _closedAt < 250) return;
        Open();
    }

    public void Open()
    {
        if (_popup is { IsOpen: true })
        {
            _motion?.CancelHide(); // se pidió abrir mientras se cerraba: sigue abierto
            return;
        }
        EnsurePopup();
        _content.OnOpening();
        BarResources.ApplyFlyoutBackground(_frame!, WidgetType); // la opacidad propia puede haber cambiado desde la última vez
        ApplyShadow();
        Popup popup = _popup!;
        bool above = _context.Services.Edge() == BarEdge.Bottom;
        popup.Placement = above ? PlacementMode.Top : PlacementMode.Bottom;
        // El marco lleva PopupMotion.Slack de margen transparente hacia la barra (lugar del desplazamiento): se descuenta del hueco.
        popup.VerticalOffset = above ? PopupMotion.Slack - Gap : Gap - PopupMotion.Slack;
        popup.HorizontalOffset = _target.ActualWidth - _width; // borde derecho del panel = borde derecho de la celda
        // Sin la barra en primer plano el popup no se cierra con Esc ni con un clic afuera (la barra es WS_EX_NOACTIVATE).
        _context.Services.BringBarToForeground();
        _motion!.Show(above);
        popup.IsOpen = true;
    }

    /// <summary>Cierra el panel con animación (sin ella, al instante). Si ya se está cerrando no hace nada.</summary>
    public void Close()
    {
        if (_popup is not { IsOpen: true })
        {
            SetHeld(false); // por si la vista se descargó sin que el Popup llegue a avisar
            return;
        }
        if (_motion is { Hiding: true }) return;
        _closedAt = Environment.TickCount64; // la guarda de 250 ms corre desde que empieza el cierre
        Popup popup = _popup;
        if (_motion is null || !_motion.BeginHide(() => popup.IsOpen = false)) popup.IsOpen = false;
    }

    // La celda se descargó: no hay a dónde animar.
    private void CloseNow()
    {
        _motion?.Reset();
        if (_popup is { IsOpen: true }) _popup.IsOpen = false;
        SetHeld(false);
    }

    private void EnsurePopup()
    {
        if (_popup is not null) return;
        var frame = new Border
        {
            Width = _width,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(BorderWidth),
            Padding = new Thickness(Padding),
            UseLayoutRounding = true,
        };
        BarResources.ApplyFlyoutBackground(frame, WidgetType);
        frame.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        TextElement.SetFontFamily(frame, Cells.TextFont);
        TextElement.SetFontSize(frame, 13);
        frame.SetResourceReference(TextElement.ForegroundProperty, BarResources.Text);
        if (!_built)
        {
            _built = true;
            UIElement built = _content.Build(this);
            frame.Child = built;
            _shadowTargets = [.. _content.ShadowTargets(built)];
        }

        _popup = new Popup
        {
            StaysOpen = false,
            AllowsTransparency = true,
            PlacementTarget = _target,
            Child = frame,
        };
        _frame = frame;
        var motion = _motion = new PopupMotion(frame);
        PopupDismiss.Attach(_popup, frame, _content.OnEscape, Close); // Esc y foco perdido cierran con animación
        frame.KeyDown += (_, e) =>
        {
            if (!e.Handled && _content.OnKeyDown(e.Key)) e.Handled = true;
        };
        _popup.Opened += (_, _) => SetHeld(true);
        _popup.Closed += (_, _) =>
        {
            motion.Reset(); // sin animaciones vivas ni cierre pendiente (si WPF lo cerró en medio de una animación)
            _closedAt = Environment.TickCount64;
            SetHeld(false);
            _content.OnClosed();
        };
    }

    // Sombra de legibilidad (fondo Transparente) en las partes quietas del contenido, leída del estado actual en cada apertura: el panel
    // se construye una vez y se reusa, así que sigue los cambios de fondo y de oscuro/claro. Es la misma instancia congelada que la barra.
    private void ApplyShadow()
    {
        Effect? shadow = BarResources.FlyoutShadow;
        foreach (UIElement target in _shadowTargets)
            if (!ReferenceEquals(target.Effect, shadow)) target.Effect = shadow;
    }

    // Una sola retención por apertura aunque Opened/Closed se repitan.
    private void SetHeld(bool held)
    {
        if (_held == held) return;
        _held = held;
        _context.Services.HoldBar(held);
    }

    // ---- Piezas compartidas ----

    /// <summary>
    /// Pie del panel: separador de 1 px y una fila clicable de 32 px (texto a la izquierda, chevron a la derecha) que abre
    /// <paramref name="uri"/> con el shell y cierra el panel.
    /// </summary>
    public UIElement CreateFooter(string text, string uri)
    {
        var separator = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8), SnapsToDevicePixels = true };
        separator.SetResourceReference(Border.BackgroundProperty, BarResources.Separator);

        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock label = Cells.Label(text, 13);
        TextBlock chevron = Cells.Glyph("", 12);
        Grid.SetColumn(chevron, 1);
        grid.Children.Add(label);
        grid.Children.Add(chevron);

        Border row = Cells.Cell(double.NaN, 32, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Cursor = Cursors.Hand;
        bool pressed = false;
        row.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
        row.MouseLeave += (_, _) => pressed = false;
        row.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            e.Handled = true;
            Close();
            ShellLauncher.OpenUri(uri);
        };

        var panel = new StackPanel();
        panel.Children.Add(separator);
        panel.Children.Add(row);
        return panel;
    }

    /// <summary>
    /// Pie con dos enlaces en la misma fila (separador de 1 px y filas clicables de 32 px, texto de 12): el de la izquierda en gris y sin
    /// chevron; el de la derecha con chevron. Cada uno abre su <c>uri</c> con el shell y cierra el panel. El texto se recorta con
    /// puntos suspensivos si no entran en los 274 px.
    /// </summary>
    public UIElement CreateFooter(string leftText, string leftUri, string rightText, string rightUri)
    {
        var separator = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8), SnapsToDevicePixels = true };
        separator.SetResourceReference(Border.BackgroundProperty, BarResources.Separator);

        Border Link(string text, string uri, bool right)
        {
            var content = new Grid { Margin = new Thickness(8, 0, 8, 0) };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock label = Cells.Label(text, 12);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            if (!right) label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            content.Children.Add(label);
            if (right)
            {
                TextBlock chevron = Cells.Glyph("", 10);
                chevron.Margin = new Thickness(4, 0, 0, 0);
                Grid.SetColumn(chevron, 1);
                content.Children.Add(chevron);
            }
            Border row = Cells.Cell(double.NaN, 32, content, PressStyle.Row);
            row.VerticalAlignment = VerticalAlignment.Top;
            row.Cursor = Cursors.Hand;
            Cells.OnClick(row, () =>
            {
                Close();
                ShellLauncher.OpenUri(uri);
            });
            return row;
        }

        var links = new Grid();
        links.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        links.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Border left = Link(leftText, leftUri, right: false), rightLink = Link(rightText, rightUri, right: true);
        Grid.SetColumn(rightLink, 1);
        links.Children.Add(left);
        links.Children.Add(rightLink);

        var panel = new StackPanel();
        panel.Children.Add(separator);
        panel.Children.Add(links);
        return panel;
    }

    /// <summary>
    /// Devuelve el foco del teclado al marco del panel. Hay que llamarlo antes de ocultar o quitar el control que lo tiene (la caja de
    /// contraseña): si el foco queda sin dueño, <see cref="PopupDismiss"/> lo toma por "el foco salió" y cierra el panel.
    /// </summary>
    public void FocusFrame()
    {
        if (_frame is { IsVisible: true }) Keyboard.Focus(_frame);
    }

    /// <summary>Texto legible (blanco o negro) sobre el acento actual, como el número de "hoy" del calendario. Blanco si aún no hay acento.</summary>
    public static Brush AccentContrastBrush()
    {
        if (Application.Current.TryFindResource(BarResources.Accent) is SolidColorBrush { Color: var c })
            return BarResources.ToBrush(new Argb(c.A, c.R, c.G, c.B).ContrastText());
        return Brushes.White;
    }

    /// <summary>
    /// Botón de texto (alto 28, relleno 10 a los lados, radio 4, borde 1 del marco, hover del tema). Con <paramref name="primary"/> va
    /// relleno con el acento y el texto en su color de contraste. Clic = soltar el botón sobre él después de apretarlo ahí.
    /// </summary>
    public static Border CreateTextButton(string text, Action onClick, bool primary = false)
    {
        TextBlock label = Cells.Label(text, 13);
        label.Margin = new Thickness(10, 0, 10, 0);
        var button = new Border
        {
            Height = 28,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Child = label,
            Cursor = Cursors.Hand,
            UseLayoutRounding = true,
        };
        button.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        if (primary)
        {
            label.Foreground = AccentContrastBrush();
            button.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
            button.SetResourceReference(Border.BorderBrushProperty, BarResources.Accent);
            // El relleno es el acento: no cambia de fondo; encima 0,9, apretado 0,8 y el texto atenuado como una fila.
            PressVisual press = Motion.AttachPress(button, PressStyle.Row, paintBackground: false);
            press.Changed += () => button.Opacity = press.IsPressed ? 0.8 : press.IsOver ? 0.9 : 1;
        }
        else
        {
            Motion.AttachPress(button, PressStyle.Row);
        }
        bool pressed = false;
        button.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
        button.MouseLeave += (_, _) => pressed = false;
        button.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            e.Handled = true;
            onClick();
        };
        return button;
    }

    /// <summary>Botón chico de glifo (28×28, radio 6, hover del tema): flechas del calendario, silenciar, etc.</summary>
    public static Border CreateGlyphButton(string glyph, string tooltip, Action onClick)
    {
        Border button = Cells.Cell(28, 28, Cells.Glyph(glyph, 12));
        button.ToolTip = tooltip;
        bool pressed = false;
        button.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
        button.MouseLeave += (_, _) => pressed = false;
        button.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            e.Handled = true;
            onClick();
        };
        return button;
    }
}
