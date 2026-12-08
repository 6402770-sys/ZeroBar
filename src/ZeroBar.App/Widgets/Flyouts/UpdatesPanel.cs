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
/// Panel de Actualizaciones (T17f): encabezado "Actualizaciones" (13 SemiBold) con "Comprobado 14:05" en gris a la derecha; una sección por fuente con
/// pendientes ("Windows Update", "winget", "Scoop") y otra "Opcionales" (drivers de Windows Update, no cuentan), cada una con su título gris de 12 y filas
/// de 32 (nombre de 13 con puntos suspensivos y debajo en gris de 11 "1.2 → 1.3" o "KB5001 · 120 MB") dentro de un <see cref="ThinScrollViewer"/> de hasta
/// 360. El botón de acción de cada fuente va a la derecha de su título: Windows abre Configuración, winget y Scoop abren una terminal visible con el
/// comando de "actualizar todo"; una fila de winget abre la terminal con <c>winget upgrade --id … --exact</c>. Sin pendientes: "Todo al día" en gris. Pie:
/// "Buscar ahora" (Windows Update en línea; "Buscando…" mientras corre). Se engancha al servicio solo mientras está abierto. Nada se instala desde acá.
/// </summary>
internal sealed class UpdatesPanel : FlyoutContent
{
    private const double RowHeight = 32, ListMaxHeight = 360;

    private readonly UpdateService _updates;
    private readonly TextBlock _checked = Cells.Label("", 12);
    private readonly StackPanel _sections = new();
    private Border? _checkButton;
    private FlyoutHost? _host;
    private bool _subscribed;

    public UpdatesPanel(UpdateService updates) => _updates = updates;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        var root = new StackPanel();
        TextBlock title = Cells.Label(UpdatesText.Title(L.Current), 13);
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
        root.Children.Add(new ThinScrollViewer(RowHeight, ListMaxHeight) { Content = _sections });

        _checkButton = FlyoutHost.CreateTextButton(UpdatesText.CheckNow(L.Current), _updates.CheckNow);
        _checkButton.HorizontalAlignment = HorizontalAlignment.Left;
        _checkButton.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(_checkButton);
        Show(_updates.Current);
        return root;
    }

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _updates.Changed += Show;
        }
        Show(_updates.Current);
    }

    public override void OnClosed()
    {
        if (!_subscribed) return;
        _subscribed = false;
        _updates.Changed -= Show;
    }

    private void Show(UpdatesSnapshot snapshot)
    {
        Lang lang = L.Current;
        _checked.Text = UpdatesText.CheckedText(snapshot.CheckedAt, lang);
        if (_checkButton is { Child: TextBlock label } button)
        {
            string text = snapshot.Checking ? UpdatesText.CheckingNow(lang) : UpdatesText.CheckNow(lang);
            if (label.Text != text) label.Text = text;
            button.IsHitTestVisible = !snapshot.Checking;
            button.Opacity = snapshot.Checking ? 0.4 : 1;
        }

        _sections.Children.Clear();
        foreach (UpdateSourceKind kind in new[] { UpdateSourceKind.Windows, UpdateSourceKind.Winget, UpdateSourceKind.Scoop })
        {
            IReadOnlyList<UpdateEntry> items = snapshot.SoftwareOf(kind);
            if (items.Count > 0) AddSection(UpdatesText.SectionTitle(kind), items, lang, ActionFor(kind, items, lang));
        }
        if (snapshot.OptionalItems.Count > 0) AddSection(UpdatesText.OptionalTitle(lang), snapshot.OptionalItems, lang, null);
        if (_sections.Children.Count == 0) _sections.Children.Add(Message(EmptyText(snapshot, lang)));
    }

    private static string EmptyText(UpdatesSnapshot snapshot, Lang lang) =>
        snapshot.CheckedAt is null || snapshot.ErrorOnly ? UpdatesText.Tooltip(snapshot, lang) : UpdatesText.UpToDate(lang);

    private static UIElement Message(string text)
    {
        TextBlock label = Cells.Label(text, 13);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(8, 0, 8, 0);
        return new Border { MinHeight = RowHeight, Child = label };
    }

    private UIElement? ActionFor(UpdateSourceKind kind, IReadOnlyList<UpdateEntry> items, Lang lang)
    {
        Action action = kind switch
        {
            UpdateSourceKind.Windows => () => ShellLauncher.OpenUri(UpdateCommands.WindowsUpdateUri),
            UpdateSourceKind.Winget => () => UpdateTerminal.WingetAll(items.Select(i => i.Id)),
            _ => UpdateTerminal.ScoopAll,
        };
        Border button = FlyoutHost.CreateTextButton(UpdatesText.ActionLabel(kind, lang), () =>
        {
            _host?.Close();
            action();
        });
        button.HorizontalAlignment = HorizontalAlignment.Right;
        button.VerticalAlignment = VerticalAlignment.Center;
        return button;
    }

    private void AddSection(string title, IReadOnlyList<UpdateEntry> items, Lang lang, UIElement? action)
    {
        TextBlock label = Cells.Label(items.Count > 0 ? $"{title} · {items.Count}" : title, 12);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Margin = new Thickness(8, 0, 8, 0);
        var head = new Grid { Height = RowHeight };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(label);
        if (action is not null)
        {
            Grid.SetColumn(action, 1);
            head.Children.Add(action);
        }
        _sections.Children.Add(head);
        foreach (UpdateEntry item in items) _sections.Children.Add(ItemRow(item, lang));
    }

    private UIElement ItemRow(UpdateEntry entry, Lang lang)
    {
        TextBlock name = Cells.Label(entry.Name, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        text.Children.Add(name);
        string detail = UpdatesText.ItemDetail(entry, lang);
        if (detail.Length > 0)
        {
            TextBlock line = Cells.Label(detail, 11);
            line.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(line);
        }

        if (entry.Source == UpdateSourceKind.Winget && UpdateCommands.IsSafeWingetId(entry.Id))
        {
            Border row = Cells.Cell(double.NaN, RowHeight, text, PressStyle.Row);
            row.VerticalAlignment = VerticalAlignment.Top;
            row.Cursor = Cursors.Hand;
            row.ToolTip = entry.Id;
            Cells.OnClick(row, () =>
            {
                _host?.Close();
                UpdateTerminal.WingetOne(entry.Id);
            });
            return row;
        }
        return new Border { Height = RowHeight, Child = text, ToolTip = entry.Name };
    }
}
