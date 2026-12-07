using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ZeroBar.App.Tasks;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del Selector de ventanas (T17a): caja de búsqueda arriba (con foco al abrir) y, debajo, una fila de 40 px por ventana abierta (las
/// mismas que Tareas, la activada más recientemente primero): ícono de 20 px, título (13, con puntos suspensivos) y, si no lo repite, el nombre
/// de la app en gris (11). Con el mouse encima aparece el botón de cerrar la ventana. Escribir filtra (<see cref="WindowSwitcherText.Filter"/>);
/// Arriba/Abajo mueven la fila resaltada (mismo relleno que el hover), Enter la activa y Esc cierra. Clic = activar y cerrar el panel; clic con
/// la rueda = cerrar esa ventana. La lista se rearma con los cambios de <see cref="TasksModel"/> solo mientras el panel está abierto.
/// </summary>
internal sealed class WindowSwitcherPanel(TasksModel tasks) : FlyoutContent
{
    private const double RowHeight = 40, ListMaxHeight = 360;

    private readonly StackPanel _list = new();
    private FlyoutHost? _host;
    private TextBox? _box;
    private IReadOnlyList<SwitcherEntry> _all = [];
    private IReadOnlyList<SwitcherEntry> _shown = [];
    private readonly List<Border> _highlights = [];
    private readonly List<Border> _rows = [];
    private int _highlight = -1;
    private bool _subscribed, _open;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();

        TextBox box = _box = FlatTextBox.Create();
        box.TextChanged += (_, _) => { _highlight = 0; Render(); };
        box.PreviewKeyDown += OnBoxKey;
        root.Children.Add(FlatTextBox.WithHint(box, WindowSwitcherText.SearchHint(L.Current)));

        _list.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(new ThinScrollViewer(RowHeight, ListMaxHeight) { Content = _list });
        return root;
    }

    public override void OnOpening()
    {
        _open = true;
        if (!_subscribed)
        {
            _subscribed = true;
            tasks.Changed += OnTasksChanged;
        }
        if (_box is { } box && box.Text.Length > 0) box.Clear();
        _highlight = 0;
        Reload();
        // El popup recién se abre después de OnOpening: el foco va a la caja cuando ya está en pantalla.
        _box?.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!_open || _box is null || !_box.IsVisible) return;
            _box.Focus();
            Keyboard.Focus(_box);
        });
    }

    public override void OnClosed()
    {
        _open = false;
        if (!_subscribed) return;
        _subscribed = false;
        tasks.Changed -= OnTasksChanged;
    }

    // ---- Datos ----

    private void OnTasksChanged()
    {
        long keep = _highlight >= 0 && _highlight < _shown.Count ? _shown[_highlight].Window.Handle : 0;
        Reload();
        if (keep != 0)
        {
            int at = _shown.ToList().FindIndex(e => e.Window.Handle == keep);
            if (at >= 0) { _highlight = at; Paint(); }
        }
    }

    private void Reload()
    {
        _all = WindowSwitcherText.Build(tasks.Buttons);
        Render();
    }

    // ---- Filas ----

    private void Render()
    {
        string query = _box?.Text ?? "";
        _shown = WindowSwitcherText.Filter(_all, query);
        _list.Children.Clear();
        _rows.Clear();
        _highlights.Clear();
        if (_shown.Count == 0)
        {
            _highlight = -1;
            TextBlock none = Cells.Label(WindowSwitcherText.EmptyText(query.Trim().Length > 0, L.Current), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.Margin = new Thickness(8, 0, 8, 0);
            _list.Children.Add(new Border { Height = RowHeight, Child = none });
            return;
        }
        _highlight = Math.Clamp(_highlight, 0, _shown.Count - 1);
        foreach (SwitcherEntry entry in _shown) _list.Children.Add(CreateRow(entry));
        Paint();
    }

    private Border CreateRow(SwitcherEntry entry)
    {
        var fill = new Border { CornerRadius = new CornerRadius(6), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        fill.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);

        var grid = new Grid { Margin = new Thickness(8, 0, 4, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        UIElement icon;
        if ((tasks.IconFor(entry.Button) ?? tasks.IconOfWindow(entry.Window.Handle)) is { } source)
        {
            var image = new Image { Source = source, Width = 20, Height = 20, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            icon = image;
        }
        else
        {
            Border placeholder = Cells.Box(20, 4, BarResources.Gray);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            icon = placeholder;
        }
        grid.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0) };
        TextBlock title = Cells.Label(entry.DisplayTitle, 13);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(title);
        if (entry.ShowsAppName)
        {
            TextBlock app = Cells.Label(entry.AppName, 11);
            app.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            app.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(app);
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        long handle = entry.Window.Handle;
        Border close = FlyoutHost.CreateGlyphButton(WindowSwitcherText.CloseGlyph, WindowSwitcherText.CloseTip(L.Current), () => tasks.CloseWindow(handle));
        close.Visibility = Visibility.Hidden; // su lugar queda reservado
        Grid.SetColumn(close, 2);
        grid.Children.Add(close);

        var content = new Grid();
        content.Children.Add(fill);
        content.Children.Add(grid);

        Border row = Cells.Cell(double.NaN, RowHeight, content, PressStyle.Row);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Cursor = Cursors.Hand;
        row.ToolTip = entry.DisplayTitle;
        row.MouseEnter += (_, _) => close.Visibility = Visibility.Visible;
        row.MouseLeave += (_, _) => close.Visibility = Visibility.Hidden;
        Cells.OnClick(row, () => Activate(entry));
        bool middle = false;
        row.MouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            middle = true;
            e.Handled = true;
        };
        row.MouseUp += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle || !middle) return;
            middle = false;
            e.Handled = true;
            tasks.CloseWindow(handle);
        };
        row.MouseLeave += (_, _) => middle = false;

        _rows.Add(row);
        _highlights.Add(fill);
        return row;
    }

    // El resaltado del teclado: el mismo relleno que el hover.
    private void Paint()
    {
        for (int i = 0; i < _highlights.Count; i++)
            _highlights[i].Visibility = i == _highlight ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Activate(SwitcherEntry entry)
    {
        _host?.Close(); // el panel se cierra antes de activar
        tasks.ActivateWindow(entry.Window.Handle);
    }

    // ---- Teclado ----

    private void OnBoxKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up:
                e.Handled = true;
                _highlight = WindowSwitcherText.MoveHighlight(_highlight, e.Key == Key.Down ? 1 : -1, _shown.Count);
                Paint();
                if (_highlight >= 0 && _highlight < _rows.Count)
                {
                    Border row = _rows[_highlight];
                    row.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(row.BringIntoView));
                }
                break;
            case Key.Enter:
                e.Handled = true;
                if (_highlight >= 0 && _highlight < _shown.Count) Activate(_shown[_highlight]);
                break;
        }
    }
}
