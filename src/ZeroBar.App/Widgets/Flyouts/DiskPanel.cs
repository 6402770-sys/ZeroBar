using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Disco: una fila por unidad fija (glifo, nombre, medidor de uso, "120 GB libres de 476 GB"); clic en una abre la unidad en el Explorador
/// y cierra el panel. Al abrirse muestra lo último que se leyó y pide una lectura nueva en un hilo del pool (<see cref="DiskReader"/>), que repinta
/// y se la pasa también a la celda (<c>onFresh</c>). Pie: Configuración de almacenamiento.
/// </summary>
internal sealed class DiskPanel : FlyoutContent
{
    private const double RowHeight = 56;
    private const int MaxVisibleRows = 5;
    private const string DriveGlyph = "";

    private readonly Func<IReadOnlyList<DiskInfo>> _current;
    private readonly Action<IReadOnlyList<DiskInfo>> _onFresh;
    private readonly StackPanel _list = new();
    private FlyoutHost? _host;
    private IReadOnlyList<DiskInfo>? _shown;
    private bool _open, _reading;

    public DiskPanel(Func<IReadOnlyList<DiskInfo>> current, Action<IReadOnlyList<DiskInfo>> onFresh)
    {
        _current = current;
        _onFresh = onFresh;
    }

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();
        root.Children.Add(new ThinScrollViewer(RowHeight, MaxVisibleRows * RowHeight) { Content = _list });
        root.Children.Add(host.CreateFooter(L.T("Configuración de almacenamiento", "Storage settings"), ShellLauncher.StorageSettingsUri));
        Show(_current());
        return root;
    }

    public override void OnOpening()
    {
        _open = true;
        Show(_current());
        Reload();
    }

    public override void OnClosed() => _open = false;

    private async void Reload()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            IReadOnlyList<DiskInfo> disks = await Task.Run(DiskReader.ReadFixed);
            _onFresh(disks);
            if (_open) Show(disks);
        }
        catch (Exception ex)
        {
            Log.Warn("disco: falló la lectura del panel", ex);
        }
        finally
        {
            _reading = false;
        }
    }

    private void Show(IReadOnlyList<DiskInfo> disks)
    {
        if (_shown is not null && _shown.SequenceEqual(disks)) return;
        _shown = disks;
        _list.Children.Clear();
        if (disks.Count == 0)
        {
            TextBlock none = Cells.Label(L.T("No hay unidades", "No drives"), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.Margin = new Thickness(8, 0, 8, 0);
            _list.Children.Add(new Border { Height = 36, Child = none });
            return;
        }
        foreach (DiskInfo disk in disks) _list.Children.Add(CreateRow(disk));
    }

    private Border CreateRow(DiskInfo disk)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        TextBlock glyph = Cells.Glyph(DriveGlyph, 20);
        glyph.VerticalAlignment = VerticalAlignment.Top;
        glyph.Margin = new Thickness(0, 2, 12, 0);

        TextBlock name = Cells.Label(DiskText.Name(disk, L.Current), 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var meter = new MeterBar { Margin = new Thickness(0, 6, 0, 6) };
        meter.Set(DiskText.UsedPercent(disk) / 100.0, DiskText.IsCritical(disk));
        TextBlock detail = Cells.Label(DiskText.Detail(disk, L.Current), 12);
        detail.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);

        var text = new StackPanel();
        text.Children.Add(name);
        text.Children.Add(meter);
        text.Children.Add(detail);
        Grid.SetColumn(text, 1);
        grid.Children.Add(glyph);
        grid.Children.Add(text);

        Border row = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Cursor = Cursors.Hand;
        row.ToolTip = DiskText.Tooltip(disk, L.Current);
        Cells.OnClick(row, () =>
        {
            _host?.Close();
            ShellLauncher.OpenUri(disk.Letter + "\\");
        });
        return row;
    }
}
