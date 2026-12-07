using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de la Papelera (T15c): título, cantidad en 20 px SemiBold y tamaño en gris; botones "Abrir" (la Papelera en el Explorador, cierra el panel)
/// y "Vaciar" (<c>SHEmptyRecycleBin</c> con la barra de propietaria, para que Windows muestre su propia confirmación; apagado si está vacía; cierra
/// el panel y la llamada corre en un hilo STA aparte). Pie: Configuración de almacenamiento. Mientras está abierto escucha al vigilante y pide una
/// consulta nueva al abrirse.
/// </summary>
internal sealed class RecycleBinPanel : FlyoutContent
{
    private readonly RecycleBinWatcher _bin;
    private readonly Func<nint> _owner;
    private readonly TextBlock _count = Cells.Label("", 20), _size = Cells.Label("", 13);
    private Border? _emptyButton;
    private FlyoutHost? _host;
    private RecycleBinSnapshot _shown = RecycleBinSnapshot.Unknown;
    private bool _subscribed;

    public RecycleBinPanel(RecycleBinWatcher bin, Func<nint> owner)
    {
        _bin = bin;
        _owner = owner;
    }

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();
        TextBlock title = Cells.Label(L.T("Papelera", "Recycle Bin"), 13);
        title.FontWeight = FontWeights.SemiBold;
        root.Children.Add(new Border { Height = 32, Child = title });

        _count.FontWeight = FontWeights.SemiBold;
        _size.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        var info = new StackPanel { Margin = new Thickness(0, 4, 0, 12) };
        info.Children.Add(_count);
        info.Children.Add(_size);
        root.Children.Add(info);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        Border open = FlyoutHost.CreateTextButton(L.T("Abrir", "Open"), () =>
        {
            host.Close();
            ShellLauncher.OpenUri(ShellLauncher.RecycleBinUri);
        });
        _emptyButton = FlyoutHost.CreateTextButton(L.T("Vaciar", "Empty"), EmptyBin);
        _emptyButton.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(open);
        buttons.Children.Add(_emptyButton);
        root.Children.Add(buttons);

        root.Children.Add(host.CreateFooter(L.T("Configuración de almacenamiento", "Storage settings"), ShellLauncher.StorageSettingsUri));
        Show(_bin.Current);
        return root;
    }

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _bin.Changed += Show;
        }
        Show(_bin.Current);
        _bin.Requery();
    }

    public override void OnClosed()
    {
        if (!_subscribed) return;
        _subscribed = false;
        _bin.Changed -= Show;
    }

    private void Show(RecycleBinSnapshot snapshot)
    {
        _shown = snapshot;
        Lang lang = L.Current;
        _count.Text = RecycleBinText.PanelCount(snapshot, lang);
        string size = RecycleBinText.PanelSize(snapshot, lang);
        _size.Text = size;
        _size.Visibility = size.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_emptyButton is { } button)
        {
            bool enabled = !snapshot.IsEmpty && snapshot.Known; // apagado: sin nada que vaciar (o sin saber todavía)
            button.IsHitTestVisible = enabled;
            button.Opacity = enabled ? 1 : 0.4;
        }
    }

    private void EmptyBin()
    {
        if (_shown.IsEmpty || !_shown.Known) return;
        _host?.Close();
        _bin.EmptyWithConfirmation(_owner());
    }
}
