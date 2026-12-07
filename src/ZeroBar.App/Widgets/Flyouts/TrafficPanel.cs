using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Tráfico: velocidad actual de bajada y subida (20 px SemiBold, dos columnas iguales para que no se muevan), totales de la sesión (desde
/// que arrancó ZeroBar, en memoria) y las interfaces activas con su velocidad de enlace. La celda lo mantiene al día con <see cref="Update"/> en cada
/// muestreo. Pie: Estado de la red.
/// </summary>
internal sealed class TrafficPanel : FlyoutContent
{
    private readonly TextBlock _down = Cells.Label("", 20), _up = Cells.Label("", 20), _totalIn = Cells.Label("", 13, TextAlignment.Right), _totalOut = Cells.Label("", 13, TextAlignment.Right);
    private readonly StackPanel _adapters = new();
    private TrafficRate? _rate;
    private TrafficSample _sample;
    private IReadOnlyList<NetAdapterInfo> _shownAdapters = [];
    private IReadOnlyList<NetAdapterInfo> _pendingAdapters = [];
    private bool _built;

    public override UIElement Build(FlyoutHost host)
    {
        _down.FontWeight = FontWeights.SemiBold;
        _up.FontWeight = FontWeights.SemiBold;
        var root = new StackPanel();

        var speeds = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        speeds.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        speeds.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        StackPanel down = Column("↓ " + L.T("Bajada", "Download"), _down), up = Column("↑ " + L.T("Subida", "Upload"), _up);
        Grid.SetColumn(up, 1);
        speeds.Children.Add(down);
        speeds.Children.Add(up);
        root.Children.Add(speeds);

        root.Children.Add(TotalRow(L.T("Recibido en esta sesión", "Received this session"), _totalIn, 12));
        root.Children.Add(TotalRow(L.T("Enviado en esta sesión", "Sent this session"), _totalOut, 0));

        TextBlock title = Cells.Label(L.T("Interfaces activas", "Active interfaces"), 12);
        title.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        title.Margin = new Thickness(8, 12, 8, 4);
        root.Children.Add(title);
        root.Children.Add(_adapters);

        root.Children.Add(host.CreateFooter(L.T("Estado de la red", "Network status"), ShellLauncher.NetworkStatusUri));
        _built = true;
        Apply(forceAdapters: true);
        return root;
    }

    public override void OnOpening() => Apply(forceAdapters: false);

    /// <summary>La última lectura. <paramref name="rate"/> es null mientras no hay tasa (primera muestra).</summary>
    public void Update(TrafficSample sample, TrafficRate? rate, IReadOnlyList<NetAdapterInfo> adapters)
    {
        _sample = sample;
        _rate = rate;
        _pendingAdapters = adapters;
        if (_built) Apply(forceAdapters: false);
    }

    private void Apply(bool forceAdapters)
    {
        Set(_down, _rate is { } r ? ByteFormat.Rate(r.DownBps, L.Current) : TrafficText.Missing);
        Set(_up, _rate is { } r2 ? ByteFormat.Rate(r2.UpBps, L.Current) : TrafficText.Missing);
        Set(_totalIn, ByteFormat.Size(_sample.TotalIn, L.Current));
        Set(_totalOut, ByteFormat.Size(_sample.TotalOut, L.Current));
        if (forceAdapters || !_shownAdapters.SequenceEqual(_pendingAdapters)) RebuildAdapters();
    }

    private void RebuildAdapters()
    {
        _shownAdapters = _pendingAdapters;
        _adapters.Children.Clear();
        if (_shownAdapters.Count == 0)
        {
            TextBlock none = Cells.Label(L.T("Sin conexión", "Not connected"), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.Margin = new Thickness(8, 4, 8, 4);
            _adapters.Children.Add(none);
            return;
        }
        foreach (NetAdapterInfo adapter in _shownAdapters)
        {
            var row = new Grid { Height = 28, Margin = new Thickness(8, 0, 8, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock name = Cells.Label(adapter.Name, 13);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Margin = new Thickness(0, 0, 8, 0);
            TextBlock speed = Cells.Label(TrafficText.Link(adapter, L.Current), 12, TextAlignment.Right);
            speed.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            Grid.SetColumn(speed, 1);
            row.Children.Add(name);
            row.Children.Add(speed);
            row.ToolTip = adapter.Name;
            _adapters.Children.Add(row);
        }
    }

    private static StackPanel Column(string caption, TextBlock value)
    {
        TextBlock label = Cells.Label(caption, 12);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        var column = new StackPanel();
        column.Children.Add(label);
        column.Children.Add(value);
        return column;
    }

    private static Grid TotalRow(string caption, TextBlock value, double top)
    {
        var row = new Grid { Height = 28, Margin = new Thickness(8, top, 8, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock label = Cells.Label(caption, 13);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        Grid.SetColumn(value, 1);
        row.Children.Add(label);
        row.Children.Add(value);
        return row;
    }

    private static void Set(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }
}
