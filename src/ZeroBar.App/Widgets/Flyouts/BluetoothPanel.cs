using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Bluetooth (T15b): encabezado con el interruptor del radio (mismo acceso que el de Wi-Fi: <see cref="BluetoothWatcher.SetRadioAsync"/>),
/// lista de dispositivos emparejados (clásicos y LE; conectados primero y luego por nombre, con "Conectado" en gris) y pie a Configuración.
/// Las filas son solo informativas: no conectan ni desconectan. Mientras está abierto escucha al vigilante (eventos); al abrirse vuelve a buscar el
/// radio (por si se enchufó un adaptador).
/// </summary>
internal sealed class BluetoothPanel : FlyoutContent
{
    private const double RowHeight = 44;
    private const int MaxVisibleRows = 7;

    private readonly BluetoothWatcher _bluetooth;
    private readonly ToggleSwitch _toggle = new();
    private readonly StackPanel _list = new();
    private BluetoothSnapshot? _shown;
    private bool _subscribed, _radioBusy;
    private int _generation;

    public BluetoothPanel(BluetoothWatcher bluetooth) => _bluetooth = bluetooth;

    public override UIElement Build(FlyoutHost host)
    {
        var root = new StackPanel();

        var header = new Grid { Height = 32 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock title = Cells.Label("Bluetooth", 13);
        title.FontWeight = FontWeights.SemiBold;
        _toggle.VerticalAlignment = VerticalAlignment.Center;
        _toggle.IsEnabled = false;
        _toggle.Clicked += OnToggleClicked;
        Grid.SetColumn(_toggle, 1);
        header.Children.Add(title);
        header.Children.Add(_toggle);
        root.Children.Add(header);

        _list.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(new ThinScrollViewer(RowHeight, MaxVisibleRows * RowHeight) { Content = _list });
        root.Children.Add(host.CreateFooter(L.T("Configuración de Bluetooth", "Bluetooth settings"), ShellLauncher.BluetoothSettingsUri));
        Render(_bluetooth.Current);
        return root;
    }

    public override void OnOpening()
    {
        _generation++;
        _radioBusy = false;
        if (!_subscribed)
        {
            _subscribed = true;
            _bluetooth.Changed += OnChanged;
        }
        Render(_bluetooth.Current);
        _ = ReloadAsync(_generation);
    }

    public override void OnClosed()
    {
        _generation++;
        _radioBusy = false;
        if (!_subscribed) return;
        _subscribed = false;
        _bluetooth.Changed -= OnChanged;
    }

    private async Task ReloadAsync(int generation)
    {
        try
        {
            await _bluetooth.ReloadRadioAsync();
            if (generation == _generation) Render(_bluetooth.Current);
        }
        catch (Exception ex)
        {
            Log.Warn("panel de Bluetooth: falló la actualización", ex);
        }
    }

    private void OnChanged(BluetoothSnapshot snapshot) => Render(snapshot);

    private void OnToggleClicked()
    {
        if (_radioBusy || !_bluetooth.CanControlRadio) return;
        _ = SetRadioAsync(_bluetooth.Current.Radio != BluetoothRadio.On, _generation);
    }

    private async Task SetRadioAsync(bool on, int generation)
    {
        try
        {
            _radioBusy = true;
            _toggle.IsOn = on; // se ve el cambio al instante; si Windows lo rechaza vuelve al estado real
            await _bluetooth.SetRadioAsync(on);
        }
        catch (Exception ex)
        {
            Log.Warn("panel de Bluetooth: falló el interruptor", ex);
        }
        finally
        {
            if (generation == _generation)
            {
                _radioBusy = false;
                Render(_bluetooth.Current);
            }
        }
    }

    private void Render(BluetoothSnapshot snapshot)
    {
        _toggle.IsEnabled = _bluetooth.CanControlRadio && !_radioBusy;
        if (!_radioBusy) _toggle.IsOn = snapshot.Radio == BluetoothRadio.On;
        _toggle.Refresh();
        if (snapshot.Equals(_shown)) return;
        _shown = snapshot;

        _list.Children.Clear();
        if (snapshot.Radio is BluetoothRadio.NoAdapter or BluetoothRadio.Unknown)
        {
            _list.Children.Add(Message(snapshot.Radio == BluetoothRadio.NoAdapter ? L.T("Sin Bluetooth", "No Bluetooth") : L.T("Buscando…", "Searching…")));
            return;
        }
        if (snapshot.Devices.Count == 0)
        {
            _list.Children.Add(Message(L.T("No hay dispositivos emparejados", "No paired devices")));
            return;
        }
        foreach (PairedDevice device in snapshot.Devices) _list.Children.Add(CreateRow(device, snapshot.Radio == BluetoothRadio.On));
    }

    private static Border Message(string text)
    {
        TextBlock label = Cells.Label(text, 13);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        label.Margin = new Thickness(8, 0, 8, 0);
        return new Border { Height = 36, Child = label };
    }

    private static Border CreateRow(PairedDevice device, bool radioOn)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        TextBlock glyph = Cells.Glyph(BluetoothText.Glyph, 14);
        glyph.Margin = new Thickness(0, 0, 10, 0);
        glyph.Opacity = device.Connected && radioOn ? 1 : 0.5;

        TextBlock name = Cells.Label(device.Name, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        if (device.Connected)
        {
            TextBlock status = Cells.Label(BluetoothText.ConnectedLabel(L.Current), 12);
            status.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            texts.Children.Add(status);
        }
        Grid.SetColumn(texts, 1);
        grid.Children.Add(glyph);
        grid.Children.Add(texts);

        // Informativa: sin cursor de mano ni apretado; solo el tooltip con el nombre completo.
        return new Border { Height = RowHeight, Child = grid, ToolTip = device.Name, Background = System.Windows.Media.Brushes.Transparent, UseLayoutRounding = true };
    }
}
