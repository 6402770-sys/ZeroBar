using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Monitor de servidores (T17e): glifo de torre de red y "3/3" (arriba/total) a 12 px, con el conteo en el rojo crítico de los medidores si alguno
/// está caído. Sin destinos: glifo atenuado y el clic abre Configuración → Widgets. El tooltip dice "3 de 3 en línea" y, si hay, los nombres de los
/// caídos. El clic abre <see cref="ServersPanel"/>. Comprueba cada <c>interval</c> solo con la vista cargada y la barra visible
/// (<see cref="SampledCellView"/>); las comprobaciones corren fuera del hilo de UI y nunca se solapan. Solo se pide redibujar la barra si cambia el texto.
/// </summary>
internal sealed class ServerMonitorView : SampledCellView
{
    private static readonly TimeSpan MinGap = TimeSpan.FromSeconds(5);

    private readonly ServerMonitor _monitor;
    private readonly TextBlock _glyph, _count;
    private readonly FlyoutHost? _flyout;
    private readonly bool _hasTargets;
    private DateTime _lastStart = DateTime.MinValue;

    public ServerMonitorView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Glyph(ServerMonitorText.CatalogGlyph, 16), Cells.Label("", 12)) { }

    private ServerMonitorView(WidgetInstance instance, WidgetContext context, TextBlock glyph, TextBlock count)
        : base(instance, context, Row(glyph, count), TimeSpan.FromSeconds(WidgetOptions.ServerInterval(instance)))
    {
        _glyph = glyph;
        _count = count;
        ServerParseResult parsed = WidgetOptions.ServerHosts(instance);
        _hasTargets = parsed.Targets.Count > 0;
        _monitor = new ServerMonitor(action => Dispatcher.BeginInvoke(action), parsed.Targets);
        if (_hasTargets) _flyout = new FlyoutHost(context, Cell, new ServersPanel(_monitor));
        _monitor.Changed += OnChanged;
        Apply(_monitor.Current, notifyWidth: false);
    }

    private static StackPanel Row(TextBlock glyph, TextBlock count)
    {
        glyph.Margin = new Thickness(0, 0, 4, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        row.Children.Add(count);
        return row;
    }

    protected override bool ShouldRun => _hasTargets;

    protected override void OnUnloaded() => _monitor.Cancel();

    protected override void Tick()
    {
        if (DateTime.UtcNow - _lastStart < MinGap) return;
        _lastStart = DateTime.UtcNow;
        _monitor.CheckNow();
    }

    protected override void OnClick()
    {
        if (_flyout is null) Context.Services.OpenWidgetSettings(Instance.Id);
        else _flyout.Toggle();
    }

    private void OnChanged(ServerSnapshot snapshot)
    {
        if (!IsAttached) return;
        Apply(snapshot, notifyWidth: true);
    }

    private void Apply(ServerSnapshot snapshot, bool notifyWidth)
    {
        if (!_hasTargets)
        {
            _glyph.Opacity = 0.5;
            _count.Visibility = Visibility.Collapsed;
            _glyph.Margin = new Thickness(0);
            SetTip(ServerMonitorText.EmptyTip(L.Current));
            return;
        }
        string text = ServerMonitorText.CountText(snapshot);
        bool changed = _count.Text != text;
        if (changed) _count.Text = text;
        if (snapshot.Down > 0) _count.Foreground = MeterBar.CriticalColor;
        else _count.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
        SetTip(ServerMonitorText.Tooltip(snapshot, L.Current));
        if (changed && notifyWidth) Context.Services.RequestRender();
    }
}
