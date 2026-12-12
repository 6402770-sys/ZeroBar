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
/// Réplica dibujada por ZeroBar del panel "Distribución del teclado" de Windows 11 (clic del "Idioma de Windows"): encabezado con el atajo
/// (Win + Barra espaciadora), una fila de 56 px por cada perfil de entrada instalado (abreviatura, nombre del idioma, nombre de la distribución; la
/// activa con fondo y una pastilla de acento) y el enlace a la configuración del teclado. Clic en una fila = lo mismo que <see cref="LanguagePanel"/>:
/// se cierra el panel y se pide el cambio a la ventana que estaba en primer plano (<see cref="InputLanguageWatcher.Request"/>). La lista y la
/// activa se releen al abrir (sin timers).
/// </summary>
internal sealed class InputSwitchPanel : FlyoutContent
{
    public const double Width = 340;
    private const double RowHeight = 56;
    private const int MaxHeightRows = 8;

    private readonly InputLanguageWatcher _language;
    private readonly StackPanel _list = new();
    private FlyoutHost? _host;

    public InputSwitchPanel(InputLanguageWatcher language) => _language = language;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();
        root.Children.Add(BuildHeader());
        root.Children.Add(new ThinScrollViewer(RowHeight, MaxHeightRows * RowHeight) { Content = _list });
        root.Children.Add(BuildFooter());
        Render();
        return root;
    }

    public override void OnOpening()
    {
        _language.CaptureForeground(); // antes de que el panel tome el primer plano: a esta ventana se le devuelve al elegir
        Render();
    }

    /// <summary>
    /// El logo de Windows 11 dibujado (cuatro cuadrados de 4 px con 1 px de separación): el glifo de la fuente de íconos no es el logo en todas
    /// las versiones de Segoe Fluent/MDL2 y salía un símbolo raro.
    /// </summary>
    private static UIElement WindowsLogo()
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 2, Width = 9, Height = 9, SnapsToDevicePixels = true };
        for (int i = 0; i < 4; i++)
        {
            var square = new Border { Width = 4, Height = 4, Margin = new Thickness(i % 2 == 0 ? 0 : 1, i < 2 ? 0 : 1, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            square.SetResourceReference(Border.BackgroundProperty, BarResources.Gray);
            grid.Children.Add(square);
        }
        return new Border { Child = grid, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 1, 0) };
    }

    private static UIElement BuildHeader()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 8) };
        TextBlock title = Cells.Label(L.T("Distribución del teclado", "Keyboard layout"), 14);
        title.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(title);

        var hint = new StackPanel { Orientation = Orientation.Horizontal };
        hint.Children.Add(WindowsLogo());
        TextBlock keys = Cells.Label(L.T(" + Barra espaciadora", " + Spacebar"), 11);
        foreach (TextBlock t in new[] { keys })
        {
            t.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            t.VerticalAlignment = VerticalAlignment.Center;
            hint.Children.Add(t);
        }
        var chip = new Border
        {
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(4, 1, 4, 1),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = hint,
        };
        chip.SetResourceReference(Border.BorderBrushProperty, BarResources.Separator);
        row.Children.Add(chip);
        return row;
    }

    private void Render()
    {
        _list.Children.Clear();
        long active = _language.Current.Hkl;
        IReadOnlyList<InputLayout> layouts = KeyboardLayouts.Installed();
        if (layouts.Count == 0)
        {
            TextBlock none = Cells.Label(L.T("No hay distribuciones de teclado", "No keyboard layouts"), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.Margin = new Thickness(8, 0, 8, 0);
            _list.Children.Add(new Border { Height = RowHeight, Child = none });
            return;
        }
        foreach (InputLayout layout in layouts) _list.Children.Add(CreateRow(layout, layout.Hkl == active));
    }

    private UIElement CreateRow(InputLayout layout, bool active)
    {
        var grid = new Grid { Margin = new Thickness(12, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        TextBlock code = Cells.Label(LanguageText.Code(layout), 12);
        code.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(code);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        TextBlock name = Cells.Label(LanguageText.Display(layout.LanguageName), 14);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(name);
        if (layout.LayoutName.Length > 0)
        {
            TextBlock layoutName = Cells.Label(layout.LayoutName, 12);
            layoutName.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            layoutName.TextTrimming = TextTrimming.CharacterEllipsis;
            stack.Children.Add(layoutName);
        }
        Grid.SetColumn(stack, 1);
        grid.Children.Add(stack);

        Border cell = Cells.Cell(double.NaN, RowHeight, grid, PressStyle.Row);
        cell.CornerRadius = new CornerRadius(4);
        cell.VerticalAlignment = VerticalAlignment.Stretch;
        cell.Cursor = Cursors.Hand;
        Cells.OnClick(cell, () =>
        {
            // Primero se devuelve el primer plano a la ventana de antes (con el cambio pedido) y recién después se cierra el panel: si se cerraba
            // antes, Windows activaba la siguiente ventana en el orden Z (cualquiera) y la barra, ya sin primer plano, no podía devolverlo.
            if (active) _language.ReturnForeground();
            else _language.Request(layout.Hkl);
            _host?.Close();
        });

        var host = new Grid { Height = RowHeight, Margin = new Thickness(0, 0, 0, 0) };
        if (active)
        {
            Border background = Cells.Bar(double.NaN, double.NaN, 4, BarResources.Hover);
            host.Children.Add(background);
        }
        host.Children.Add(cell);
        if (active)
        {
            Border pill = Cells.Bar(3, 16, 1.5, BarResources.Accent);
            pill.HorizontalAlignment = HorizontalAlignment.Left;
            pill.VerticalAlignment = VerticalAlignment.Center;
            pill.IsHitTestVisible = false;
            host.Children.Add(pill);
        }
        return host;
    }

    private UIElement BuildFooter()
    {
        var separator = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8), SnapsToDevicePixels = true };
        separator.SetResourceReference(Border.BackgroundProperty, BarResources.Separator);

        TextBlock label = Cells.Label(L.T("Más opciones de teclado", "More keyboard settings"), 12);
        label.Margin = new Thickness(8, 0, 8, 0);
        Border link = Cells.Cell(double.NaN, 32, label, PressStyle.Row);
        link.VerticalAlignment = VerticalAlignment.Top;
        link.Cursor = Cursors.Hand;
        Cells.OnClick(link, () =>
        {
            _host?.Close();
            ShellLauncher.OpenUri(ShellLauncher.LanguageSettingsUri);
        });

        var panel = new StackPanel();
        panel.Children.Add(separator);
        panel.Children.Add(link);
        return panel;
    }
}
