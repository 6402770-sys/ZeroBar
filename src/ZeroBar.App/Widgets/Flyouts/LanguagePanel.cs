using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Idioma (T15b): las distribuciones instaladas (<c>GetKeyboardLayoutList</c>) agrupadas por idioma (encabezado gris con el nombre nativo) con una
/// marca en la activa. Clic en una = <c>WM_INPUTLANGCHANGEREQUEST</c> (wParam 0, lParam = HKL) a la ventana que estaba en primer plano antes de abrir el panel
/// (la barra toma el primer plano al abrirlo: <see cref="InputLanguageWatcher.TargetWindow"/> lleva la última ventana ajena) y se cierra; <see cref="InputLanguageWatcher.Request"/>
/// le devuelve el primer plano para que se siga escribiendo ahí. Pie: Idioma y región.
/// </summary>
internal sealed class LanguagePanel : FlyoutContent
{
    private const double RowHeight = 36, HeaderHeight = 28;
    private const int MaxHeightRows = 9;
    private const string CheckGlyph = "";

    private readonly InputLanguageWatcher _language;
    private readonly StackPanel _list = new();
    private FlyoutHost? _host;
    private LanguageSnapshot _active = LanguageSnapshot.None;
    private IReadOnlyList<InputLanguageGroup> _groups = [];
    private bool _subscribed;

    public LanguagePanel(InputLanguageWatcher language) => _language = language;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();
        TextBlock title = Cells.Label(L.T("Idioma de entrada", "Input language"), 13);
        title.FontWeight = FontWeights.SemiBold;
        root.Children.Add(new Border { Height = 32, Child = title });
        root.Children.Add(new ThinScrollViewer(RowHeight, MaxHeightRows * RowHeight) { Content = _list });
        root.Children.Add(host.CreateFooter(L.T("Idioma y región", "Language & region"), ShellLauncher.LanguageSettingsUri));
        Reload();
        return root;
    }

    public override void OnOpening()
    {
        _language.CaptureForeground(); // antes de que el panel tome el primer plano: a esta ventana se le devuelve al elegir
        if (!_subscribed)
        {
            _subscribed = true;
            _language.Changed += OnChanged;
        }
        Reload();
    }

    public override void OnClosed()
    {
        if (!_subscribed) return;
        _subscribed = false;
        _language.Changed -= OnChanged;
    }

    private void OnChanged(LanguageSnapshot snapshot)
    {
        if (snapshot.Hkl == _active.Hkl) return;
        _active = snapshot;
        Render();
    }

    private void Reload()
    {
        _groups = LanguageText.Group(KeyboardLayouts.Installed());
        _active = _language.Current;
        Render();
    }

    private void Render()
    {
        _list.Children.Clear();
        if (_groups.Count == 0)
        {
            TextBlock none = Cells.Label(L.T("No hay distribuciones de teclado", "No keyboard layouts"), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.Margin = new Thickness(8, 0, 8, 0);
            _list.Children.Add(new Border { Height = RowHeight, Child = none });
            return;
        }
        foreach (InputLanguageGroup group in _groups)
        {
            TextBlock header = Cells.Label(group.LanguageName, 12);
            header.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            header.TextTrimming = TextTrimming.CharacterEllipsis;
            header.Margin = new Thickness(8, 0, 8, 0);
            header.VerticalAlignment = VerticalAlignment.Bottom;
            _list.Children.Add(new Border { Height = HeaderHeight, Child = header, Padding = new Thickness(0, 0, 0, 2) });
            foreach (InputLayout layout in group.Layouts) _list.Children.Add(CreateRow(layout, layout.Hkl == _active.Hkl));
        }
    }

    private Border CreateRow(InputLayout layout, bool active)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        string text = layout.LayoutName.Length > 0 ? layout.LayoutName : LanguageText.Display(layout.LanguageName);
        TextBlock name = Cells.Label(text, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        grid.Children.Add(name);
        if (active)
        {
            TextBlock check = Cells.Glyph(CheckGlyph, 12);
            check.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Accent);
            check.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(check, 1);
            grid.Children.Add(check);
        }

        Border row = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.ToolTip = $"{LanguageText.Display(layout.LanguageName)} · {text}";
        if (!active) row.Cursor = Cursors.Hand;
        Cells.OnClick(row, () =>
        {
            // Primero se devuelve el primer plano a la ventana de antes (con el cambio pedido) y recién después se cierra el panel: si se cerraba
            // antes, Windows activaba la siguiente ventana en el orden Z (cualquiera) y la barra, ya sin primer plano, no podía devolverlo.
            if (active) _language.ReturnForeground();
            else _language.Request(layout.Hkl);
            _host?.Close();
        });
        return row;
    }
}
