using System.Globalization;
using FluentAssertions;
using ZeroBar.Core.Ipc;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class PipeProtocolTests
{
    public static TheoryData<PipeCommand, string> Commands() => new()
    {
        { new ToggleAtCommand(BarEdge.Bottom, 960, 1032), "toggle-at bottom 960 1032" },
        { new ToggleAtCommand(BarEdge.Top, -1500, 52), "toggle-at top -1500 52" },
        { new ShowSettingsCommand(), "show-settings" },
        { new ReloadThemeCommand(), "reload-theme" },
        { new QuitCommand(), "quit" },
    };

    [Theory]
    [MemberData(nameof(Commands))]
    public void Format_and_parse_round_trip(PipeCommand command, string line)
    {
        PipeProtocol.Format(command).Should().Be(line);
        PipeProtocol.TryParse(line, out var parsed).Should().BeTrue();
        parsed.Should().Be(command);
    }

    [Theory]
    [InlineData("  TOGGLE-AT   Top 10 20  ", BarEdge.Top, 10, 20)]
    [InlineData("toggle-at bottom +5 -7\r", BarEdge.Bottom, 5, -7)]
    public void Parse_tolerates_case_and_spaces(string line, BarEdge edge, int x, int y)
    {
        PipeProtocol.TryParse(line, out var parsed).Should().BeTrue();
        parsed.Should().Be(new ToggleAtCommand(edge, x, y));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("show")]
    [InlineData("quit now")]
    [InlineData("toggle-at")]
    [InlineData("toggle-at bottom 10")]
    [InlineData("toggle-at left 10 20")]
    [InlineData("toggle-at bottom 10 20 30")]
    [InlineData("toggle-at bottom 10.5 20")]
    [InlineData("toggle-at bottom 1,000 20")]
    [InlineData("toggle-at bottom 99999999999 20")]
    public void Parse_rejects_invalid_lines(string? line)
    {
        PipeProtocol.TryParse(line, out var parsed).Should().BeFalse();
        parsed.Should().BeNull();
    }

    [Fact]
    public void Format_ignores_the_current_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            PipeProtocol.Format(new ToggleAtCommand(BarEdge.Bottom, -12, 34)).Should().Be("toggle-at bottom -12 34");
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
