// Origen: ZeroStart/src/ZeroStart.App/Settings/PageHeader.xaml.cs
using System.Windows;
using System.Windows.Controls;

namespace ZeroBar.App.Settings;

/// <summary>
/// Encabezado de cada página de la configuración: baldosa de 36×36 con el glifo del item de navegación, título de 24 px SemiBold
/// y subtítulo de 12 px en una línea.
/// </summary>
public partial class PageHeader : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(PageHeader), new PropertyMetadata("", (d, e) => ((PageHeader)d).TitleText.Text = (string)e.NewValue));
    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(PageHeader), new PropertyMetadata("", (d, e) => ((PageHeader)d).SubtitleText.Text = (string)e.NewValue));
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(PageHeader), new PropertyMetadata("", (d, e) => ((PageHeader)d).Tile.Glyph = (string)e.NewValue));

    public PageHeader() => InitializeComponent();

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
}
