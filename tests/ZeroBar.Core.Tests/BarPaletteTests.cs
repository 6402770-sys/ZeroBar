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
        Assert.Equal(new Argb(235, 0x20, 0x20, 0x20), p.Background);       // #202020 al 92 %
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
        Assert.Equal(new Argb(Argb.PercentToAlpha(70), 0x20, 0x20, 0x20), dark.Tint);
        Assert.Equal(179, dark.Tint.A);
        var light = BarPaletteResolver.Resolve(false, Accent, new AppearanceSettings { BackgroundOpacity = 100 });
        Assert.Equal(new Argb(Argb.PercentToAlpha(76), 0xF3, 0xF3, 0xF3), light.Tint);
        Assert.Equal(194, light.Tint.A);
    }

    [Fact]
    public void Default_transparent_opacity_is_20_and_the_solid_one_stays_92()
    {
        var a = new AppearanceSettings();
        Assert.Equal(20, a.TransparentOpacity);
        Assert.Equal(92, a.BackgroundOpacity);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(20, 20)]
    [InlineData(80, 80)]
    [InlineData(81, 80)]
    [InlineData(500, 80)]
    public void Transparent_opacity_is_clamped_to_0_80(int value, int expected)
    {
        Assert.Equal(expected, new AppearanceSettings { TransparentOpacity = value }.Normalized().TransparentOpacity);
    }

    [Fact]
    public void Transparent_palette_background_is_the_theme_color_at_the_transparent_opacity()
    {
        var a = new AppearanceSettings { TransparentOpacity = 20, BackgroundOpacity = 92 };

        var dark = BarPaletteResolver.Resolve(true, Accent, a, Backdrop.Transparent);
        Assert.Equal(new Argb(Argb.PercentToAlpha(20), 0x20, 0x20, 0x20), dark.Background);
        Assert.Equal(51, dark.Background.A);

        var light = BarPaletteResolver.Resolve(false, Accent, a, Backdrop.Transparent);
        Assert.Equal(new Argb(51, 0xF3, 0xF3, 0xF3), light.Background);
    }

    [Fact]
    public void Transparent_palette_at_zero_percent_keeps_the_color_with_alpha_0()
    {
        // Alfa 0 pero con color (nunca "sin pincel"): el relleno sigue recibiendo clics.
        var p = BarPaletteResolver.Resolve(true, Accent, new AppearanceSettings { TransparentOpacity = 0 }, Backdrop.Transparent);
        Assert.Equal(new Argb(0, 0x20, 0x20, 0x20), p.Background);
    }

    [Fact]
    public void Transparent_palette_clamps_out_of_range_opacity()
    {
        var p = BarPaletteResolver.Resolve(true, Accent, new AppearanceSettings { TransparentOpacity = 200 }, Backdrop.Transparent);
        Assert.Equal(Argb.PercentToAlpha(AppearanceSettings.MaxTransparentOpacity), p.Background.A);
    }

    [Theory]
    [InlineData(Backdrop.Solid)]
    [InlineData(Backdrop.Acrylic)]
    [InlineData(Backdrop.Mica)]
    public void Other_backdrops_keep_using_the_background_opacity(Backdrop effective)
    {
        var a = new AppearanceSettings { TransparentOpacity = 20, BackgroundOpacity = 92 };
        var p = BarPaletteResolver.Resolve(true, Accent, a, effective);
        Assert.Equal(new Argb(235, 0x20, 0x20, 0x20), p.Background);
        Assert.Equal(179, p.Tint.A);
    }

    [Fact]
    public void Transparent_only_changes_the_background_not_the_rest_of_the_palette()
    {
        var a = new AppearanceSettings();
        var solid = BarPaletteResolver.Resolve(true, Accent, a);
        var transparent = BarPaletteResolver.Resolve(true, Accent, a, Backdrop.Transparent);
        Assert.Equal(solid with { Background = transparent.Background, FlyoutBackground = transparent.FlyoutBackground }, transparent);
    }

    [Theory]
    [InlineData(0, 20, 77)]   // por debajo del mínimo: 30 %
    [InlineData(80, 20, 204)] // no depende de la opacidad de la barra
    [InlineData(80, 80, 204)]
    [InlineData(100, 0, 255)]
    [InlineData(500, 0, 255)] // por encima: 100 %
    public void Transparent_flyout_uses_its_own_opacity(int flyoutOpacity, int transparentOpacity, int alpha)
    {
        var a = new AppearanceSettings { FlyoutOpacity = flyoutOpacity, TransparentOpacity = transparentOpacity };
        var p = BarPaletteResolver.Resolve(true, Accent, a, Backdrop.Transparent);
        Assert.Equal(new Argb((byte)alpha, 0x20, 0x20, 0x20), p.FlyoutBackground);
    }

    [Fact]
    public void Flyout_opacity_defaults_to_80_shared()
    {
        var a = new AppearanceSettings();
        Assert.Equal(80, a.FlyoutOpacity);
        Assert.True(a.FlyoutOpacitySame);
        Assert.Empty(a.FlyoutOpacityByWidget);
    }

    [Fact]
    public void Same_flyout_opacity_ignores_the_per_widget_values()
    {
        var a = new AppearanceSettings { FlyoutOpacity = 70, FlyoutOpacitySame = true, FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 40 } };
        Assert.Equal(70, BarPaletteResolver.FlyoutOpacityPercent(a, "clock"));
        Assert.Equal(70, BarPaletteResolver.FlyoutOpacityPercent(a, null));
    }

    [Fact]
    public void Per_widget_flyout_opacity_applies_only_to_widgets_with_their_own_value()
    {
        var a = new AppearanceSettings { FlyoutOpacity = 70, FlyoutOpacitySame = false, FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 40 } };
        Assert.Equal(40, BarPaletteResolver.FlyoutOpacityPercent(a, "clock"));
        Assert.Equal(70, BarPaletteResolver.FlyoutOpacityPercent(a, "volume"));
        Assert.Equal(70, BarPaletteResolver.FlyoutOpacityPercent(a, null));
        Assert.Equal(new Argb(102, 0xF3, 0xF3, 0xF3), BarPaletteResolver.FlyoutBackgroundFor(false, a, Backdrop.Transparent, "clock"));
        Assert.Equal(new Argb(255, 0xF3, 0xF3, 0xF3), BarPaletteResolver.FlyoutBackgroundFor(false, a, Backdrop.Solid, "clock"));
    }

    [Fact]
    public void Flyout_opacity_values_are_clamped_and_empty_keys_dropped()
    {
        var a = new AppearanceSettings
        {
            FlyoutOpacitySame = false,
            FlyoutOpacityByWidget = new Dictionary<string, int> { ["clock"] = 5, ["volume"] = 250, [" "] = 50, ["media"] = 55 },
        }.Normalized();
        Assert.Equal(3, a.FlyoutOpacityByWidget.Count);
        Assert.Equal(30, a.FlyoutOpacityByWidget["clock"]);
        Assert.Equal(100, a.FlyoutOpacityByWidget["volume"]);
        Assert.Equal(55, a.FlyoutOpacityByWidget["media"]);
    }

    [Theory]
    [InlineData(Backdrop.Solid)]
    [InlineData(Backdrop.Acrylic)]
    [InlineData(Backdrop.Mica)]
    public void Other_backdrops_keep_an_opaque_flyout(Backdrop effective)
    {
        var a = new AppearanceSettings { TransparentOpacity = 20, BackgroundOpacity = 50 };
        Assert.Equal(new Argb(255, 0xF3, 0xF3, 0xF3), BarPaletteResolver.Resolve(false, Accent, a, effective).FlyoutBackground);
    }

    [Fact]
    public void Legibility_shadow_is_black_in_dark_and_white_in_light()
    {
        var dark = LegibilityShadow.For(dark: true);
        Assert.Equal((Argb.Opaque(0, 0, 0), 0.75, 4d, 1d, 270d), (dark.Color, dark.Opacity, dark.BlurRadius, dark.ShadowDepth, dark.Direction));

        var light = LegibilityShadow.For(dark: false);
        Assert.Equal((Argb.Opaque(255, 255, 255), 0.8, 4d, 1d, 270d), (light.Color, light.Opacity, light.BlurRadius, light.ShadowDepth, light.Direction));
    }

    [Fact]
    public void Tint_does_not_change_the_outline()
    {
        var a = new AppearanceSettings { BackgroundOpacity = 50 };
        var p = BarPaletteResolver.Resolve(true, Accent, a);
        Assert.Equal(new Argb(20, 255, 255, 255), p.Outline);
    }
}
