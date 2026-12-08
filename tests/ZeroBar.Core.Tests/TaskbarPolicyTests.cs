using ZeroBar.Core.Shell;

namespace ZeroBar.Core.Tests;

public class TaskbarPolicyTests
{
    [Theory]
    [InlineData(2, 1, 2)]
    [InlineData(1, 2, 1)]
    [InlineData(0, 1, 0)]
    public void ResolveState_prefers_the_stored_value(int stored, int live, int expected)
        => Assert.Equal(expected, TaskbarPolicy.ResolveState(stored, live));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ResolveState_falls_back_to_live_when_nothing_stored(int live)
        => Assert.Equal(live, TaskbarPolicy.ResolveState(null, live));

    [Fact]
    public void Same_tray_and_pid_is_not_a_restart()
        => Assert.False(TaskbarPolicy.IsExplorerRestart(100, 7, 100, 7));

    [Fact]
    public void New_tray_window_is_a_restart()
        => Assert.True(TaskbarPolicy.IsExplorerRestart(100, 7, 200, 7));

    [Fact]
    public void New_pid_is_a_restart()
        => Assert.True(TaskbarPolicy.IsExplorerRestart(100, 7, 100, 9));

    [Fact]
    public void No_explorer_tray_now_is_not_a_restart()
        => Assert.False(TaskbarPolicy.IsExplorerRestart(100, 7, 0, 0));

    [Fact]
    public void Explorer_appearing_after_none_at_startup_is_a_restart()
        => Assert.True(TaskbarPolicy.IsExplorerRestart(0, 0, 200, 9));

    [Fact]
    public void Exit_of_the_current_explorer_starts_the_new_tray_watch()
        => Assert.True(TaskbarPolicy.ShouldWatchForNewTray(restored: false, exitedPid: 7, currentPid: 7));

    [Fact]
    public void Exit_of_a_replaced_explorer_is_ignored()
        => Assert.False(TaskbarPolicy.ShouldWatchForNewTray(restored: false, exitedPid: 7, currentPid: 9));

    [Fact]
    public void Nothing_is_watched_once_restored()
        => Assert.False(TaskbarPolicy.ShouldWatchForNewTray(restored: true, exitedPid: 7, currentPid: 7));

    [Fact]
    public void Pid_zero_is_never_watched()
        => Assert.False(TaskbarPolicy.ShouldWatchForNewTray(restored: false, exitedPid: 0, currentPid: 0));
}
