using FluentAssertions;
using ZeroBar.Core.Shell;

namespace ZeroBar.Core.Tests;

public sealed class LaunchModeTests
{
    [Fact]
    public void No_arguments_is_the_bar() => LaunchMode.Parse([]).Should().Be(new LaunchMode(LaunchKind.Bar));

    [Fact]
    public void Restore_taskbar() => LaunchMode.Parse(["--restore-taskbar"]).Should().Be(new LaunchMode(LaunchKind.RestoreTaskbar));

    [Fact]
    public void Restore_taskbar_deep() =>
        LaunchMode.Parse(["--restore-taskbar", "--deep"]).Should().Be(new LaunchMode(LaunchKind.RestoreTaskbar, Deep: true));

    [Fact]
    public void Quit() => LaunchMode.Parse(["--quit"]).Should().Be(new LaunchMode(LaunchKind.Quit));

    [Fact]
    public void Watchdog_carries_the_pid() =>
        LaunchMode.Parse(["--watchdog", "1234"]).Should().Be(new LaunchMode(LaunchKind.Watchdog, Pid: 1234));

    [Fact]
    public void Watchdog_launch_carries_the_pid() =>
        LaunchMode.Parse(["--watchdog-launch", "42"]).Should().Be(new LaunchMode(LaunchKind.WatchdogLaunch, Pid: 42));

    [Fact]
    public void Arguments_are_case_insensitive() =>
        LaunchMode.Parse(["--RESTORE-Taskbar", "--DEEP"]).Should().Be(new LaunchMode(LaunchKind.RestoreTaskbar, Deep: true));

    [Theory]
    [InlineData("--bogus")]
    [InlineData("restore-taskbar")]
    [InlineData("--deep")]
    [InlineData("--watchdog")]
    [InlineData("--watchdog-launch")]
    [InlineData("--watchdog", "abc")]
    [InlineData("--watchdog", "0")]
    [InlineData("--watchdog", "-5")]
    [InlineData("--watchdog", "12", "13")]
    [InlineData("--watchdog", "1.5")]
    [InlineData("--quit", "now")]
    [InlineData("--restore-taskbar", "--shallow")]
    [InlineData("--restore-taskbar", "--deep", "--deep")]
    [InlineData("--restore-taskbar", "")]
    [InlineData("")]
    public void Anything_else_is_invalid(params string[] args)
    {
        var mode = LaunchMode.Parse(args);
        mode.Kind.Should().Be(LaunchKind.Invalid);
        LaunchMode.InvalidExitCode.Should().Be(2);
    }
}
