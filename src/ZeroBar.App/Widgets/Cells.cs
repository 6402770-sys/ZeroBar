using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets;

/// <summary>Piezas de las vistas de relleno: celda con hover, cuadrados grises, textos y glifos.</summary>
internal static class Cells
{
    public static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly FontFamily SymbolFont = new(Core.Status.WeatherCodes.SymbolFont);

    /// <summary>
    /// Celda con relleno del color de texto al 8 % bajo el mouse (SPEC §Diseño) y al 5 % apretada, radio 6. Ancho NaN = el del contenido.
    /// El contenido se achica al apretar (<see cref="PressStyle.Icon"/>) o solo se atenúa (<see cref="PressStyle.Row"/>, para filas anchas).
    /// </summary>
    public static Border Cell(double width, double height, UIElement? content, PressStyle press = PressStyle.Icon)
    {
        var cell = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent, // no nulo: así recibe el mouse
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
            UseLayoutRounding = true,
        };
        Motion.AttachPress(cell, press);
        return cell;
    }

    /// <summary>Clic = apretar y soltar el botón izquierdo sobre el mismo elemento (como el resto de los widgets y paneles); marca el evento como manejado.</summary>
    public static void OnClick(UIElement element, Action action)
    {
        bool pressed = false;
        element.MouseLeftButtonDown += (_, e) => { pressed = true; e.Handled = true; };
        element.MouseLeave += (_, _) => pressed = false;
        element.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            e.Handled = true;
            action();
        };
    }

    /// <summary>Cuadrado redondeado de relleno con el color enlazado a <paramref name="brushKey"/>.</summary>
    public static Border Box(double size, double radius, string brushKey) => Bar(size, size, radius, brushKey);

    public static Border Bar(double width, double height, double radius, string brushKey)
    {
        var box = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(radius), UseLayoutRounding = true };
        box.SetResourceReference(Border.BackgroundProperty, brushKey);
        return box;
    }

    public static Ellipse Dot(double size, string brushKey)
    {
        var dot = new Ellipse { Width = size, Height = size };
        dot.SetResourceReference(Shape.FillProperty, brushKey);
        return dot;
    }

    /// <summary>Texto con tamaño y color explícitos (no depende de lo heredado ni de los estilos implícitos de Wpf.Ui).</summary>
    public static TextBlock Label(string text, double fontSize, TextAlignment align = TextAlignment.Left)
    {
        var t = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            FontFamily = TextFont,
            TextAlignment = align,
            TextTrimming = TextTrimming.None,
            VerticalAlignment = VerticalAlignment.Center,
        };
        t.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
        return t;
    }

    public static TextBlock Glyph(string glyph, double fontSize)
    {
        var t = Label(glyph, fontSize, TextAlignment.Center);
        t.FontFamily = IconFont;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return t;
    }

    /// <summary>Glifo de Segoe UI Symbol (monocromático): el clima, que Segoe Fluent Icons no trae. Fuente: <see cref="Core.Status.WeatherCodes.SymbolFont"/>.</summary>
    public static TextBlock Symbol(string glyph, double fontSize)
    {
        var t = Label(glyph, fontSize, TextAlignment.Center);
        t.FontFamily = SymbolFont;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return t;
    }
}
