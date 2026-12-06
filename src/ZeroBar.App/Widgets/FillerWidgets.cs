using System.Windows;
using ZeroBar.App.Theming;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

// Vistas de relleno de T5a que quedan: espaciador y separador.
// Ninguna maneja el clic derecho: sube al menú de la barra.

/// <summary>Espaciador: 12 de ancho, vacío.</summary>
internal sealed class SpacerFillerView : WidgetView
{
    public SpacerFillerView(WidgetInstance instance, WidgetContext context) : base(instance, context) => Width = 12;
}

/// <summary>Separador: 1 × (alto − 20), color de texto al 12 %, 4 de margen a cada lado.</summary>
internal sealed class SeparatorFillerView : WidgetView
{
    public SeparatorFillerView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        var line = Cells.Bar(1, Math.Max(0, context.BarHeight - 20), 0, BarResources.Separator);
        line.Margin = new Thickness(4, 0, 4, 0);
        line.VerticalAlignment = VerticalAlignment.Center;
        Child = line;
    }
}
