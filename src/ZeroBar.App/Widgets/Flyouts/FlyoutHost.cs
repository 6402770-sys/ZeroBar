using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>Contenido de un panel (reloj, volumen, Wi-Fi). Lo crea <see cref="FlyoutHost"/> la primera vez que se abre.</summary>
internal abstract class FlyoutContent
{
    /// <summary>Arma la vista, una sola vez. Su ancho útil es <see cref="FlyoutHost.ContentWidth"/>.</summary>
    public abstract UIElement Build(FlyoutHost host);

    /// <summary>Justo antes de mostrarse (ya construido): refrescar lo que cambió desde la última vez.</summary>
    public virtual void OnOpening() { }

    /// <summary>Después de cerrarse (por cualquier motivo).</summary>
    public virtual void OnClosed() { }

    /// <summary>Esc con el panel abierto: true si el contenido lo atendió (cerró algo propio) y el panel debe quedarse abierto.</summary>
    public virtual bool OnEscape() => false;
}

/// <summary>
/// Panel flotante de un widget de estado: un Popup de WPF (<c>StaysOpen = false</c>, transparente) anclado a la celda del widget, con
/// el marco de la barra (ancho 300, radio 8, borde y fondo del tema). Se abre arriba si la barra está abajo y abajo si no, a 8 px de
/// ella, con su borde derecho alineado al de la celda (WPF lo corre solo si se saldría de la pantalla). Mientras está abierto retiene
/// la barra (<see cref="WidgetServices.HoldBar"/>, una vez por apertura) y se cierra con Esc o al perder el foco
/// (<see cref="PopupDismiss"/>); si la celda se descarga, se cierra y suelta la retención. Un clic en la celda con el panel abierto lo
/// cierra: la guarda de 250 ms evita que el soltar del mismo clic lo vuelva a abrir.
/// </summary>
internal sealed class FlyoutHost
{
    public const double Width = 300, Padding = 12, BorderWidth = 1, Gap = 8;

    /// <summary>Ancho útil del contenido: el del marco menos el borde y el relleno de los dos lados (274).</summary>
    public const double ContentWidth = Width - 2 * (Padding + BorderWidth);

    private readonly WidgetContext _context;
    private readonly FrameworkElement _target;
    private readonly FlyoutContent _content;
    private Popup? _popup;
    private Border? _frame;
    private bool _built, _held;
    private long _closedAt = long.MinValue / 2;

    public FlyoutHost(WidgetContext context, FrameworkElement target, FlyoutContent content)
    {
        _context = context;
        _target = target;
        _content = content;
        target.Unloaded += (_, _) => Close();
    }

    public bool IsOpen => _popup is { IsOpen: true };

    /// <summary>Clic en la celda: abre el panel o, si está abierto, lo cierra.</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }
        if (Environment.TickCount64 - _closedAt < 250) return;
        Open();
    }

    public void Open()
    {
        if (IsOpen) return;
        EnsurePopup();
        _content.OnOpening();
        Popup popup = _popup!;
        bool above = _context.Services.Edge() == BarEdge.Bottom;
        popup.Placement = above ? PlacementMode.Top : PlacementMode.Bottom;
        popup.VerticalOffset = above ? -Gap : Gap;
        popup.HorizontalOffset = _target.ActualWidth - Width; // borde derecho del panel = borde derecho de la celda
        // Sin la barra en primer plano el popup no se cierra con Esc ni con un clic afuera (la barra es WS_EX_NOACTIVATE).
        _context.Services.BringBarToForeground();
        popup.IsOpen = true;
    }

    public void Close()
    {
        if (_popup is { IsOpen: true }) _popup.IsOpen = false;
        SetHeld(false); // por si la vista se descargó sin que el Popup llegue a avisar
    }

    private void EnsurePopup()
    {
        if (_popup is not null) return;
        var frame = new Border
        {
            Width = Width,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(BorderWidth),
            Padding = new Thickness(Padding),
            UseLayoutRounding = true,
        };
        frame.SetResourceReference(Border.BackgroundProperty, BarResources.Flyout);
        frame.SetResourceReference(Border.BorderBrushProperty, BarResources.FlyoutBorder);
        TextElement.SetFontFamily(frame, Cells.TextFont);
        TextElement.SetFontSize(frame, 13);
        frame.SetResourceReference(TextElement.ForegroundProperty, BarResources.Text);
        if (!_built)
        {
            _built = true;
            frame.Child = _content.Build(this);
        }

        _popup = new Popup
        {
            StaysOpen = false,
            AllowsTransparency = true,
            PlacementTarget = _target,
            Child = frame,
        };
        _frame = frame;
        PopupDismiss.Attach(_popup, frame, _content.OnEscape);
        _popup.Opened += (_, _) => SetHeld(true);
        _popup.Closed += (_, _) =>
        {
            _closedAt = Environment.TickCount64;
            SetHeld(false);
            _content.OnClosed();
        };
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

        Border row = Cells.Cell(double.NaN, 32, grid);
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
            button.MouseEnter += (_, _) => button.Opacity = 0.9;
            button.MouseLeave += (_, _) => button.Opacity = 1;
        }
        else
        {
            button.MouseEnter += (_, _) => button.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
            button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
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
