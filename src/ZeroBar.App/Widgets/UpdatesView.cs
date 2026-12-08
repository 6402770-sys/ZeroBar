using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Actualizaciones (T17f): glifo de sincronización (16 px) y, si hay actualizaciones de software pendientes (Windows + winget + Scoop; las opcionales no
/// cuentan), su cantidad a 12 px ("99+" como tope). Sin pendientes: solo el glifo; si ninguna fuente respondió, el glifo a media opacidad. Tooltip
/// "5 actualizaciones: Windows 1 · winget 4". El clic abre <see cref="UpdatesPanel"/>. Los datos son de <see cref="UpdateService"/>, que solo comprueba
/// (cada 6 h, sin red) mientras la vista está cargada y la barra visible (la vista le avisa con <see cref="UpdateService.SetActive"/>); solo se pide
/// redibujar la barra si cambia el texto del número.
/// </summary>
internal sealed class UpdatesView : ClickableCellView
{
    private readonly UpdateService _updates;
    private readonly FlyoutHost _flyout;
    private readonly TextBlock _glyph, _count;
    private bool _loaded;

    public UpdatesView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Glyph(UpdatesText.CatalogGlyph, 16), Cells.Label("", 12)) { }

    private UpdatesView(WidgetInstance instance, WidgetContext context, TextBlock glyph, TextBlock count)
        : base(instance, context, double.NaN, Row(glyph, count))
    {
        _glyph = glyph;
        _count = count;
        _updates = context.Services.Updates;
        _flyout = new FlyoutHost(context, Cell, new UpdatesPanel(_updates));
        Apply(_updates.Current, notifyWidth: false); // el primer ancho ya sale con el último resultado (los guarda el servicio, no la vista)
        Loaded += (_, _) =>
        {
            _loaded = true;
            _updates.Changed -= OnChanged;
            _updates.Changed += OnChanged;
            Context.Services.BarHiddenChanged -= UpdateActive;
            Context.Services.BarHiddenChanged += UpdateActive;
            Apply(_updates.Current, notifyWidth: true);
            UpdateActive();
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            _updates.Changed -= OnChanged;
            Context.Services.BarHiddenChanged -= UpdateActive;
            _updates.SetActive(this, false);
        };
    }

    private static StackPanel Row(TextBlock glyph, TextBlock count)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        row.Children.Add(count);
        return row;
    }

    private void UpdateActive() => _updates.SetActive(this, _loaded && !Context.Services.IsBarHidden());

    private void OnChanged(UpdatesSnapshot snapshot) => Apply(snapshot, notifyWidth: true);

    private void Apply(UpdatesSnapshot snapshot, bool notifyWidth)
    {
        string text = UpdatesText.CountText(snapshot);
        bool changed = _count.Text != text;
        if (changed)
        {
            _count.Text = text;
            _count.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _glyph.Margin = new Thickness(0, 0, text.Length == 0 ? 0 : 4, 0);
        }
        double opacity = UpdatesText.IsDimmed(snapshot) ? 0.5 : 1;
        if (_glyph.Opacity != opacity) _glyph.Opacity = opacity;
        SetTip(UpdatesText.Tooltip(snapshot, L.Current));
        if (changed && notifyWidth) Context.Services.RequestRender();
    }

    protected override void OnClick() => _flyout.Toggle();
}
