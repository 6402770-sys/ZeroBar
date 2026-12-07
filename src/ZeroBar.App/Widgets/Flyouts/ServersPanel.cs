using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del Monitor de servidores (T17e): encabezado "Servidores" (13 SemiBold) con "Comprobado 14:05" en gris a la derecha; una fila de 36 por destino con
/// el punto de estado de 8 (arriba = color del texto al 60 %, caído = rojo crítico, sin comprobar = gris), el nombre (13, con puntos suspensivos) y a la
/// derecha la latencia en gris o el motivo; bajo las filas https, la línea gris de 11 con el vencimiento del certificado (en rojo crítico con 14 días o
/// menos). Pie: "Comprobar ahora". Se engancha al monitor solo mientras está abierto.
/// </summary>
internal sealed class ServersPanel : FlyoutContent
{
    private const double RowHeight = 36, DotSize = 8;

    private readonly ServerMonitor _monitor;
    private readonly TextBlock _checked = Cells.Label("", 12);
    private readonly StackPanel _rows = new();
    private Border? _checkButton;
    private bool _subscribed;

    public ServersPanel(ServerMonitor monitor) => _monitor = monitor;

    public override UIElement Build(FlyoutHost host)
    {
        var root = new StackPanel();
        TextBlock title = Cells.Label(L.T("Servidores", "Servers"), 13);
        title.FontWeight = FontWeights.SemiBold;
        _checked.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _checked.HorizontalAlignment = HorizontalAlignment.Right;
        var header = new Grid { Height = 32 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(title);
        Grid.SetColumn(_checked, 1);
        header.Children.Add(_checked);
        root.Children.Add(header);
        root.Children.Add(_rows);

        _checkButton = FlyoutHost.CreateTextButton(L.T("Comprobar ahora", "Check now"), _monitor.CheckNow);
        _checkButton.HorizontalAlignment = HorizontalAlignment.Left;
        _checkButton.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(_checkButton);
        Show(_monitor.Current);
        return root;
    }

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _monitor.Changed += Show;
        }
        Show(_monitor.Current);
    }

    public override void OnClosed()
    {
        if (!_subscribed) return;
        _subscribed = false;
        _monitor.Changed -= Show;
    }

    private void Show(ServerSnapshot snapshot)
    {
        Lang lang = L.Current;
        DateTimeOffset now = DateTimeOffset.Now;
        _checked.Text = ServerMonitorText.CheckedText(snapshot.CheckedAt, lang);
        if (_checkButton is { } button)
        {
            button.IsHitTestVisible = !snapshot.Checking;
            button.Opacity = snapshot.Checking ? 0.4 : 1;
        }
        _rows.Children.Clear();
        for (int i = 0; i < snapshot.Targets.Count; i++)
        {
            ServerTarget target = snapshot.Targets[i];
            ServerCheck check = snapshot.Checks[i];

            Ellipse dot = check.State switch
            {
                ServerState.Down => new Ellipse { Width = DotSize, Height = DotSize, Fill = MeterBar.CriticalColor },
                ServerState.Up => Cells.Dot(DotSize, BarResources.Text),
                _ => Cells.Dot(DotSize, BarResources.Gray),
            };
            if (check.State == ServerState.Up) dot.Opacity = 0.6;
            dot.VerticalAlignment = VerticalAlignment.Center;
            dot.Margin = new Thickness(0, 0, 10, 0);

            TextBlock name = Cells.Label(target.Name, 13);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = target.Input;
            TextBlock detail = Cells.Label(ServerMonitorText.Detail(check, lang), 12);
            detail.Margin = new Thickness(8, 0, 0, 0);
            if (check.State == ServerState.Down) detail.Foreground = MeterBar.CriticalColor;
            else detail.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);

            var line = new Grid { Height = RowHeight };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(dot);
            Grid.SetColumn(name, 1);
            line.Children.Add(name);
            Grid.SetColumn(detail, 2);
            line.Children.Add(detail);

            var row = new StackPanel();
            row.Children.Add(line);
            if (target.IsHttps && ServerMonitorText.CertLine(check.CertExpires, now, lang) is { } cert)
            {
                TextBlock certText = Cells.Label(cert, 11);
                certText.Margin = new Thickness(DotSize + 10, -8, 0, 8);
                if (ServerMonitorText.CertCritical(check.CertExpires, now)) certText.Foreground = MeterBar.CriticalColor;
                else certText.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
                row.Children.Add(certText);
            }
            _rows.Children.Add(row);
        }
    }
}
