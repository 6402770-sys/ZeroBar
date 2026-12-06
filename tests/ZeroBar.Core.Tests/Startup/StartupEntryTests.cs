// Origen: ZeroStart/tests/ZeroStart.Core.Tests/Startup/StartupEntryTests.cs
using FluentAssertions;
using ZeroBar.Core.Startup;

namespace ZeroBar.Core.Tests.Startup;

public sealed class StartupEntryTests
{
    private const string Exe = @"C:\Apps\ZeroBar\ZeroBar.App.exe";

    [Fact]
    public void BuildCommand_QuotesPath_WithoutArguments() =>
        StartupEntry.BuildCommand(Exe).Should().Be("\"C:\\Apps\\ZeroBar\\ZeroBar.App.exe\"");

    [Fact]
    public void ValueName_IsZeroBar() => StartupEntry.ValueName.Should().Be("ZeroBar");

    [Fact]
    public void Enabled_Missing_Writes() => StartupEntry.Decide(null, Exe, true).Should().Be(StartupAction.Write);

    [Fact]
    public void Enabled_SameValue_DoesNothing() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(Exe), Exe, true).Should().Be(StartupAction.None);

    [Fact]
    public void Enabled_SameValueDifferentCase_DoesNothing() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(Exe).ToUpperInvariant(), Exe, true).Should().Be(StartupAction.None);

    [Fact]
    public void Enabled_OtherPath_Updates() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(@"D:\old\ZeroBar.App.exe"), Exe, true).Should().Be(StartupAction.Write);

    [Fact]
    public void Enabled_WithExtraArgument_Updates() =>
        StartupEntry.Decide($"\"{Exe}\" --background", Exe, true).Should().Be(StartupAction.Write);

    [Fact]
    public void Disabled_Existing_Deletes() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(Exe), Exe, false).Should().Be(StartupAction.Delete);

    [Fact]
    public void Disabled_Missing_DoesNothing() => StartupEntry.Decide(null, Exe, false).Should().Be(StartupAction.None);
}
