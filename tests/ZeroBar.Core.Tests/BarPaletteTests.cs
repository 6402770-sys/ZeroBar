using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;

namespace ZeroBar.Core.Tests;

public class BarPaletteTests
{
    private static readonly Argb Accent = Argb.Opaque(0x12, 0x34, 0x56);

    [Theory]
    [InlineData(ThemeMode.Dark, true, true)]
    [InlineData(ThemeMode.Dark, false, true)]
    [InlineData(ThemeMode.Light, true, false)]
    [InlineData(ThemeMode.Light, false, false)]
    [InlineData(ThemeMode.System, true, false)]
    [InlineData(ThemeMode.System, false, true)]
    public void Dark_resolves_from_mode_and_system(ThemeMode mode, bool systemLight, bool expectedDark)
        => Assert.Equal(expectedDark, BarPaletteResolver.ResolveDark(mode, systemLight));

    [Fact]
    public void Accent_uses_the_theme_hex_or_falls_back_to_the_system()
    {
        var system = Argb.Opaque(1, 2, 3);
        Assert.Equal(Argb.Opaque(0xAB, 0xCD, 0xEF), BarPaletteResolver.ResolveAccent("#abcdef", system));
        Assert.Equal(system, BarPaletteResolver.ResolveAccent(ZeroBar.Core.Theme.ZeroTheme.SystemAccent, system));
        Assert.Equal(system, BarPaletteResolver.ResolveAccent("nope", system));
        Assert.Equal(system, BarPaletteResolver.ResolveAccent(null, system));
    }

    [Fact]
    public void Dark_default_palette_matches_the_spec()
    {
        var p = BarPaletteResolver.Resolve(dark: true, Accent, new AppearanceSettings());
        Assert.True(p.IsDark);
        Assert.Equal(new Argb(235, 0x1C, 0x1E, 0x24), p.Background);       // #1C1E24 al 92 %
        Assert.Equal(new Argb(230, 255, 255, 255), p.Text);                  // blanco al 90 %
        Assert.Equal(Accent, p.Accent);
        Assert.Equal(new Argb(20, 255, 255, 255), p.Outline);                // blanco al 8 %
        Assert.Equal(new Argb(20, 255, 255, 255), p.Hover);                  // 8 %
        Assert.Equal(new Argb(13, 255, 255, 255), p.Pressed);                // 5 %
        Assert.Equal(new Argb(31, 255, 255, 255), p.Separator);              // 12 %
        Assert.Equal(new Argb(102, 255, 255, 255), p.Gray);                  // 40 %
    }

    [Fact]
    public void Light_palette_uses_light_background_and_dark_text()
    {
        var p = BarPaletteResolver.Resolve(dark: false, Accent, new AppearanceSettings { BackgroundOpacity = 100 });
        Assert.False(p.IsDark);
        Assert.Equal(new Argb(255, 0xF3, 0xF3, 0xF3), p.Background);
        Assert.Equal(new Argb(255, 0x1A, 0x1A, 0x1A), p.Text);
        Assert.Equal(new Argb(20, 0x1A, 0x1A, 0x1A), p.Hover);
        Assert.Equal(new Argb(13, 0x1A, 0x1A, 0x1A), p.Pressed);
    }

    [Fact]
    public void Outline_follows_the_accent_when_asked()
    {
        var a = new AppearanceSettings { OutlineColor = AppearanceSettings.AccentColor, OutlineOpacity = 50 };
        var p = BarPaletteResolver.Resolve(true, Accent, a);
        Assert.Equal(new Argb(128, 0x12, 0x34, 0x56), p.Outline);
    }

    [Fact]
    public void Outline_uses_its_own_color_and_opacity()
    {
        var a = new AppearanceSettings { OutlineColor = "#FF0000", OutlineOpacity = 100 };
        Assert.Equal(new Argb(255, 255, 0, 0), BarPaletteResolver.Resolve(true, Accent, a).Outline);
    }

    [Fact]
    public void Out_of_range_opacity_is_normalized()
    {
        var p = BarPaletteResolver.Resolve(true, Accent, new AppearanceSettings { BackgroundOpacity = 5, OutlineOpacity = 500 });
        Assert.Equal(Argb.PercentToAlpha(AppearanceSettings.MinBackgroundOpacity), p.Background.A);
        Assert.Equal(255, p.Outline.A);
    }

    [Fact]
    public void Abgr_accent_from_the_registry_is_converted()
    {
        // 0xFF785634 = A:FF B:78 G:56 R:34
        Assert.Equal(Argb.Opaque(0x34, 0x56, 0x78), Argb.FromAbgr(0xFF785634));
    }

    [Theory]
    [InlineData("#FFFFFF", true)]
    [InlineData("#ffffff", true)]
    [InlineData("FFFFFF", false)]
    [InlineData("#FFF", false)]
    [InlineData(null, false)]
    public void Hex_parsing(string? text, bool ok) => Assert.Equal(ok, Argb.TryParseHex(text, out _));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(8, 20)]
    [InlineData(12, 31)]
    [InlineData(40, 102)]
    [InlineData(90, 230)]
    [InlineData(100, 255)]
    [InlineData(-5, 0)]
    [InlineData(150, 255)]
    public void Percent_to_alpha(int percent, int alpha) => Assert.Equal(alpha, Argb.PercentToAlpha(percent));

    [Theory]
    [InlineData(92, 70)]
    [InlineData(40, 30)]
    [InlineData(100, 76)]
    [InlineData(0, 0)]
    [InlineData(150, 76)]
    public void Tint_percent_is_the_background_opacity_times_076(int opacity, int percent)
        => Assert.Equal(percent, BarPaletteResolver.TintPercent(opacity));

    [Fact]
    public void Tint_is_the_theme_background_with_the_reduced_opacity()
    {
        var dark = BarPaletteResolver.Resolve(true, Accent, new AppearanceSettings());           // 92 % -> 70 %
        Assert.Equal(new Argb(Argb.PercentToAlpha(70), 0x1C, 0x1E, 0x24), dark.Tint);
        Assert.Equal(179, dark.Tint.A);
        var light = BarPaletteResolver.Resolve(false, Accent, new AppearanceSettings { BackgroundOpacity = 100 });
        Assert.Equal(new Argb(Argb.PercentToAlpha(76), 0xF3, 0xF3, 0xF3), light.Tint);
        Assert.Equal(194, light.Tint.A);
    }

    [Fact]
    public void Tint_does_not_change_the_outline()
    {
        var a = new AppearanceSettings { BackgroundOpacity = 50 };
        var p = BarPaletteResolver.Resolve(true, Accent, a);
        Assert.Equal(new Argb(20, 255, 255, 255), p.Outline);
    }
}
