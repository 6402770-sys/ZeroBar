using FluentAssertions;
using ZeroBar.Core;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void AppPaths_root_ends_with_ZeroBar() =>
        Path.GetFileName(AppPaths.Root).Should().Be("ZeroBar");

    [Fact]
    public void L_returns_spanish_by_default() =>
        L.T("hola", "hello").Should().Be("hola");
}
