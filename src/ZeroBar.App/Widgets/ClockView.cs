using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Reloj (SPEC §Diseño): la hora con el formato corto regional del usuario y, con barra de 44 px o más, la fecha corta debajo (ajuste
/// <c>date</c>: automática = así; siempre = además en la misma línea "hh:mm · d/m/aaaa" si la barra es más baja; nunca = solo la hora); 12 px,
/// alineado a la derecha. Un solo <see cref="DispatcherTimer"/> de un disparo hasta el próximo cambio de minuto (se vuelve a armar
/// cada vez). Se resincroniza al instante si cambia la hora del sistema o la zona horaria, al volver de la suspensión y al cambiar el
/// formato regional (<see cref="SystemEvents"/>, que son estáticos: se sueltan al descargarse la vista). El ancho es estable: se reserva
/// el del peor caso de los formatos actuales (<see cref="ClockText.TimeSamples"/>) para que no tiemble cada minuto. Clic = panel propio (<see cref="ClockPanel"/>: hora con segundos, fecha, calendario, otros relojes del ajuste <c>zones</c> y un pie a Fecha y hora y al Centro de notificaciones; el segundero es del panel y solo corre abierto); mientras está abierto, el tic de cada minuto y <see cref="Resync"/> también lo refrescan.
/// </summary>
internal sealed class ClockView : ClickableCellView
{
    private readonly TextBlock _time, _date;
    private readonly DateLayout _layout;
    private readonly StackPanel _text;
    private readonly DispatcherTimer _timer;
    private readonly ClockPanel? _panel; // null en el "X de Windows"
    private readonly FlyoutHost? _flyout; // null en el "X de Windows"
    private bool _hooked;

    /// <summary>Dónde va la fecha: debajo de la hora (barra de 44 px o más), en la misma línea ("hh:mm · d/m/aaaa") o ninguna.</summary>
    private enum DateLayout { None, TwoLines, OneLine }

    private const string Dot = " · ";

    public ClockView(WidgetInstance instance, WidgetContext context) : this(instance, context, new StackPanel(), LayoutFor(instance, context)) { }

    // Ajuste "date": auto = con 44 px o más; siempre = además, en una línea si el alto no alcanza para dos de 12 px; nunca = solo la hora.
    private static DateLayout LayoutFor(WidgetInstance instance, WidgetContext context)
    {
        bool tall = context.BarHeight >= 44;
        return WidgetOptions.ClockDate(instance) switch
        {
            ClockDateMode.Never => DateLayout.None,
            ClockDateMode.Always => tall ? DateLayout.TwoLines : DateLayout.OneLine,
            _ => tall ? DateLayout.TwoLines : DateLayout.None,
        };
    }

    private ClockView(WidgetInstance instance, WidgetContext context, StackPanel text, DateLayout layout) : base(instance, context, double.NaN, text, PressStyle.Row)
    {
        _text = text;
        _layout = layout;
        text.Margin = new Thickness(8, 0, 8, 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        _time = Cells.Label("", 12, TextAlignment.Right);
        text.Children.Add(_time);
        _date = Cells.Label("", 12, TextAlignment.Right);
        if (layout == DateLayout.TwoLines) text.Children.Add(_date);

        if (!IsNativeTwin)
        {
            _panel = new ClockPanel(WidgetOptions.ClockZonesOf(instance));
            _flyout = new FlyoutHost(context, Cell, _panel);
        }

        _timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Resync();
        };

        ReserveWidth(CultureInfo.CurrentCulture);
        Update(DateTime.Now, CultureInfo.CurrentCulture);
        Loaded += (_, _) => OnLoaded();
        Unloaded += (_, _) => OnUnloaded();
    }

    protected override void OnClick() => _flyout?.Toggle();

    // ---- Ciclo de vida ----

    private void OnLoaded()
    {
        if (!_hooked)
        {
            _hooked = true;
            SystemEvents.TimeChanged += OnTimeChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }
        Resync();
    }

    private void OnUnloaded()
    {
        _timer.Stop();
        if (!_hooked) return;
        _hooked = false;
        SystemEvents.TimeChanged -= OnTimeChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    // SystemEvents llega en su propio hilo: todo se pasa al de UI.
    private void OnTimeChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(() =>
    {
        TimeZoneInfo.ClearCachedData();
        Resync();
    }));

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(new Action(Resync));
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.Locale) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            CultureInfo.CurrentCulture.ClearCachedData();
            ReserveWidth(CultureInfo.CurrentCulture);
            Resync();
        }));
    }

    // ---- Tick ----

    /// <summary>Pinta la hora de ahora y vuelve a armar el disparo hasta el próximo minuto.</summary>
    private void Resync()
    {
        DateTime now = DateTime.Now;
        Update(now, CultureInfo.CurrentCulture);
        if (_flyout is { IsOpen: true }) _panel!.Refresh();
        _timer.Stop();
        _timer.Interval = ClockText.DelayToNextMinute(now);
        _timer.Start();
    }

    private void Update(DateTime now, CultureInfo culture)
    {
        string time = ClockText.Time(now, culture);
        switch (_layout)
        {
            case DateLayout.TwoLines:
                SetText(_time, time);
                SetText(_date, ClockText.ShortDate(now, culture));
                break;
            case DateLayout.OneLine:
                SetText(_time, time + Dot + ClockText.ShortDate(now, culture));
                break;
            default:
                SetText(_time, time);
                break;
        }
        SetTip(ClockText.LongDate(now, culture));
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    // ---- Ancho estable ----

    /// <summary>Reserva el ancho del peor caso de los formatos de <paramref name="culture"/> (si cambió, la barra se vuelve a medir).</summary>
    private void ReserveWidth(CultureInfo culture)
    {
        double time = WidestOf(ClockText.TimeSamples(culture));
        double width = _layout switch
        {
            DateLayout.TwoLines => Math.Max(time, WidestOf(ClockText.DateSamples(culture))),
            DateLayout.OneLine => time + WidestOf([Dot]) + WidestOf(ClockText.DateSamples(culture)), // cota: el peor de cada parte
            _ => time,
        };
        width = Math.Ceiling(width);
        if (width == _text.MinWidth) return;
        bool first = _text.MinWidth == 0;
        _text.MinWidth = width;
        if (!first) Context.Services.RequestRender();
    }

    private static double WidestOf(IReadOnlyList<string> samples)
    {
        TextBlock probe = Cells.Label("", 12);
        double widest = 0;
        foreach (string sample in samples)
        {
            probe.Text = sample;
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, probe.DesiredSize.Width);
        }
        return widest;
    }
}
