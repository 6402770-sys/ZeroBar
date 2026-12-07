using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del Menú de apagado (T17a): título de 32 px y una fila de 36 px por acción (<see cref="PowerMenuText.Actions"/>; Hibernar solo si el
/// equipo puede, leído al abrir). Con la confirmación encendida, el primer clic en Cerrar sesión, Reiniciar o Apagar arma la fila (texto
/// "¿Apagar? Clic de nuevo para confirmar" sobre un relleno de acento a la intensidad del hover): la desarma un clic en otra fila, cerrar el
/// panel o un <see cref="DispatcherTimer"/> de un disparo de <see cref="PowerMenuText.ArmMs"/> que solo existe mientras hay una fila armada.
/// Ejecutar una acción cierra el panel primero. Las acciones son las de <see cref="PowerActions"/>, las mismas del menú Win+X.
/// </summary>
internal sealed class PowerMenuPanel(bool confirm) : FlyoutContent
{
    private const double RowHeight = 36, ArmedFillOpacity = 0.08;

    private readonly PowerMenuState _state = new();
    private readonly StackPanel _list = new();
    private readonly Dictionary<PowerAction, (Border Fill, TextBlock Label)> _rows = [];
    private FlyoutHost? _host;
    private DispatcherTimer? _timer;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();
        TextBlock title = Cells.Label(PowerMenuText.Title(L.Current), 13);
        title.FontWeight = FontWeights.SemiBold;
        root.Children.Add(new Border { Height = 32, Child = title });
        _list.Margin = new Thickness(0, 4, 0, 0);
        root.Children.Add(_list);
        Reload();
        return root;
    }

    public override void OnOpening() => Reload();

    public override void OnClosed()
    {
        StopTimer();
        _state.Disarm();
        Paint();
    }

    // Se rearma en cada apertura: la hibernación se puede activar o desactivar con el equipo andando.
    private void Reload()
    {
        StopTimer();
        _state.Disarm();
        _list.Children.Clear();
        _rows.Clear();
        foreach (PowerAction action in PowerMenuText.Actions(PowerActions.IsHibernateAvailable())) _list.Children.Add(CreateRow(action));
        Paint();
    }

    private Border CreateRow(PowerAction action)
    {
        var fill = new Border { CornerRadius = new CornerRadius(6), Opacity = ArmedFillOpacity, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        fill.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);

        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        TextBlock glyph = Cells.Glyph(PowerMenuText.ActionGlyph(action), 16);
        TextBlock label = Cells.Label(PowerMenuText.Label(action, L.Current), 13);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.TextWrapping = TextWrapping.Wrap; // "¿Cerrar sesión? Clic de nuevo para confirmar" no entra en una línea
        label.MaxHeight = RowHeight - 2;
        label.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(label, 1);
        grid.Children.Add(glyph);
        grid.Children.Add(label);

        var content = new Grid();
        content.Children.Add(fill);
        content.Children.Add(grid);

        Border row = Cells.Cell(double.NaN, RowHeight, content, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Cursor = System.Windows.Input.Cursors.Hand;
        _rows[action] = (fill, label);
        Cells.OnClick(row, () => OnRowClick(action));
        return row;
    }

    private void OnRowClick(PowerAction action)
    {
        if (_state.Click(action, confirm) == PowerClick.Armed)
        {
            Paint();
            StartTimer();
            return;
        }
        StopTimer();
        Paint();
        _host?.Close(); // el panel se cierra antes de ejecutar
        try
        {
            if (!PowerActions.Run(action)) Log.Warn($"apagado: Windows rechazó {action}");
        }
        catch (Exception ex)
        {
            Log.Warn($"apagado: falló {action}", ex);
        }
    }

    private void Paint()
    {
        foreach ((PowerAction action, (Border fill, TextBlock label)) in _rows)
        {
            bool armed = _state.Armed == action;
            Lang lang = L.Current;
            string text = armed ? PowerMenuText.ArmedLabel(action, lang) : PowerMenuText.Label(action, lang);
            if (label.Text != text) label.Text = text;
            fill.Visibility = armed ? Visibility.Visible : Visibility.Collapsed;
            if ((label.ToolTip as string) != (armed ? text : null)) label.ToolTip = armed ? text : null;
        }
    }

    // Un disparo de 3 s, solo con una fila armada; volver a armar otra lo reinicia.
    private void StartTimer()
    {
        _timer ??= new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(PowerMenuText.ArmMs) };
        _timer.Tick -= OnTimer;
        _timer.Tick += OnTimer;
        _timer.Stop();
        _timer.Start();
    }

    private void StopTimer()
    {
        if (_timer is null) return;
        _timer.Stop();
        _timer.Tick -= OnTimer;
    }

    private void OnTimer(object? sender, EventArgs e)
    {
        StopTimer();
        if (_state.Disarm()) Paint();
    }
}
