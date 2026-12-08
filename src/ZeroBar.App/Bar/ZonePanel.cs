using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ZeroBar.App.Theming;
using ZeroBar.App.Widgets;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Bar;

/// <summary>Panel horizontal con las vistas de los widgets de una zona (texto de 13 px por defecto).</summary>
public sealed class ZonePanel : StackPanel
{
    public ZonePanel(BarZone zone)
    {
        Zone = zone;
        Orientation = Orientation.Horizontal;
        UseLayoutRounding = true;
        TextElement.SetFontSize(this, 13);
        TextElement.SetFontFamily(this, Cells.TextFont);
        SetResourceReference(TextElement.ForegroundProperty, BarResources.Text);
    }

    public BarZone Zone { get; }

    /// <summary>Widgets de la zona tal como se armaron (para no recrearlos si no cambiaron).</summary>
    public IReadOnlyList<WidgetInstance> Built { get; private set; } = [];

    /// <summary>
    /// Las vistas de la zona y las de adentro de sus grupos (cada grupo antes de sus hijos). Para lo que busca un widget por tipo y puede estar
    /// en un grupo (bandeja, botón Zero); <c>tasks</c> nunca está en un grupo, así que ese sigue buscándose en <see cref="Panel.Children"/>.
    /// </summary>
    public IEnumerable<WidgetView> AllViews()
    {
        foreach (var view in Children.OfType<WidgetView>())
        {
            yield return view;
            if (view is not GroupView group) continue;
            foreach (var inner in group.Views) yield return inner;
        }
    }

    public void Rebuild(IReadOnlyList<WidgetInstance> widgets, WidgetContext context)
    {
        Children.Clear();
        foreach (var w in widgets)
        {
            var view = WidgetFactory.Create(w, context);
            if (view is not null) Children.Add(view);
        }
        Built = widgets;
    }
}
