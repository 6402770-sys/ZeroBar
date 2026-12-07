using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Disco (PLAN §T15a): etiqueta = letra de la unidad ("C:"), valor = % usado; con menos de 44 px de barra, una línea "C: 45 %". La unidad es la de
/// la opción <c>drive</c> o la del sistema; si no está, "—". Muestrea cada 60 s (SPEC §Presupuesto) en un hilo del pool y pinta en el de UI.
/// Clic = panel con todas las unidades (<see cref="DiskPanel"/>), que al abrirse pide una lectura nueva.
/// </summary>
internal sealed class DiskView : SampledCellView
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly LabelValueContent _content;
    private readonly string? _configured;
    private readonly FlyoutHost _flyout;
    private IReadOnlyList<DiskInfo> _disks = [];
    private bool _reading;

    public DiskView(WidgetInstance instance, WidgetContext context)
        : this(instance, context, new LabelValueContent(context.BarHeight >= 44, DiskText.WorstCaseLabel, DiskText.WorstCaseValue)) { }

    private DiskView(WidgetInstance instance, WidgetContext context, LabelValueContent content) : base(instance, context, content.Host, Interval)
    {
        _content = content;
        _configured = WidgetOptions.DiskDrive(instance);
        _content.Set(_configured ?? DiskReader.SystemDrive, DiskText.Missing);
        _flyout = new FlyoutHost(context, Cell, new DiskPanel(() => _disks, Apply));
    }

    protected override void OnClick() => _flyout.Toggle();

    protected override async void Tick()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            IReadOnlyList<DiskInfo> disks = await Task.Run(DiskReader.ReadFixed);
            if (IsAttached) Apply(disks);
        }
        catch (Exception ex)
        {
            Log.Warn("disco: falló la lectura", ex);
        }
        finally
        {
            _reading = false;
        }
    }

    private void Apply(IReadOnlyList<DiskInfo> disks)
    {
        _disks = disks;
        string system = DiskReader.SystemDrive;
        DiskInfo? disk = DiskText.Pick(disks, _configured, system);
        (string label, string value) = DiskText.Cell(disk, _configured ?? system);
        _content.Set(label, value);
        SetTip(disk is null ? DiskText.MissingTooltip(_configured ?? system, L.Current) : DiskText.Tooltip(disk, L.Current));
    }
}
