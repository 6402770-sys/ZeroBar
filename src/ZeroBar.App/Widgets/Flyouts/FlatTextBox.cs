using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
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

    /// <summary>
    /// Caja de varias líneas (alto 72, ajuste de línea, Enter inserta salto, texto arriba con 6 px de relleno).
    /// </summary>
    public static TextBox CreateMultiline()
    {
        TextBox box = Create();
        box.Height = 72;
        box.AcceptsReturn = true;
        box.TextWrapping = TextWrapping.Wrap;
        box.VerticalContentAlignment = VerticalAlignment.Top;
        box.Padding = new Thickness(8, 6, 8, 6);
        return box;
    }

    /// <summary>
    /// La caja con un aviso gris encima ("Buscar ciudad…") mientras está vacía. El aviso va donde el TextBox pone el cursor: ese punto no es solo
    /// relleno + borde (lo corre el ScrollViewer interno y el estilo que le toque), así que se mide con <c>GetRectFromCharacterIndex(0)</c> una vez
    /// hecho el diseño y cada vez que cambia el tamaño; hasta entonces, la estimación. Con <paramref name="top"/> el aviso va arriba (cajas de varias líneas).
    /// </summary>
    public static Grid WithHint(TextBox box, string hint, bool top = false)
    {
        TextBlock label = Cells.Label(hint, 13);
        label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        double estimateX = box.Padding.Left + box.BorderThickness.Left + 2;
        label.Margin = new Thickness(estimateX, top ? box.Padding.Top + box.BorderThickness.Top : 0, 8, 0);
        label.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Center;
        label.IsHitTestVisible = false;
        label.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        void Align()
        {
            if (!box.IsLoaded) return;
            Rect caret = box.GetRectFromCharacterIndex(0);
            if (caret.IsEmpty || !double.IsFinite(caret.X) || !double.IsFinite(caret.Y)) return;
            double y = top ? caret.Y : 0;
            if (Math.Abs(label.Margin.Left - caret.X) > 0.1 || Math.Abs(label.Margin.Top - y) > 0.1) label.Margin = new Thickness(caret.X, y, 8, 0);
        }
        box.Loaded += (_, _) => box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Align);
        box.SizeChanged += (_, _) => Align();
        box.TextChanged += (_, _) => label.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var field = new Grid();
        field.Children.Add(box);
        field.Children.Add(label);
        return field;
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
        host.SetBinding(Control.VerticalContentAlignmentProperty, new Binding("VerticalContentAlignment") { RelativeSource = RelativeSource.TemplatedParent });
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        border.AppendChild(host);
        var template = new ControlTemplate(typeof(TextBox)) { VisualTree = border };
        template.Seal();
        return s_template = template;
    }
}
