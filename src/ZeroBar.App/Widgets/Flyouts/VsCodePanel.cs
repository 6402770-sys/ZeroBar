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
/// Panel de VS Code (T17g): encabezado de 32 ("VS Code" 13 SemiBold y el botón "Nueva ventana" a la derecha) y una fila de 36 por reciente (glifo de
/// 16 de carpeta, archivo, workspace o remoto; nombre de 13 y debajo la ruta en gris de 11, los dos con puntos suspensivos; la ruta completa en el tooltip)
/// en un <see cref="ThinScrollViewer"/> de hasta 360. El clic lanza <c>Code.exe</c> con los argumentos como lista y cierra el panel. La lista se lee al
/// abrir, fuera del hilo de UI. Sin recientes: "Sin recientes" en gris; sin VS Code: solo el mensaje.
/// </summary>
internal sealed class VsCodePanel(int max) : FlyoutContent
{
    private const double RowHeight = 36, ListMaxHeight = 360;

    private readonly Border _body = new();
    private Border? _newWindow;
    private FlyoutHost? _host;
    private VsCodeInstall? _install;
    private int _version;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        TextBlock title = Cells.Label("VS Code", 13);
        title.FontWeight = FontWeights.SemiBold;
        _newWindow = FlyoutHost.CreateTextButton(L.T("Nueva ventana", "New window"), () => Launch(VsCodeText.NewWindowArguments));
        _newWindow.HorizontalAlignment = HorizontalAlignment.Right;
        _newWindow.VerticalAlignment = VerticalAlignment.Center;
        var header = new Grid { Height = 32 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(title);
        Grid.SetColumn(_newWindow, 1);
        header.Children.Add(_newWindow);

        var root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(_body);
        return root;
    }

    public override void OnOpening()
    {
        _install = VsCodeRecents.Locate();
        if (_newWindow is not null) _newWindow.Visibility = _install is null ? Visibility.Collapsed : Visibility.Visible;
        if (_install is null)
        {
            _version++;
            _body.Child = Message(VsCodeText.NotFoundTip(L.Current));
            return;
        }
        _body.Child = null;
        _ = LoadAsync(_install, ++_version);
    }

    public override void OnClosed()
    {
        _version++;
        _body.Child = null;
    }

    private async Task LoadAsync(VsCodeInstall install, int version)
    {
        try
        {
            VsCodeRecentsResult result = await VsCodeRecents.ReadAsync(install, max);
            if (version != _version) return;
            Lang lang = L.Current;
            _body.Child = !result.Ok ? Message(VsCodeText.ReadFailedText(lang))
                : result.Items.Count == 0 ? Message(VsCodeText.EmptyText(lang))
                : BuildList(result.Items);
        }
        catch (Exception ex)
        {
            Log.Warn("vscode: no se pudo armar el panel", ex);
        }
    }

    private static UIElement Message(string text)
    {
        TextBlock label = Cells.Label(text, 13);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(0, 4, 0, 4);
        return label;
    }

    private UIElement BuildList(IReadOnlyList<VsCodeRecent> items)
    {
        var list = new StackPanel();
        foreach (VsCodeRecent recent in items) list.Children.Add(CreateRow(recent));
        return new ThinScrollViewer(RowHeight, ListMaxHeight) { Content = list };
    }

    private Border CreateRow(VsCodeRecent recent)
    {
        TextBlock glyph = Cells.Glyph(VsCodeText.Glyph(recent), 16);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        TextBlock name = Cells.Label(recent.Name, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        TextBlock detail = Cells.Label(recent.Detail, 11);
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        detail.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        texts.Children.Add(name);
        texts.Children.Add(detail);

        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(texts, 1);
        grid.Children.Add(glyph);
        grid.Children.Add(texts);

        Border row = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Cursor = Cursors.Hand;
        row.ToolTip = recent.Detail;
        Cells.OnClick(row, () => Launch(VsCodeText.LaunchArguments(recent)));
        return row;
    }

    private void Launch(IReadOnlyList<string> arguments)
    {
        _host?.Close();
        if (_install is not { } install) return;
        NativeWindow.AllowAnyForeground(); // la barra recibió el clic: le cede el primer plano a VS Code
        _ = Task.Run(() =>
        {
            try { VsCodeRecents.Launch(install, arguments); }
            catch (Exception ex) { Log.Warn($"vscode: no se pudo lanzar '{install.ExePath}'", ex); }
        });
    }
}
