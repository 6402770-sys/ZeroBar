using FluentAssertions;
using ZeroBar.Core.Shell;

namespace ZeroBar.Core.Tests;

public sealed class TaskbarStateFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zerobar-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "taskbar-state.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Missing_file_reads_as_null_and_does_not_exist()
    {
        var f = new TaskbarStateFile(FilePath);
        f.Exists.Should().BeFalse();
        f.TryRead().Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Written_state_round_trips(int state)
    {
        var f = new TaskbarStateFile(FilePath);
        f.WriteIfAbsent(state).Should().BeTrue();
        f.Exists.Should().BeTrue();
        new TaskbarStateFile(FilePath).TryRead().Should().Be(state);
    }

    [Fact]
    public void Existing_file_is_never_overwritten()
    {
        var f = new TaskbarStateFile(FilePath);
        f.WriteIfAbsent(2).Should().BeTrue();
        f.WriteIfAbsent(1).Should().BeFalse();
        f.TryRead().Should().Be(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("{ \"state\": 1 }")]
    [InlineData("-1")]
    [InlineData("7")]
    [InlineData("99999999999999999999")]
    public void Corrupt_file_reads_as_null_but_still_counts_as_existing(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, content);
        var f = new TaskbarStateFile(FilePath);
        f.TryRead().Should().BeNull();
        f.Exists.Should().BeTrue();
        f.WriteIfAbsent(2).Should().BeFalse();
    }

    [Fact]
    public void Read_tolerates_bom_and_whitespace()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(FilePath, [0xEF, 0xBB, 0xBF, (byte)'1', (byte)'\r', (byte)'\n']);
        new TaskbarStateFile(FilePath).TryRead().Should().Be(1);
    }

    [Fact]
    public void Delete_removes_the_file_and_tolerates_a_missing_one()
    {
        var f = new TaskbarStateFile(FilePath);
        f.WriteIfAbsent(1);
        f.Delete();
        f.Exists.Should().BeFalse();
        var act = () => f.Delete();
        act.Should().NotThrow();
    }

    [Fact]
    public void Write_can_happen_again_after_delete()
    {
        var f = new TaskbarStateFile(FilePath);
        f.WriteIfAbsent(1);
        f.Delete();
        f.WriteIfAbsent(2).Should().BeTrue();
        f.TryRead().Should().Be(2);
    }
}
