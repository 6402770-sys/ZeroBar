// Origen: ZeroStart/src/ZeroStart.App/Settings/SettingCard.cs (sin la paleta de categorías ni la aparición escalonada)
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroBar.App.Settings;

/// <summary>
/// CardControl con título de 14 px y descripción de 12 px en color secundario como Header; el control va a la derecha.
/// Con <see cref="Glyph"/> muestra a la izquierda la baldosa de 36×36 (<see cref="GlyphTile"/>).
/// </summary>
public class SettingCard : CardControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(SettingCard), new PropertyMetadata("", (d, _) => ((SettingCard)d).Sync()));
    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(SettingCard), new PropertyMetadata("", (d, _) => ((SettingCard)d).Sync()));
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(SettingCard), new PropertyMetadata("", (d, _) => ((SettingCard)d).SyncTile()));

    private readonly TextBlock _title = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _desc = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 0) };
    private readonly StackPanel _texts = new();
    private GlyphTile? _tile;

    public SettingCard()
    {
        SetResourceReference(StyleProperty, typeof(CardControl)); // el estilo implícito de Wpf.Ui es por tipo exacto
        Margin = new Thickness(0, 0, 0, 4);
        _title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        _desc.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        _texts.Children.Add(_title);
        _texts.Children.Add(_desc);
        Header = _texts;
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>Glifo Segoe Fluent de la baldosa izquierda; vacío = sin baldosa.</summary>
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    private void Sync()
    {
        _title.Text = Title;
        _desc.Text = Description;
        _desc.Visibility = string.IsNullOrEmpty(Description) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SyncTile()
    {
        if (string.IsNullOrEmpty(Glyph))
        {
            _tile = null;
            Header = _texts;
            return;
        }
        if (_tile is null)
        {
            _tile = new GlyphTile { VerticalAlignment = VerticalAlignment.Center };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _texts.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(_texts, 1);
            Header = null; // _texts pasa de Header directo a hijo de la grilla
            grid.Children.Add(_tile);
            grid.Children.Add(_texts);
            Header = grid;
        }
        _tile.Glyph = Glyph;
    }
}
