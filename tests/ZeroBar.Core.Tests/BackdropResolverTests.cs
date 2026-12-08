using ZeroBar.Core.Theme;

namespace ZeroBar.Core.Tests;

public class BackdropResolverTests
{
    [Theory]
    [InlineData(Backdrop.Solid, true, true)]
    [InlineData(Backdrop.Solid, false, false)]
    public void Solid_is_always_solid_and_never_a_fallback(Backdrop requested, bool transparency, bool mica)
    {
        var d = BackdropResolver.Resolve(requested, transparency, mica);
        Assert.Equal(Backdrop.Solid, d.Effective);
        Assert.False(d.FellBack);
    }

    [Theory]
    [InlineData(Backdrop.Acrylic, true, true)]
    [InlineData(Backdrop.Acrylic, true, false)]   // Mica no disponible no afecta al Acrílico
    [InlineData(Backdrop.Mica, true, true)]
    public void Acrylic_and_mica_are_kept_when_everything_is_available(Backdrop requested, bool transparency, bool mica)
    {
        var d = BackdropResolver.Resolve(requested, transparency, mica);
        Assert.Equal(requested, d.Effective);
        Assert.Null(d.FallbackReason);
    }

    [Theory]
    [InlineData(Backdrop.Acrylic, true)]
    [InlineData(Backdrop.Acrylic, false)]
    [InlineData(Backdrop.Mica, true)]
    [InlineData(Backdrop.Mica, false)]
    public void System_transparency_off_falls_back_to_solid(Backdrop requested, bool mica)
    {
        var d = BackdropResolver.Resolve(requested, systemTransparencyEnabled: false, mica);
        Assert.Equal(Backdrop.Solid, d.Effective);
        Assert.Contains("transparencia", d.FallbackReason);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // Transparente no depende de Mica
    public void Transparent_is_kept_when_system_transparency_is_on(bool mica)
    {
        var d = BackdropResolver.Resolve(Backdrop.Transparent, systemTransparencyEnabled: true, mica);
        Assert.Equal(Backdrop.Transparent, d.Effective);
        Assert.Null(d.FallbackReason);
        Assert.False(d.FellBack);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Transparent_with_system_transparency_off_falls_back_to_solid_with_the_same_reason_as_acrylic(bool mica)
    {
        var d = BackdropResolver.Resolve(Backdrop.Transparent, systemTransparencyEnabled: false, mica);
        Assert.Equal(Backdrop.Solid, d.Effective);
        Assert.Contains("transparencia", d.FallbackReason);
        Assert.Equal(BackdropResolver.Resolve(Backdrop.Acrylic, false, mica).FallbackReason, d.FallbackReason);
    }

    [Fact]
    public void Mica_without_support_falls_back_to_solid_with_its_own_reason()
    {
        var d = BackdropResolver.Resolve(Backdrop.Mica, systemTransparencyEnabled: true, micaAvailable: false);
        Assert.Equal(Backdrop.Solid, d.Effective);
        Assert.Contains("Mica", d.FallbackReason);
    }

    [Theory]
    [InlineData(null, true)]   // ausente = activada (default de Windows)
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(2, true)]
    public void Transparency_comes_from_the_registry_value(int? value, bool enabled)
        => Assert.Equal(enabled, BackdropResolver.TransparencyFromRegistry(value));
}
