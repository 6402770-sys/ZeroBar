using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Papelera (T15c): glifo de papelera, atenuado si está vacía; tooltip "Papelera: 12 elementos · 340 MB" o "Papelera vacía"; clic =
/// <see cref="RecycleBinPanel"/>. Cantidad y tamaño los consulta <see cref="RecycleBinWatcher"/> en el pool y los mantiene al día con el aviso
/// del shell (una consulta 500 ms después de la última tanda de cambios), solo mientras la celda o su panel están cargados.
/// </summary>
internal sealed class RecycleBinView : GlyphStatusView
{
    private readonly RecycleBinWatcher _bin;
    private readonly FlyoutHost _flyout;
    private RecycleBinSnapshot? _shown;

    public RecycleBinView(WidgetInstance instance, WidgetContext context) : base(instance, context, RecycleBinText.Glyph)
    {
        _bin = context.Services.RecycleBin;
        _flyout = new FlyoutHost(context, Cell, new RecycleBinPanel(_bin, context.Services.BarHandle));
    }

    protected override void Attach()
    {
        _bin.Changed -= Apply;
        _bin.Changed += Apply;
        Apply(_bin.Current);
    }

    protected override void Detach() => _bin.Changed -= Apply;

    private void Apply(RecycleBinSnapshot snapshot)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        Show(RecycleBinText.Glyph, RecycleBinText.Tooltip(snapshot, L.Current), RecycleBinText.IsDimmed(snapshot));
    }

    protected override void OnClick() => _flyout.Toggle();
}
