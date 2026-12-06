using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// CPU y RAM (SPEC §Presupuesto): con barra de 44 px o más, dos columnas separadas 10 px (etiqueta gris de 11 px arriba, valor de 12 px SemiBold
/// abajo); con menos alto, una sola línea "CPU 12 % · RAM 48 %". Cada columna reserva el ancho de "100 %" medido con la fuente real, así no tiembla.
/// Un <see cref="DispatcherTimer"/> de 2 s (prioridad Background) corre solo mientras la vista está cargada, con un muestreo inmediato al cargar;
/// los textos se cambian solo si cambió el valor. Clic = Administrador de tareas.
/// </summary>
internal sealed class StatsView : ClickableCellView
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private const string Dot = " · ";

    private readonly SystemStatsSampler _sampler = new();
    private readonly DispatcherTimer _timer;
    private readonly TextBlock? _cpu, _ram;     // dos columnas
    private readonly Run? _cpuRun, _ramRun;     // una línea
    private string _cpuText = "", _ramText = "";

    public StatsView(WidgetInstance instance, WidgetContext context) : this(instance, context, context.BarHeight >= 44, new Border()) { }

    private StatsView(WidgetInstance instance, WidgetContext context, bool twoLines, Border host) : base(instance, context, double.NaN, host)
    {
        host.Padding = new Thickness(6, 0, 6, 0);
        host.VerticalAlignment = VerticalAlignment.Center;
        if (twoLines)
        {
            double width = Math.Ceiling(Measure(StatsText.WorstCase, 12, FontWeights.SemiBold));
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(Column("CPU", width, out _cpu));
            StackPanel ramColumn = Column("RAM", width, out _ram);
            ramColumn.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(ramColumn);
            host.Child = row;
        }
        else
        {
            var line = Cells.Label("", 12, TextAlignment.Center);
            line.Inlines.Add(GrayRun("CPU "));
            line.Inlines.Add(_cpuRun = new Run());
            line.Inlines.Add(GrayRun(Dot + "RAM "));
            line.Inlines.Add(_ramRun = new Run());
            string worst = $"CPU {StatsText.WorstCase}{Dot}RAM {StatsText.WorstCase}";
            line.MinWidth = Math.Ceiling(Measure(worst, 12, FontWeights.Normal));
            host.Child = line;
        }

        _timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = Interval };
        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    protected override void OnClick() => ShellLauncher.OpenUri(ShellLauncher.TaskManagerExe);

    private void Refresh()
    {
        StatsSnapshot s = _sampler.Sample();
        string cpu = StatsText.Percent(s.CpuPercent), ram = StatsText.Percent(s.RamPercent);
        if (cpu != _cpuText)
        {
            _cpuText = cpu;
            if (_cpu is not null) _cpu.Text = cpu;
            if (_cpuRun is not null) _cpuRun.Text = cpu;
        }
        if (ram != _ramText)
        {
            _ramText = ram;
            if (_ram is not null) _ram.Text = ram;
            if (_ramRun is not null) _ramRun.Text = ram;
        }
        SetTip(StatsText.Tooltip(s, L.Current));
    }

    private static StackPanel Column(string label, double width, out TextBlock value)
    {
        TextBlock caption = Cells.Label(label, 11, TextAlignment.Center);
        caption.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        value = Cells.Label("", 12, TextAlignment.Center);
        value.FontWeight = FontWeights.SemiBold;
        var column = new StackPanel { Width = width, VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(caption);
        column.Children.Add(value);
        return column;
    }

    private static Run GrayRun(string text)
    {
        var run = new Run(text);
        run.SetResourceReference(TextElement.ForegroundProperty, BarResources.Gray);
        return run;
    }

    private static double Measure(string text, double size, FontWeight weight)
    {
        TextBlock probe = Cells.Label(text, size);
        probe.FontWeight = weight;
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }
}
