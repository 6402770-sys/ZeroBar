using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Effects;
using ZeroBar.App.Theming;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Grupo (T17h): una cápsula gris sutil con varios widgets adentro, dentro de una zona y en cualquier modo de la barra (no es una isla ni
/// toca <c>BarGeometry</c>). Es solo visual: las vistas hijas se crean con <see cref="WidgetFactory"/> igual que las de una zona
/// (<see cref="Bar.ZonePanel"/>) y se recrean junto con el grupo cuando cambia algo de su contenido (<c>ZoneLayout.SameWidgets</c> compara los hijos).
/// Sin hijos queda colapsado (ancho cero).
/// <para>
/// El fondo es una capa detrás de las vistas (no el contenedor de ellas): así las celdas hijas conservan su alto completo y su hover se
/// dibuja encima de la cápsula. Es el pincel <see cref="BarResources.Hover"/> (8 % del color de texto); el hover de una celda se apila encima
/// (≈ 15 %), así que se sigue distinguiendo.
/// </para>
/// </summary>
internal sealed class GroupView : WidgetView
{
    private const double MaxVerticalMargin = 4, CornerRadiusPx = 6, HorizontalPadding = 2;

    private readonly List<WidgetView> _views = [];

    public GroupView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(HorizontalPadding, 0, HorizontalPadding, 0),
            UseLayoutRounding = true,
        };
        foreach (var child in instance.Children ?? [])
        {
            var view = WidgetFactory.Create(child, context);
            if (view is null) continue;
            row.Children.Add(view);
            _views.Add(view);
        }

        // 4 px arriba y abajo como máximo; con barras bajas se achica para que la cápsula nunca quede más baja que las celdas (40) que lleva adentro.
        double vertical = Math.Clamp((context.BarHeight - context.CellHeight) / 2.0, 0, MaxVerticalMargin);
        var capsule = new Border
        {
            CornerRadius = new CornerRadius(CornerRadiusPx),
            Margin = new Thickness(0, vertical, 0, vertical),
            IsHitTestVisible = false, // el clic atraviesa igual que en los huecos entre widgets (y el derecho sube al menú de la barra)
        };
        capsule.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);

        Child = new Grid { Children = { capsule, row } };
        if (_views.Count == 0) Visibility = Visibility.Collapsed;
    }

    /// <summary>Las vistas de los widgets de adentro, en orden.</summary>
    public IReadOnlyList<WidgetView> Views => _views;

    /// <summary>La sombra va en cada vista de adentro, no en el grupo: así la cápsula no se sombrea y la multimedia elige sus partes.</summary>
    public override void SetLegibilityShadow(Effect? shadow)
    {
        foreach (var view in _views) view.SetLegibilityShadow(shadow);
    }
}
