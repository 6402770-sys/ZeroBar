using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Wi-Fi (F3): interruptor del radio, tarjeta de la conexión actual (con "Desconectar" si es Wi-Fi), redes cercanas y el pie a
/// Configuración. Todo es bajo demanda: al abrirse pinta al instante con el último reporte y el estado del vigilante de red, pide acceso
/// y escanea una sola vez (<see cref="WifiService"/>) y repinta; mientras está abierto solo escucha los cambios del vigilante.
/// <para>
/// Clic en una red: las empresariales (802.1X) abren Configuración; si no, la fila se expande con la casilla "Conectar automáticamente"
/// y el botón "Conectar". Este intenta sin contraseña (sirve para redes abiertas y perfiles guardados) y, si hace falta clave, aparece
/// la caja de contraseña debajo de la casilla (que se conserva). Hay a lo sumo una fila activa
/// (expandida o conectando) y mientras conecta las otras no responden.
/// </para>
/// <para>
/// Resultados que llegan tarde (el panel se cerró o se abrió de nuevo, o se canceló la fila) se ignoran: cada apertura sube
/// <c>_generation</c> y cada intento de conexión <c>_op</c>. Los <c>await</c> de WinRT vuelven al hilo de UI por el contexto de
/// sincronización de WPF; el servicio no toca controles.
/// </para>
/// <para>
/// Foco: la caja de contraseña toma el foco del teclado dentro del marco del popup (<c>Keyboard.Focus</c>), así
/// <see cref="PopupDismiss"/> no ve que "el foco salió". Antes de ocultar o quitar el control con foco se lo devuelve al marco
/// (<see cref="FlyoutHost.FocusFrame"/>), si no el panel se cerraría solo. Esc: el marco lo ve primero, así que lo consulta con
/// <see cref="OnEscape"/> y solo cierra el panel si no había una fila activa.
/// </para>
/// </summary>
internal sealed class WifiPanel : FlyoutContent
{
    private const double RowHeight = 40;
    private const int MaxVisibleRows = 8;
    private const int FadeMs = 120;
    private const string ChevronGlyph = "";

    private static readonly Brush ErrorBrush = Frozen(Color.FromRgb(0xF2, 0x6B, 0x6B));
    private static ControlTemplate? s_passwordTemplate;

    private readonly WifiService _wifi;
    private readonly NetworkStatusWatcher _network;
    private readonly ToggleSwitch _toggle = new();
    private readonly Border _cardHost = new();
    private readonly Grid _availableRow = new();
    private readonly TextBlock _searching;
    private readonly StackPanel _list = new();
    private FlyoutHost? _host;
    private Dispatcher? _dispatcher;

    private IReadOnlyList<WifiNetwork> _raw = [];
    private NetworkSnapshot? _shownCard;
    private NetworkRow? _active; // la fila expandida o conectando (a lo sumo una)
    private bool _autoConnect = true; // última elección de la casilla: default de la próxima fila que se expanda (no se guarda en disco)
    private int _generation, _op;
    private bool _subscribed, _scanning, _scanned, _busy, _radioBusy, _listDirty;

    public WifiPanel(WifiService wifi, NetworkStatusWatcher network)
    {
        _wifi = wifi;
        _network = network;
        _searching = Cells.Label(WifiText.Searching(L.Current), 12, TextAlignment.Right);
    }

    // ---- Armado ----

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();

        // Encabezado (32): título y interruptor.
        var header = new Grid { Height = 32 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock title = Cells.Label("Wi-Fi", 13);
        title.FontWeight = FontWeights.SemiBold;
        _toggle.VerticalAlignment = VerticalAlignment.Center;
        _toggle.IsEnabled = false;
        _toggle.Clicked += OnToggleClicked;
        Grid.SetColumn(_toggle, 1);
        header.Children.Add(title);
        header.Children.Add(_toggle);
        root.Children.Add(header);

        _cardHost.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(_cardHost);

        // "Redes disponibles" y, mientras escanea, "Buscando…".
        _availableRow.Margin = new Thickness(0, 12, 0, 4);
        _availableRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _availableRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock label = Cells.Label(L.T("Redes disponibles", "Available networks"), 12);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _searching.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _searching.Visibility = Visibility.Hidden;
        Grid.SetColumn(_searching, 1);
        _availableRow.Children.Add(label);
        _availableRow.Children.Add(_searching);
        root.Children.Add(_availableRow);

        root.Children.Add(new ThinScrollViewer(RowHeight, MaxVisibleRows * RowHeight) { Content = _list });

        root.Children.Add(host.CreateFooter(L.T("Más opciones de red", "More network settings"), ShellLauncher.WifiSettingsUri));
        _dispatcher = root.Dispatcher;
        return root;
    }

    // ---- Apertura y cierre ----

    public override void OnOpening()
    {
        int generation = ++_generation;
        _op++;
        _busy = _radioBusy = _scanning = _scanned = false;
        _active = null;
        _listDirty = false;
        _shownCard = null;
        if (!_subscribed)
        {
            _subscribed = true;
            _network.Changed += OnNetworkChanged;
        }
        _network.Refresh(); // las barras de señal no avisan
        _raw = _wifi.Cached(); // instantáneo: lo último que vio el adaptador
        _scanning = true;
        RenderAll();
        _ = RefreshAsync(generation);
    }

    public override void OnClosed()
    {
        _generation++;
        _op++;
        _busy = _radioBusy = _scanning = false;
        if (_subscribed)
        {
            _subscribed = false;
            _network.Changed -= OnNetworkChanged;
        }
        // Soltar la contraseña tipeada: la lista se rearma en la próxima apertura.
        _active?.Password.Clear();
        _active = null;
        _list.Children.Clear();
    }

    /// <summary>Esc: si hay una fila expandida o conectando, la cierra (y el panel sigue abierto); si no, el panel se cierra.</summary>
    public override bool OnEscape()
    {
        if (_active is null) return false;
        AbortActive();
        return true;
    }

    /// <summary>Pide acceso y escanea una vez; los resultados se descartan si el panel se cerró o se volvió a abrir mientras tanto.</summary>
    private async Task RefreshAsync(int generation)
    {
        try
        {
            WifiAccess access = await _wifi.InitAsync();
            if (generation != _generation) return;
            _scanning = access == WifiAccess.Allowed && _wifi.RadioOn != false;
            _raw = _wifi.Cached();
            RenderAll();
            if (_scanning)
            {
                IReadOnlyList<WifiNetwork> found = await _wifi.ScanAsync();
                if (generation != _generation) return;
                _raw = found;
                _scanned = true;
                LogScan(found);
            }
            _scanning = false;
            RenderAll();
        }
        catch (Exception ex)
        {
            Log.Warn("panel de Wi-Fi: falló la actualización", ex);
            if (generation == _generation)
            {
                _scanning = false;
                RenderAll();
            }
        }
    }

    /// <summary>Diagnóstico: cuántas redes trajo el reporte y cuántas quedan en la lista (sin SSIDs en el log).</summary>
    private void LogScan(IReadOnlyList<WifiNetwork> found)
    {
        string? connected = _network.Current is { Kind: NetworkKind.WiFi } card ? card.Name : null;
        Log.Info($"panel de Wi-Fi: escaneo: {found.Count} redes en el reporte, {WifiList.Arrange(found, connected).Count} tras ordenar");
    }

    // ---- Interruptor del radio ----

    private void OnToggleClicked()
    {
        if (_radioBusy || !_wifi.CanControlRadio) return;
        _ = SetRadioAsync(_wifi.RadioOn != true, _generation);
    }

    private async Task SetRadioAsync(bool on, int generation)
    {
        try
        {
            _radioBusy = true;
            _toggle.IsOn = on; // se ve el cambio al instante; si Windows lo rechaza vuelve al estado real
            bool ok = await _wifi.SetRadioAsync(on);
            if (generation != _generation) return;
            _radioBusy = false;
            RenderAll();
            if (ok && on && !_scanned && _wifi.Access == WifiAccess.Allowed)
            {
                _scanning = true;
                RenderAll();
                IReadOnlyList<WifiNetwork> found = await _wifi.ScanAsync();
                if (generation != _generation) return;
                _raw = found;
                _scanned = true;
                LogScan(found);
                _scanning = false;
                RenderAll();
            }
        }
        catch (Exception ex)
        {
            Log.Warn("panel de Wi-Fi: falló el interruptor", ex);
            if (generation == _generation)
            {
                _radioBusy = _scanning = false;
                RenderAll();
            }
        }
    }

    // ---- Pintado ----

    private void OnNetworkChanged(NetworkSnapshot snapshot)
    {
        RenderCard();
        RenderList();
    }

    private void RenderAll()
    {
        UpdateHeader();
        RenderCard();
        RenderList();
    }

    private void UpdateHeader()
    {
        _toggle.IsEnabled = _wifi.CanControlRadio && !_radioBusy;
        if (!_radioBusy) _toggle.IsOn = _wifi.RadioOn == true;
        _toggle.Refresh();
        ShowSearching(_scanning);
    }

    /// <summary>Tarjeta de la conexión actual (nada si no hay). Se rearma solo si cambió la instantánea del vigilante.</summary>
    private void RenderCard()
    {
        NetworkSnapshot snapshot = _network.Current;
        if (snapshot == _shownCard) return;
        _shownCard = snapshot;
        _cardHost.Child = snapshot.Kind == NetworkKind.Disconnected ? null : CreateCard(snapshot);
    }

    private UIElement CreateCard(NetworkSnapshot snapshot)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock glyph = Cells.Glyph(NetworkText.Glyph(snapshot), 16);
        glyph.Margin = new Thickness(0, 0, 10, 0);

        string name = snapshot.Kind switch
        {
            NetworkKind.WiFi => string.IsNullOrWhiteSpace(snapshot.Name) ? "Wi-Fi" : snapshot.Name,
            NetworkKind.Cellular => string.IsNullOrWhiteSpace(snapshot.Name) ? L.T("Datos móviles", "Mobile data") : snapshot.Name,
            _ => "Ethernet",
        };
        TextBlock nameText = Cells.Label(name, 13);
        nameText.FontWeight = FontWeights.SemiBold;
        nameText.TextTrimming = TextTrimming.CharacterEllipsis;
        TextBlock status = Cells.Label(WifiText.Connected(snapshot.Internet, L.Current), 12);
        status.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(nameText);
        texts.Children.Add(status);
        Grid.SetColumn(texts, 1);

        grid.Children.Add(glyph);
        grid.Children.Add(texts);
        if (snapshot.Kind == NetworkKind.WiFi)
        {
            Border disconnect = FlyoutHost.CreateTextButton(L.T("Desconectar", "Disconnect"), OnDisconnect);
            disconnect.Margin = new Thickness(8, 0, 0, 0);
            disconnect.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(disconnect, 2);
            grid.Children.Add(disconnect);
        }

        var card = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Child = grid, ToolTip = name, UseLayoutRounding = true };
        card.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
        return card;
    }

    private void OnDisconnect()
    {
        _wifi.Disconnect();
        _network.Refresh(); // el aviso del sistema llega solo; esto adelanta lo que ya se sepa
    }

    /// <summary>La lista de redes o, en su lugar, el estado especial (sin permiso, sin adaptador, radio apagado). Si hay una fila activa se difiere.</summary>
    private void RenderList()
    {
        if (_active is not null)
        {
            _listDirty = true; // no se rearma bajo los pies de la caja de contraseña
            return;
        }
        _listDirty = false;
        if (_list.IsKeyboardFocusWithin) _host?.FocusFrame();
        _list.Children.Clear();

        bool radioOff = _wifi.Access == WifiAccess.Allowed && _wifi.RadioOn == false;
        bool special = _wifi.Access is WifiAccess.Denied or WifiAccess.NoAdapter || radioOff;
        _availableRow.Visibility = special ? Visibility.Collapsed : Visibility.Visible;
        ShowSearching(_scanning);

        Lang lang = L.Current;
        if (_wifi.Access == WifiAccess.Denied)
        {
            TextBlock text = Cells.Label(WifiText.NeedsLocation(lang), 12);
            text.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            text.TextWrapping = TextWrapping.Wrap;
            text.Margin = new Thickness(8, 12, 8, 4);
            _list.Children.Add(text);
            _list.Children.Add(CreateLinkRow(L.T("Configuración de ubicación", "Location settings"), ShellLauncher.LocationSettingsUri));
            return;
        }
        if (_wifi.Access == WifiAccess.NoAdapter)
        {
            _list.Children.Add(CreateMessage(WifiText.NoAdapter(lang)));
            return;
        }
        if (radioOff)
        {
            _list.Children.Add(CreateMessage(WifiText.RadioOff(lang)));
            return;
        }

        string? connected = _shownCard is { Kind: NetworkKind.WiFi } ? _shownCard.Name : null;
        IReadOnlyList<WifiNetwork> networks = WifiList.Arrange(_raw, connected);
        foreach (WifiNetwork network in networks) _list.Children.Add(CreateRow(network).Root);
        if (networks.Count == 0 && !_scanning && _wifi.Access == WifiAccess.Allowed) _list.Children.Add(CreateMessage(WifiText.NoNetworks(lang)));
    }

    private static UIElement CreateMessage(string text)
    {
        TextBlock message = Cells.Label(text, 13);
        message.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        message.Margin = new Thickness(8, 0, 8, 0);
        return new Border { Height = RowHeight, Child = message };
    }

    /// <summary>Fila de 32 con texto y chevron que abre <paramref name="uri"/> y cierra el panel (como el pie).</summary>
    private UIElement CreateLinkRow(string text, string uri)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock chevron = Cells.Glyph(ChevronGlyph, 12);
        Grid.SetColumn(chevron, 1);
        grid.Children.Add(Cells.Label(text, 13));
        grid.Children.Add(chevron);

        Border row = Cells.Cell(double.NaN, 32, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Cursor = Cursors.Hand;
        OnClick(row, () => OpenAndClose(uri));
        return row;
    }

    private void OpenAndClose(string uri)
    {
        _host?.Close();
        ShellLauncher.OpenUri(uri);
    }

    // ---- Filas ----

    /// <summary>Una red de la lista: cabecera de 40 y, debajo, la parte que se expande (contraseña, mensaje, link, botones).</summary>
    private sealed class NetworkRow
    {
        public required WifiNetwork Network { get; init; }
        public required StackPanel Root { get; init; }
        public required TextBlock Sub { get; init; }
        public required StackPanel Expansion { get; init; }
        public required FlatCheckBox AutoBox { get; init; }
        public required UIElement QuickConnect { get; init; }
        public required PasswordBox Password { get; init; }
        public required TextBlock Message { get; init; }
        public required UIElement Link { get; init; }
        public required UIElement Buttons { get; init; }
    }

    private NetworkRow CreateRow(WifiNetwork network)
    {
        // Cabecera: [barras 16] [nombre 13 / subtítulo 12] [candado 12].
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock bars = Cells.Glyph(WifiText.Glyph(network.Bars), 16);
        TextBlock name = Cells.Label(network.Ssid, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        TextBlock sub = Cells.Label("", 12);
        sub.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        sub.Visibility = Visibility.Collapsed;
        var texts = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(sub);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(bars);
        grid.Children.Add(texts);
        if (network.Secured)
        {
            TextBlock padlock = Cells.Glyph(WifiText.LockGlyph, 12);
            padlock.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            Grid.SetColumn(padlock, 2);
            grid.Children.Add(padlock);
        }
        Border headerCell = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        headerCell.VerticalAlignment = VerticalAlignment.Top;
        headerCell.ToolTip = network.Ssid;
        headerCell.Cursor = Cursors.Hand;

        // Parte expandible.
        PasswordBox password = CreatePasswordBox();
        TextBlock message = Cells.Label("", 12);
        message.Foreground = ErrorBrush;
        message.TextWrapping = TextWrapping.Wrap;
        message.Margin = new Thickness(0, 6, 0, 0);
        message.Visibility = Visibility.Collapsed;
        TextBlock link = Cells.Label(L.T("Abrir Configuración", "Open Settings"), 12);
        link.TextDecorations = TextDecorations.Underline;
        link.Cursor = Cursors.Hand;
        link.HorizontalAlignment = HorizontalAlignment.Left;
        link.Background = Brushes.Transparent; // área de clic más cómoda que solo las letras
        link.Margin = new Thickness(0, 4, 0, 0);
        link.Visibility = Visibility.Collapsed;
        OnClick(link, () => OpenAndClose(ShellLauncher.WifiSettingsUri));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        var expansion = new StackPanel { Margin = new Thickness(8, 0, 8, 8), Visibility = Visibility.Collapsed };

        // Casilla "Conectar automáticamente" y, a la derecha, "Conectar" (este último solo mientras no se pide contraseña).
        var autoBox = new FlatCheckBox(WifiText.ConnectAutomatically(L.Current)) { IsChecked = _autoConnect, VerticalAlignment = VerticalAlignment.Center };
        autoBox.Toggled += value => _autoConnect = value;
        var autoRow = new Grid();
        autoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        autoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        autoRow.Children.Add(autoBox);
        NetworkRow? self = null;
        Border quick = FlyoutHost.CreateTextButton(WifiText.Connect(L.Current), () => { if (self is not null) QuickConnect(self); }, primary: true);
        quick.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(quick, 1);
        autoRow.Children.Add(quick);
        expansion.Children.Add(autoRow);
        password.Margin = new Thickness(0, 8, 0, 0);
        expansion.Children.Add(password);
        expansion.Children.Add(message);
        expansion.Children.Add(link);
        expansion.Children.Add(buttons);

        var root = new StackPanel();
        root.Children.Add(headerCell);
        root.Children.Add(expansion);
        var row = new NetworkRow
        {
            Network = network,
            Root = root,
            Sub = sub,
            Expansion = expansion,
            AutoBox = autoBox,
            QuickConnect = quick,
            Password = password,
            Message = message,
            Link = link,
            Buttons = buttons,
        };

        Border cancel = FlyoutHost.CreateTextButton(L.T("Cancelar", "Cancel"), () => { if (_active == row) AbortActive(); });
        Border connect = FlyoutHost.CreateTextButton(WifiText.Connect(L.Current), () => Submit(row), primary: true);
        connect.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(cancel);
        buttons.Children.Add(connect);

        password.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Submit(row);
        };
        password.PasswordChanged += (_, _) => message.Visibility = Visibility.Collapsed; // escribir de nuevo borra el aviso
        self = row;
        OnClick(headerCell, () => OnRowClick(row));
        return row;
    }

    private static PasswordBox CreatePasswordBox()
    {
        var box = new PasswordBox
        {
            Height = 32,
            Padding = new Thickness(8, 0, 8, 0),
            FontSize = 13,
            FontFamily = Cells.TextFont,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            VerticalContentAlignment = VerticalAlignment.Center,
            FocusVisualStyle = null,
            Template = PasswordTemplate(),
            Visibility = Visibility.Collapsed,
        };
        box.SetResourceReference(Control.BorderBrushProperty, BarResources.FlyoutBorder);
        box.SetResourceReference(Control.ForegroundProperty, BarResources.Text);
        box.SetResourceReference(PasswordBox.CaretBrushProperty, BarResources.Text);
        return box;
    }

    /// <summary>Plantilla mínima: borde redondeado (radio 4) con el contenido; sin el botón de revelar ni los estados de Wpf.Ui.</summary>
    private static ControlTemplate PasswordTemplate()
    {
        if (s_passwordTemplate is not null) return s_passwordTemplate;
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.SnapsToDevicePixelsProperty, true);
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var host = new FrameworkElementFactory(typeof(ScrollViewer));
        host.Name = "PART_ContentHost";
        host.SetValue(UIElement.FocusableProperty, false);
        host.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        border.AppendChild(host);
        var template = new ControlTemplate(typeof(PasswordBox)) { VisualTree = border };
        template.Seal();
        return s_passwordTemplate = template;
    }

    // ---- Interacción con las filas ----

    private void OnRowClick(NetworkRow row)
    {
        if (_busy) return; // mientras conecta, ninguna fila responde
        if (_active == row)
        {
            AbortActive(); // clic en la fila abierta = plegarla
            return;
        }
        if (_active is not null) AbortActive();
        if (row.Network.Enterprise)
        {
            OpenAndClose(ShellLauncher.WifiSettingsUri); // 802.1X: Windows pide usuario y certificado; no se intenta desde acá
            return;
        }
        // Se expande con la casilla y el botón; conectar es un segundo paso.
        _active = row;
        row.AutoBox.IsChecked = _autoConnect;
        Expand(row, passwordMode: false, message: null, showLink: false);
    }

    private void QuickConnect(NetworkRow row)
    {
        if (_busy || _active != row) return;
        _ = ConnectAsync(row, null);
    }

    private void Submit(NetworkRow row)
    {
        if (_busy || _active != row) return;
        string password = row.Password.Password;
        if (password.Length == 0) return;
        _ = ConnectAsync(row, password);
    }

    private async Task ConnectAsync(NetworkRow row, string? password)
    {
        int generation = _generation;
        int op = ++_op;
        try
        {
            _busy = true;
            _active = row;
            row.Message.Visibility = Visibility.Collapsed;
            SetSub(row, WifiText.Connecting(L.Current));
            WifiConnectResult result = await _wifi.ConnectAsync(row.Network.Ssid, password, row.AutoBox.IsChecked);
            if (generation != _generation || op != _op) return; // el panel se cerró o la fila se canceló
            _busy = false;
            SetSub(row, null);
            Apply(row, result, password is not null);
        }
        catch (Exception ex)
        {
            Log.Warn("panel de Wi-Fi: falló la conexión", ex);
            if (generation != _generation || op != _op) return;
            _busy = false;
            SetSub(row, null);
            Apply(row, WifiConnectResult.Failed, password is not null);
        }
    }

    private void Apply(NetworkRow row, WifiConnectResult result, bool hadPassword)
    {
        switch (result)
        {
            case WifiConnectResult.Success:
                CollapseRow(row);
                _active = null;
                _network.Refresh(); // la tarjeta se arma con lo que ya sepa el vigilante; su aviso llega solo
                RenderAll();
                break;
            case WifiConnectResult.NeedsPassword:
                Expand(row, passwordMode: true, message: null, showLink: false);
                break;
            case WifiConnectResult.WrongPassword:
                Expand(row, passwordMode: true, WifiText.WrongPassword(L.Current), showLink: false);
                break;
            default:
                // Con la caja abierta sigue abierta (se puede reintentar); si se intentó sin contraseña, solo aviso y link.
                Expand(row, passwordMode: hadPassword || row.Password.Visibility == Visibility.Visible, WifiText.Failed(L.Current), showLink: true);
                break;
        }
    }

    private void Expand(NetworkRow row, bool passwordMode, string? message, bool showLink)
    {
        bool entering = row.Expansion.Visibility != Visibility.Visible;
        row.Expansion.Visibility = Visibility.Visible;
        row.QuickConnect.Visibility = passwordMode ? Visibility.Collapsed : Visibility.Visible;
        row.Password.Visibility = passwordMode ? Visibility.Visible : Visibility.Collapsed;
        row.Buttons.Visibility = passwordMode ? Visibility.Visible : Visibility.Collapsed;
        row.Message.Text = message ?? "";
        row.Message.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        row.Link.Visibility = showLink ? Visibility.Visible : Visibility.Collapsed;
        if (entering) Motion.Enter(row.Expansion, -6, 150); // el área nueva entra con fundido y 6 px desde arriba
        if (!passwordMode && row.Password.IsKeyboardFocusWithin) _host?.FocusFrame();
        // Después del layout: el control recién visible ya puede tomar el foco, y la fila se trae a la vista dentro del scroll.
        (_dispatcher ?? row.Root.Dispatcher).BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_active != row || !row.Expansion.IsVisible) return;
            if (passwordMode && row.Password.IsVisible)
            {
                Keyboard.Focus(row.Password); // dentro del marco: PopupDismiss no ve que el foco salga
                row.Password.SelectAll();
            }
            row.Root.BringIntoView();
        });
    }

    /// <summary>Pliega la fila (olvida la contraseña, esconde mensaje y link). Antes devuelve el foco al marco para que el panel no se cierre.</summary>
    private void CollapseRow(NetworkRow row)
    {
        if (row.Expansion.IsKeyboardFocusWithin) _host?.FocusFrame();
        row.Password.Clear();
        row.Expansion.Visibility = Visibility.Collapsed;
        row.Message.Visibility = Visibility.Collapsed;
        row.Link.Visibility = Visibility.Collapsed;
        SetSub(row, null);
    }

    /// <summary>Cancela lo que haga la fila activa (un resultado que llegue después se ignora), la pliega y rearma la lista si quedó pendiente.</summary>
    private void AbortActive()
    {
        if (_active is not { } row) return;
        _op++;
        _busy = false;
        CollapseRow(row);
        _active = null;
        if (_listDirty) RenderList();
    }

    // "Conectando…" aparece con un fundido de 120 ms (solo al pasar de oculto a visible; cambiar el texto no lo repite).
    private static void SetSub(NetworkRow row, string? text)
    {
        bool appearing = text is not null && row.Sub.Visibility != Visibility.Visible;
        row.Sub.Text = text ?? "";
        row.Sub.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (appearing) Motion.FadeIn(row.Sub, FadeMs);
    }

    // "Buscando…": oculto ocupa su lugar (Hidden); al aparecer entra con fundido de 120 ms.
    private void ShowSearching(bool show)
    {
        bool appearing = show && _searching.Visibility != Visibility.Visible;
        _searching.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        if (appearing) Motion.FadeIn(_searching, FadeMs);
    }

    // ---- Utilidades ----

    /// <summary>Clic = apretar y soltar sobre el mismo elemento (como el resto de los paneles); marca el evento como manejado.</summary>
    private static void OnClick(UIElement element, Action action)
    {
        bool pressed = false;
        element.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
        element.MouseLeave += (_, _) => pressed = false;
        element.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            e.Handled = true;
            action();
        };
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
