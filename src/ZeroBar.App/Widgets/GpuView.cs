using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// GPU (PLAN §T15a): "GPU" sobre el uso % del adaptador más cargado (contadores PDH, <see cref="GpuSampler"/>); "—" hasta la segunda muestra o si
/// la máquina no tiene los contadores. Cada 2 s (SPEC §Presupuesto), con la consulta PDH abierta solo mientras la vista está cargada y la lectura en un
/// hilo del pool (con muchos procesos hay cientos de instancias de motor): la UI solo pinta. Una lectura a la vez. Clic = <see cref="GpuPanel"/>.
/// </summary>
internal sealed class GpuView : SampledCellView
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private readonly LabelValueContent _content;
    private readonly GpuPanel _panel = new();
    private readonly FlyoutHost _flyout;
    private GpuSampler? _sampler;
    private bool _reading;
    private GpuSnapshot _last = GpuSnapshot.Empty;

    public GpuView(WidgetInstance instance, WidgetContext context)
        : this(instance, context, new LabelValueContent(context.BarHeight >= 44, "GPU", "100 %")) { }

    private GpuView(WidgetInstance instance, WidgetContext context, LabelValueContent content) : base(instance, context, content.Host, Interval)
    {
        _content = content;
        _content.Set("GPU", GpuText.Missing);
        _flyout = new FlyoutHost(context, Cell, _panel);
    }

    protected override void OnClick() => _flyout.Toggle();

    protected override void OnResumed() => _sampler ??= new GpuSampler();

    protected override void OnUnloaded()
    {
        GpuSampler? sampler = _sampler;
        _sampler = null;
        // El candado del sampler espera a una lectura en curso: se cierra fuera del hilo de UI.
        if (sampler is not null) _ = Task.Run(sampler.Dispose);
    }

    protected override async void Tick()
    {
        GpuSampler? sampler = _sampler;
        if (sampler is null || _reading) return;
        _reading = true;
        try
        {
            GpuSnapshot snapshot = await Task.Run(sampler.Sample);
            if (!ReferenceEquals(sampler, _sampler)) return; // se descargó mientras se leía
            Apply(snapshot, sampler.IsAvailable);
        }
        catch (Exception ex)
        {
            Log.Warn("GPU: falló la lectura", ex);
        }
        finally
        {
            _reading = false;
        }
    }

    private void Apply(GpuSnapshot snapshot, bool available)
    {
        // Antes de la segunda muestra no hay uso: se conserva el último valor mostrado en vez de parpadear a "—".
        if (snapshot.Percent is null && _last.Percent is not null && available) snapshot = snapshot with { Percent = _last.Percent };
        _last = snapshot;
        _content.Set("GPU", GpuText.Value(available ? snapshot.Percent : null));
        SetTip(available ? GpuText.Tooltip(snapshot, L.Current) : L.T("GPU: sin contadores de rendimiento", "GPU: no performance counters"));
        _panel.Update(snapshot, available);
    }
}
