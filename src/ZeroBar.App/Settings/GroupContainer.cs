using System.Windows;
using System.Windows.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroBar.App.Settings;

/// <summary>
/// Recuadro con borde, sangrado 16 px, que va debajo de la ficha de un grupo en la página Widgets y lleva las fichas de sus widgets
/// (<see cref="Cards"/>). Vacío muestra un texto gris. Es destino del arrastre (la página le pone los eventos): el indicador de inserción
/// es una línea de 2 px superpuesta, como la de las columnas. No decide nada.
/// </summary>
public sealed class GroupContainer : Border
{
    public GroupContainer(string groupId, string emptyHint)
    {
        GroupId = groupId;
        Margin = new Thickness(16, 0, 0, 4);
        Padding = new Thickness(6, 6, 6, 2);
        CornerRadius = new CornerRadius(6);
        BorderThickness = new Thickness(1);
        Background = System.Windows.Media.Brushes.Transparent; // no nulo: así recibe el arrastre en todo el recuadro
        AllowDrop = true;
        SetResourceReference(BorderBrushProperty, "ControlStrokeColorDefaultBrush");

        Cards = new StackPanel();
        Hint = new TextBlock
        {
            Text = emptyHint,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(8, 6, 8, 10),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        Hint.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        Indicator = new Border
        {
            Height = 2,
            CornerRadius = new CornerRadius(1),
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        Indicator.SetResourceReference(BackgroundProperty, "AccentFillColorDefaultBrush");

        Body = new Grid();
        Body.Children.Add(Cards);
        Body.Children.Add(Hint);
        Body.Children.Add(Indicator);
        Child = Body;
    }

    public string GroupId { get; }

    /// <summary>Las fichas de los widgets del grupo, en orden.</summary>
    public StackPanel Cards { get; }

    /// <summary>Cuadrícula que contiene las fichas y el indicador (las coordenadas del indicador son las de ella).</summary>
    public Grid Body { get; }

    public Border Indicator { get; }

    private TextBlock Hint { get; }

    public void SetEmpty(bool empty) => Hint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
}
