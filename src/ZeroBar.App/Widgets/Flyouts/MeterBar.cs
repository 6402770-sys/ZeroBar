using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>Medidor fino de los paneles (4 px, redondeado): riel gris y relleno con el acento, o rojo crítico (<see cref="CriticalColor"/>) cuando se pide.</summary>
internal sealed class MeterBar : Grid
{
    /// <summary>Rojo crítico de Windows (el mismo de las alertas de almacenamiento y batería); no hay otro rojo en la barra.</summary>
    public static readonly Brush CriticalColor = Freeze(new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)));

    private readonly Border _fill;
    private readonly ColumnDefinition _used = new(), _rest = new();
    private bool? _critical;

    public MeterBar()
    {
        Height = 4;
        UseLayoutRounding = true;
        ColumnDefinitions.Add(_used);
        ColumnDefinitions.Add(_rest);
        var track = Cells.Bar(double.NaN, 4, 2, BarResources.Separator);
        track.HorizontalAlignment = HorizontalAlignment.Stretch;
        SetColumnSpan(track, 2);
        _fill = Cells.Bar(double.NaN, 4, 2, BarResources.Accent);
        _fill.HorizontalAlignment = HorizontalAlignment.Stretch;
        Children.Add(track);
        Children.Add(_fill);
        Set(0, false);
    }

    /// <summary>Fracción 0-1 (se recorta) y si va en rojo.</summary>
    public void Set(double fraction, bool critical)
    {
        double f = double.IsNaN(fraction) ? 0 : Math.Clamp(fraction, 0, 1);
        if (_used.Width.Value != f || _used.Width.GridUnitType != GridUnitType.Star)
        {
            _used.Width = new GridLength(f, GridUnitType.Star);
            _rest.Width = new GridLength(1 - f, GridUnitType.Star);
            _fill.Visibility = f > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_critical == critical) return;
        _critical = critical;
        if (critical) _fill.Background = CriticalColor;
        else _fill.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
    }

    private static Brush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
