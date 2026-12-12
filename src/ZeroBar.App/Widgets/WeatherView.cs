using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Clima (T15d): glifo del tiempo actual (Segoe UI Symbol) y la temperatura ("23°", 12 px); ancho variable, y solo se pide redibujar la barra
/// cuando el texto cambia. Tooltip "Buenos Aires · 23 °C, Parcialmente nublado · Sensación 25 °C" (con "Actualizado hace 2 h" si el dato está
/// viejo o el último pedido falló; se recalcula al pasar el mouse). Sin ciudad elegida: glifo atenuado y tooltip "Elegí una ciudad". El clic
/// abre <see cref="WeatherPanel"/>, donde también se elige la ciudad (al elegirla la vista se reconstruye y reabre el panel). Los datos son de <see cref="WeatherService"/>, que solo pide
/// mientras la vista está cargada y la barra visible (la vista le avisa con <see cref="WeatherService.SetActive"/>).
/// </summary>
internal sealed class WeatherView : ClickableCellView
{
    private readonly WeatherService _weather;
    private readonly WeatherLocation? _city;
    private readonly FlyoutHost? _flyout; // null en el "X de Windows"
    private readonly TextBlock _glyph, _temp;
    private bool _loaded;

    /// <summary>Id del widget cuyo panel hay que reabrir cuando la vista nueva esté cargada (la ciudad cambió y la vista se reconstruyó). Solo hilo de UI.</summary>
    private static string? s_reopenId;

    public WeatherView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Symbol(WeatherCodes.Cloudy, 16), Cells.Label("", 12)) { }

    private WeatherView(WidgetInstance instance, WidgetContext context, TextBlock glyph, TextBlock temp)
        : base(instance, context, double.NaN, Row(glyph, temp))
    {
        _glyph = glyph;
        _temp = temp;
        _weather = context.Services.Weather;
        _city = WidgetOptions.WeatherCity(instance);
        _weather.Configure(_city, WidgetOptions.WeatherUnitsOf(instance)); // en el constructor: el primer ancho ya sale con el dato del caché
        _flyout = IsNativeTwin ? null : new FlyoutHost(context, Cell, new WeatherPanel(_weather, _city, PickCity));
        Apply(_weather.Current, notifyWidth: false);
        Cell.MouseEnter += (_, _) => RefreshTip();
        Loaded += (_, _) =>
        {
            _loaded = true;
            _weather.Changed -= OnChanged;
            _weather.Changed += OnChanged;
            Context.Services.BarHiddenChanged -= UpdateActive;
            Context.Services.BarHiddenChanged += UpdateActive;
            Apply(_weather.Current, notifyWidth: true);
            UpdateActive();
            if (s_reopenId == Instance.Id)
            {
                s_reopenId = null;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (_loaded) _flyout?.Open(); });
            }
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            _weather.Changed -= OnChanged;
            Context.Services.BarHiddenChanged -= UpdateActive;
            _weather.SetActive(this, false);
        };
    }

    private static StackPanel Row(TextBlock glyph, TextBlock temp)
    {
        glyph.Margin = new Thickness(0, 0, 4, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        row.Children.Add(temp);
        return row;
    }

    private void UpdateActive() => _weather.SetActive(this, _loaded && _city is not null && !Context.Services.IsBarHidden());

    private void OnChanged(WeatherState state) => Apply(state, notifyWidth: true);

    private void Apply(WeatherState state, bool notifyWidth)
    {
        string glyph = WeatherText.CellGlyph(state);
        if (_glyph.Text != glyph) _glyph.Text = glyph;
        double opacity = _city is null ? 0.4 : 1; // sin ciudad: atenuado
        if (_glyph.Opacity != opacity) _glyph.Opacity = opacity;
        string text = _city is null ? "" : WeatherText.CellText(state);
        bool changed = _temp.Text != text;
        if (changed)
        {
            _temp.Text = text;
            _temp.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _glyph.Margin = new Thickness(0, 0, text.Length == 0 ? 0 : 4, 0);
        }
        RefreshTip(state);
        if (changed && notifyWidth) Context.Services.RequestRender();
    }

    private void RefreshTip() => RefreshTip(_weather.Current);

    private void RefreshTip(WeatherState state) =>
        SetTip(_city is null ? WeatherText.ChooseCityTip(L.Current) : WeatherText.Tooltip(_city.Name, state, DateTimeOffset.UtcNow, L.Current));

    protected override void OnClick() => _flyout?.Toggle();

    // Clima de Windows sin ciudad: el panel de Widgets de Windows no sabe de esta celda vacía; se mandan los ajustes del widget para elegirla.
    protected override bool OnNativeClick()
    {
        if (_city is not null) return false;
        Context.Services.OpenWidgetSettings(Instance.Id);
        return true;
    }

    /// <summary>
    /// Se eligió una ciudad en el panel: se cierra el panel y se guarda. Guardar reconstruye las vistas del widget (esta se destruye), así que
    /// antes se deja la marca para que la vista nueva abra el panel de nuevo y quede a la vista el pronóstico de la ciudad nueva.
    /// </summary>
    private void PickCity(WeatherLocation location)
    {
        bool same = _city is not null && _city.Key == location.Key && _city.Name == location.Name;
        if (!same) s_reopenId = Instance.Id; // misma ciudad: no se guarda nada ni se reconstruye, la marca quedaría colgada
        _flyout?.FocusFrame(); // la caja se va con el panel: el foco no puede quedar sin dueño mientras se cierra
        _flyout?.Close();
        if (same) return;
        Context.Services.SetWidgetSettings(Instance.Id, WidgetOptions.WeatherCityValues(location));
    }
}
