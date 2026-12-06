// Origen: ZeroStart/src/ZeroStart.App/Settings/CategoryTile.cs (sin la paleta de categorías: solo el acento)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace ZeroBar.App.Settings;

/// <summary>
/// Baldosa de 36×36 (radio 8) con un glifo Segoe Fluent de 18 px: fondo = tinte del acento vigente de Wpf.Ui (el del tema compartido
/// de ZeroBar) y glifo en color de texto de acento. Se repinta al cambiar el tema mientras está en pantalla; fuera de ella no escucha nada.
/// </summary>
public sealed class GlyphTile : Border
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(GlyphTile), new PropertyMetadata("", (d, e) => ((GlyphTile)d)._glyph.Text = (string)e.NewValue));

    private readonly TextBlock _glyph = new()
    {
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontSize = 18,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public GlyphTile()
    {
        Width = Height = 36;
        CornerRadius = new CornerRadius(8);
        Child = _glyph;
        _glyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            ApplicationThemeManager.Changed -= OnAccentChanged;
            ApplicationThemeManager.Changed += OnAccentChanged;
        };
        Unloaded += (_, _) => ApplicationThemeManager.Changed -= OnAccentChanged;
    }

    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    private void OnAccentChanged(ApplicationTheme _, Color __) => Dispatcher.BeginInvoke(new Action(Refresh));

    private void Refresh()
    {
        bool dark = ApplicationThemeManager.GetAppTheme() != ApplicationTheme.Light;
        var accent = ApplicationAccentColorManager.SystemAccent;
        var tint = new SolidColorBrush(Color.FromArgb((byte)(dark ? 56 : 40), accent.R, accent.G, accent.B));
        tint.Freeze();
        Background = tint;
    }
}
