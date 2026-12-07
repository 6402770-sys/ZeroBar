using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Plan de energía (T15b): glifo E945 y el nombre del plan activo en 12 px (recortado con puntos suspensivos a 120 px), tooltip "Plan de energía:
/// Equilibrado", clic = <see cref="PowerPlanPanel"/>. El aviso de cambio es <c>PowerSettingRegisterNotification</c> (<see cref="PowerPlanWatcher"/>),
/// registrado solo mientras la celda está cargada. El nombre se lee una vez al crearse la vista para que su ancho ya sea el correcto en la primera
/// medida; si cambia el nombre, el ancho cambia y se pide redibujar la barra.
/// </summary>
internal sealed class PowerPlanView : ClickableCellView
{
    private readonly PowerPlanWatcher _plans;
    private readonly FlyoutHost _flyout;
    private readonly TextBlock _glyph, _name;
    private PowerPlanSnapshot? _shown;

    public PowerPlanView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Glyph(PowerPlanText.Glyph, 16), Cells.Label("", 12)) { }

    private PowerPlanView(WidgetInstance instance, WidgetContext context, TextBlock glyph, TextBlock name)
        : base(instance, context, double.NaN, Row(glyph, name))
    {
        _glyph = glyph;
        _name = name;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _name.MaxWidth = PowerPlanText.CellMaxTextWidth;
        _plans = context.Services.PowerPlan;
        _flyout = new FlyoutHost(context, Cell, new PowerPlanPanel(_plans));
        Apply(_plans.Current, notifyWidth: false);
        Loaded += (_, _) =>
        {
            _plans.Changed -= OnChanged;
            _plans.Changed += OnChanged;
            Apply(_plans.Current, notifyWidth: true);
        };
        Unloaded += (_, _) => _plans.Changed -= OnChanged;
    }

    private static StackPanel Row(TextBlock glyph, TextBlock name)
    {
        glyph.Margin = new Thickness(0, 0, 6, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        row.Children.Add(name);
        return row;
    }

    private void OnChanged(PowerPlanSnapshot snapshot) => Apply(snapshot, notifyWidth: true);

    private void Apply(PowerPlanSnapshot snapshot, bool notifyWidth)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        string text = PowerPlanText.CellText(snapshot);
        bool changed = _name.Text != text;
        if (changed) _name.Text = text;
        SetTip(PowerPlanText.Tooltip(snapshot, L.Current));
        if (changed && notifyWidth) Context.Services.RequestRender();
    }

    protected override void OnClick() => _flyout.Toggle();
}
