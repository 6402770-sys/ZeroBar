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
/// Panel de Plan de energía (T15b): una fila por esquema (<c>PowerEnumerate</c>), con una marca en el activo; clic en otro = <c>PowerSetActiveScheme</c>
/// y el panel sigue abierto (la marca se mueve con el aviso del sistema, que se adelanta con una relectura). La lista se lee al abrir; mientras está
/// abierto solo escucha el cambio de plan. Pie: Opciones de energía.
/// </summary>
internal sealed class PowerPlanPanel : FlyoutContent
{
    private const double RowHeight = 36;
    private const int MaxVisibleRows = 8;
    private const string CheckGlyph = "";

    private readonly PowerPlanWatcher _plans;
    private readonly StackPanel _list = new();
    private IReadOnlyList<PowerPlan> _items = [];
    private PowerPlanSnapshot _active = PowerPlanSnapshot.None;
    private bool _subscribed;

    public PowerPlanPanel(PowerPlanWatcher plans) => _plans = plans;

    public override UIElement Build(FlyoutHost host)
    {
        var root = new StackPanel();
        TextBlock title = Cells.Label(L.T("Plan de energía", "Power plan"), 13);
        title.FontWeight = FontWeights.SemiBold;
        root.Children.Add(new Border { Height = 32, Child = title });
        _list.Margin = new Thickness(0, 4, 0, 0);
        root.Children.Add(new ThinScrollViewer(RowHeight, MaxVisibleRows * RowHeight) { Content = _list });
        root.Children.Add(host.CreateFooter(L.T("Opciones de energía", "Power options"), ShellLauncher.PowerSettingsUri));
        Reload();
        return root;
    }

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _plans.Changed += OnChanged;
        }
        Reload();
    }

    public override void OnClosed()
    {
        if (!_subscribed) return;
        _subscribed = false;
        _plans.Changed -= OnChanged;
    }

    private void OnChanged(PowerPlanSnapshot snapshot)
    {
        if (snapshot.Id == _active.Id) return;
        _active = snapshot;
        Render();
    }

    private void Reload()
    {
        _items = _plans.ListPlans();
        _active = _plans.Current;
        Render();
    }

    private void Render()
    {
        _list.Children.Clear();
        if (_items.Count == 0)
        {
            TextBlock none = Cells.Label(L.T("No hay planes de energía", "No power plans"), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.Margin = new Thickness(8, 0, 8, 0);
            _list.Children.Add(new Border { Height = RowHeight, Child = none });
            return;
        }
        foreach (PowerPlan plan in _items) _list.Children.Add(CreateRow(plan, plan.Id == _active.Id));
    }

    private Border CreateRow(PowerPlan plan, bool active)
    {
        var grid = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock name = Cells.Label(plan.Name, 13);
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
        row.ToolTip = plan.Name;
        if (!active) row.Cursor = Cursors.Hand;
        Cells.OnClick(row, () =>
        {
            if (active) return;
            if (_plans.SetActive(plan.Id)) _plans.Refresh(); // el aviso del sistema llega solo; esto adelanta la marca
        });
        return row;
    }
}
