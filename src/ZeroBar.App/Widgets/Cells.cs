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

    /// <summary>Celda con relleno del color de texto al 8 % bajo el mouse (SPEC §Diseño), radio 6. Ancho NaN = el del contenido.</summary>
    public static Border Cell(double width, double height, UIElement? content)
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
        cell.MouseEnter += (_, _) => cell.SetResourceReference(Border.BackgroundProperty, BarResources.Hover);
        cell.MouseLeave += (_, _) => cell.Background = Brushes.Transparent;
        return cell;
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
}
