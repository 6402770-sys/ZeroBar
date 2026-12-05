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
