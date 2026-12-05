using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Vistas de relleno de T5a: miden y se ven como las reales (SPEC §Diseño) pero sin servicios ni timers. T6-T10 las reemplazan una
/// por una en <see cref="WidgetFactory"/>. Ninguna maneja el clic derecho: sube al menú de la barra.
/// </summary>
internal static class FillerWidgets
{
    // Segoe Fluent Icons / Segoe MDL2 Assets: E701 = Wifi, E767 = Volume, E83F = Battery10 (llena).
    public const string WifiGlyph = "", VolumeGlyph = "", BatteryGlyph = "";
}

/// <summary>Botón Zero: celda 40×40 con un círculo de 16 px del acento.</summary>
internal sealed class StartFillerView : WidgetView
{
    public StartFillerView(WidgetInstance instance, WidgetContext context) : base(instance, context)
        => Child = Cells.Cell(40, context.CellHeight, Cells.Dot(16, BarResources.Accent));
}

/// <summary>Tareas: 5 celdas 40×40 con un cuadrado gris; la 1.ª con raya de acento y la 2.ª con raya gris.</summary>
internal sealed class TasksFillerView : WidgetView
{
    public TasksFillerView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 5; i++)
        {
            var content = new Grid();
            var icon = Cells.Box(24, 4, BarResources.Gray);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(icon);
            if (i < 2)
            {
                var stripe = Cells.Bar(16, 3, 1.5, i == 0 ? BarResources.Accent : BarResources.Gray);
                stripe.HorizontalAlignment = HorizontalAlignment.Center;
                stripe.VerticalAlignment = VerticalAlignment.Bottom;
                stripe.Margin = new Thickness(0, 0, 0, 2); // a 2 px del borde inferior de la celda
                content.Children.Add(stripe);
            }
            row.Children.Add(Cells.Cell(40, context.CellHeight, content));
        }
        Child = row;
    }
}

/// <summary>Bandeja: 3 celdas 32×40 con un cuadrado gris de 16 px.</summary>
internal sealed class TrayFillerView : WidgetView
{
    public TrayFillerView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 3; i++)
        {
            var box = Cells.Box(16, 3, BarResources.Gray);
            box.HorizontalAlignment = HorizontalAlignment.Center;
            box.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(Cells.Cell(32, context.CellHeight, box));
        }
        Child = row;
    }
}

/// <summary>Red, volumen y batería: celda 32×40 con un glifo de 16 px.</summary>
internal sealed class GlyphFillerView : WidgetView
{
    public GlyphFillerView(WidgetInstance instance, WidgetContext context, string glyph) : base(instance, context)
        => Child = Cells.Cell(32, context.CellHeight, Cells.Glyph(glyph, 16));
}

/// <summary>Reloj de relleno: <c>HH:mm</c> y, con barra de 44 px o más, la fecha corta debajo; 12 px, a la derecha. Se pinta una vez (T9 trae el tick).</summary>
internal sealed class ClockFillerView : WidgetView
{
    public ClockFillerView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        DateTime now = DateTime.Now;
        var text = new StackPanel { Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Cells.Label(now.ToString("HH:mm", L.Culture), 12, TextAlignment.Right));
        if (context.BarHeight >= 44)
            text.Children.Add(Cells.Label(now.ToString("d", L.Culture), 12, TextAlignment.Right));
        Child = Cells.Cell(double.NaN, context.CellHeight, text);
    }
}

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

/// <summary>Widgets que todavía no ocupan nada (multimedia y CPU/RAM hasta T10).</summary>
internal sealed class CollapsedFillerView : WidgetView
{
    public CollapsedFillerView(WidgetInstance instance, WidgetContext context) : base(instance, context) => Visibility = Visibility.Collapsed;
}
