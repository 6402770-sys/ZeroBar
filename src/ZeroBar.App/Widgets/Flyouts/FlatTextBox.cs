using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>Caja de texto de los paneles (renombrar escritorio, buscar ciudad): alto 32, borde del marco, radio 4, sin el estilo de Wpf.Ui.</summary>
internal static class FlatTextBox
{
    private static ControlTemplate? s_template;

    public static TextBox Create()
    {
        var box = new TextBox
        {
            Height = 32,
            Padding = new Thickness(8, 0, 8, 0),
            FontSize = 13,
            FontFamily = Cells.TextFont,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            VerticalContentAlignment = VerticalAlignment.Center,
            FocusVisualStyle = null,
            Template = BoxTemplate(),
        };
        box.SetResourceReference(Control.BorderBrushProperty, BarResources.FlyoutBorder);
        box.SetResourceReference(Control.ForegroundProperty, BarResources.Text);
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, BarResources.Text);
        return box;
    }

    /// <summary>Plantilla mínima (como la contraseña del Wi-Fi): borde redondeado (radio 4) con el contenido; sin el botón de borrar ni los estados de Wpf.Ui.</summary>
    private static ControlTemplate BoxTemplate()
    {
        if (s_template is not null) return s_template;
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        var host = new FrameworkElementFactory(typeof(ScrollViewer));
        host.Name = "PART_ContentHost";
        host.SetValue(UIElement.FocusableProperty, false);
        host.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        border.AppendChild(host);
        var template = new ControlTemplate(typeof(TextBox)) { VisualTree = border };
        template.Seal();
        return s_template = template;
    }
}
