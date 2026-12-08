using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.Core.Settings;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroBar.App.Settings;

/// <summary>
/// Ficha de un widget en la página Widgets: agarradera gris, glifo del tipo, nombre y, a la derecha, la × que quita el widget (solo se
/// ve con el mouse encima o con el foco adentro). Elegida = borde de acento de 2 px. No decide nada: la página le pone los eventos
/// (clic, arrastre, teclado) y la reconstruye cuando cambia el modelo.
/// </summary>
public sealed class WidgetCard : Grid
{
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly Border _frame, _selected;

    /// <param name="groupId">Id del grupo que la contiene (null: va directo en la zona).</param>
    public WidgetCard(string id, string type, BarZone zone, string name, string glyph, string removeTip, string? groupId = null)
    {
        WidgetId = id;
        WidgetType = type;
        Zone = zone;
        GroupId = groupId;
        Height = 40;
        Margin = new Thickness(0, 0, 0, 4);
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = System.Windows.Input.Cursors.Hand;
        System.Windows.Automation.AutomationProperties.SetName(this, name);

        _frame = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
        _frame.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        _frame.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        _selected = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        _selected.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");

        var row = new Grid { Margin = new Thickness(10, 0, 4, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock handle = Icon("", 14, "TextFillColorTertiaryBrush");
        handle.Margin = new Thickness(0, 0, 10, 0);
        TextBlock icon = Icon(glyph, 16, "TextFillColorPrimaryBrush");
        icon.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(icon, 1);
        var label = new TextBlock { Text = name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        Grid.SetColumn(label, 2);

        RemoveButton = new Wpf.Ui.Controls.Button
        {
            Appearance = Wpf.Ui.Controls.ControlAppearance.Transparent,
            Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 12 },
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Focusable = false,
            Opacity = 0,
            IsHitTestVisible = false,
            ToolTip = removeTip,
            Cursor = System.Windows.Input.Cursors.Arrow,
        };
        System.Windows.Automation.AutomationProperties.SetName(RemoveButton, removeTip);
        Grid.SetColumn(RemoveButton, 3);

        row.Children.Add(handle);
        row.Children.Add(icon);
        row.Children.Add(label);
        row.Children.Add(RemoveButton);
        Children.Add(_frame);
        Children.Add(row);
        Children.Add(_selected);

        MouseEnter += (_, _) => SyncRemove();
        MouseLeave += (_, _) => SyncRemove();
        IsKeyboardFocusWithinChanged += (_, _) =>
        {
            SyncRemove();
            if (IsKeyboardFocusWithin) _frame.SetResourceReference(Border.BorderBrushProperty, "TextFillColorSecondaryBrush");
            else _frame.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        };
    }

    public string WidgetId { get; }
    public string WidgetType { get; }
    public BarZone Zone { get; }

    /// <summary>El grupo que contiene al widget (T17h), o null si está directo en la zona.</summary>
    public string? GroupId { get; }

    public Wpf.Ui.Controls.Button RemoveButton { get; }

    public void SetSelected(bool selected) => _selected.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>¿El origen del evento es la × (o algo adentro)? Así un clic en ella no empieza un arrastre ni elige la ficha.</summary>
    public bool IsOnRemove(object? source)
    {
        for (var d = source as DependencyObject; d is not null && !ReferenceEquals(d, this); d = ParentOf(d))
            if (ReferenceEquals(d, RemoveButton)) return true;
        return false;
    }

    private static DependencyObject? ParentOf(DependencyObject d) =>
        d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    private void SyncRemove()
    {
        bool show = IsMouseOver || IsKeyboardFocusWithin;
        RemoveButton.Opacity = show ? 1 : 0;
        RemoveButton.IsHitTestVisible = show;
    }

    private static TextBlock Icon(string glyph, double size, string brushKey)
    {
        var t = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return t;
    }
}
