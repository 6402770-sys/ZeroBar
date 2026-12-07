using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Tráfico de red (PLAN §T15a): con 44 px o más de barra dos líneas "↓ 1,2 MB/s" y "↑ 40 KB/s" de 12 px; con menos, una sola "↓ 1,2 MB/s  ↑ 40 KB/s".
/// El ancho se reserva del peor caso medido con la fuente real. Cada 2 s (SPEC §Presupuesto) lee <see cref="TrafficSampler.Shared"/> (GetIfTable2: una
/// lectura de microsegundos, en el hilo de UI). Tooltip = totales de la sesión. Clic = <see cref="TrafficPanel"/>. Al volver a verse la barra se
/// salta una tasa (sería el promedio de todo el tiempo oculto); los totales sí cuentan lo transcurrido.
/// </summary>
internal sealed class TrafficView : SampledCellView
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private readonly TextBlock? _downText, _upText, _line;
    private readonly TrafficPanel _panel = new();
    private readonly FlyoutHost _flyout;
    private string _downShown = "", _upShown = "", _lineShown = "";
    private bool _skipRate = true;
    private TrafficRate? _lastRate;

    public TrafficView(WidgetInstance instance, WidgetContext context) : this(instance, context, context.BarHeight >= 44, new Border()) { }

    private TrafficView(WidgetInstance instance, WidgetContext context, bool twoLines, Border host) : base(instance, context, host, Interval)
    {
        host.Padding = new Thickness(6, 0, 6, 0);
        host.VerticalAlignment = VerticalAlignment.Center;
        double cell = Math.Ceiling(TrafficText.WorstCases.Max(w => LabelValueContent.Measure("↓ " + w, 12, FontWeights.Normal)));
        if (twoLines)
        {
            _downText = Cells.Label("", 12);
            _upText = Cells.Label("", 12);
            var column = new StackPanel { Width = cell, VerticalAlignment = VerticalAlignment.Center };
            column.Children.Add(_downText);
            column.Children.Add(_upText);
            host.Child = column;
        }
        else
        {
            _line = Cells.Label("", 12);
            _line.MinWidth = Math.Ceiling(LabelValueContent.Measure("↓ 99,9 MB/s  ↑ 99,9 MB/s", 12, FontWeights.Normal));
            host.Child = _line;
        }
        ShowRate(null);
        _flyout = new FlyoutHost(context, Cell, _panel);
    }

    protected override void OnClick() => _flyout.Toggle();

    protected override void OnResumed() => _skipRate = true;

    protected override void Tick()
    {
        TrafficSampler sampler = TrafficSampler.Shared;
        TrafficSample sample = sampler.Sample();
        // Con la barra recién visible (o sin tasa) se conserva lo mostrado: la tasa de ese tic sería un promedio.
        if (sample.HasRate && !_skipRate) _lastRate = sample.Rate;
        else if (!sample.HasRate) _lastRate = null;
        _skipRate = false;
        ShowRate(_lastRate);
        SetTip(TrafficText.Tooltip(sample, L.Current));
        _panel.Update(sample, _lastRate, sampler.Adapters);
    }

    private void ShowRate(TrafficRate? rate)
    {
        if (_line is not null)
        {
            string line = TrafficText.OneLine(rate, L.Current);
            if (line != _lineShown) _line.Text = _lineShown = line;
            return;
        }
        string down = TrafficText.Down(rate, L.Current), up = TrafficText.Up(rate, L.Current);
        if (down != _downShown) _downText!.Text = _downShown = down;
        if (up != _upShown) _upText!.Text = _upShown = up;
    }
}
