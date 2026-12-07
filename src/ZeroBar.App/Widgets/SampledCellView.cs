using System.Windows;
using System.Windows.Threading;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Base de las celdas que muestrean al sistema con un <see cref="DispatcherTimer"/> propio (Disco, GPU, Tráfico; SPEC §Presupuesto): el timer
/// corre solo mientras la vista está cargada y la barra visible (no auto-ocultada), con un muestreo inmediato al arrancar y al volver a verse.
/// Al descargarse o esconderse la barra se detiene sin dejar nada vivo.
/// </summary>
internal abstract class SampledCellView : ClickableCellView
{
    private readonly DispatcherTimer _timer;
    private bool _loaded;

    protected SampledCellView(WidgetInstance instance, WidgetContext context, UIElement content, TimeSpan interval) : base(instance, context, double.NaN, content)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = interval };
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) =>
        {
            _loaded = true;
            Context.Services.BarHiddenChanged -= Update;
            Context.Services.BarHiddenChanged += Update;
            Update();
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            Context.Services.BarHiddenChanged -= Update;
            Update();
            OnUnloaded();
        };
    }

    /// <summary>¿Cargada en el árbol visual? Los resultados que llegan de un hilo del pool se descartan si ya no.</summary>
    protected bool IsAttached => _loaded;

    /// <summary>Un muestreo (hilo de UI). Si lee algo que puede tardar, lo hace en un hilo del pool y vuelve a la UI para pintar.</summary>
    protected abstract void Tick();

    /// <summary>La vista empieza a muestrear (al cargarse o al volver a verse la barra), justo antes del muestreo inmediato.</summary>
    protected virtual void OnResumed() { }

    /// <summary>¿Hay algo que muestrear? Si es false (p. ej. un widget sin configurar) el timer no corre. Se evalúa al cargarse y al cambiar la visibilidad de la barra.</summary>
    protected virtual bool ShouldRun => true;

    /// <summary>La vista se descargó: soltar lo que tenga abierto.</summary>
    protected virtual void OnUnloaded() { }

    private void Update()
    {
        bool run = _loaded && ShouldRun && !Context.Services.IsBarHidden();
        if (run == _timer.IsEnabled) return;
        if (run)
        {
            OnResumed();
            Tick();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }
}
