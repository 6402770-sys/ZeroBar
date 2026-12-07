using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class CustomCommandTests
{
    [Theory]
    [InlineData("data.temp", "23")]
    [InlineData("items.0.name", "uno")]
    [InlineData("items.1.name", "dos")]
    [InlineData("ok", "true")]
    [InlineData("txt", "hola")]
    [InlineData("nada", "")]
    [InlineData("data", "{\"temp\":23}")]
    public void Json_path_extracts_values(string path, string expected)
    {
        const string json = """{"data":{"temp":23},"items":[{"name":"uno"},{"name":"dos"}],"ok":true,"txt":"hola","nada":null}""";
        CustomCommandText.ExtractJson(json, path).Should().Be((expected, (string?)null));
    }

    [Theory]
    [InlineData("data.nope")]
    [InlineData("items.5.name")]
    [InlineData("items.x")]
    [InlineData("txt.más")]
    public void Json_path_missing_is_an_error(string path)
    {
        (string? value, string? error) = CustomCommandText.ExtractJson("""{"data":{"temp":1},"items":[{"name":"a"}],"txt":"x"}""", path);
        value.Should().BeNull();
        error.Should().Be($"no se encontró «{path}»");
    }

    [Fact]
    public void Json_that_is_not_json_is_an_error() =>
        CustomCommandText.ExtractJson("hola", "a").Error.Should().Contain("JSON");

    [Fact]
    public void First_line_skips_blanks_and_trims() =>
        CustomCommandText.FirstLine("\r\n  \r\n  hola mundo  \r\nsegunda").Should().Be("hola mundo");

    [Theory]
    [InlineData("T:", "23", "T: 23")]
    [InlineData(null, "23", "23")]
    [InlineData("T:", "", "T:")]
    [InlineData("", "", "")]
    public void Prefix_and_value_are_joined(string? prefix, string value, string expected) =>
        CustomCommandText.Compose(prefix, value).Should().Be(expected);

    [Theory]
    [InlineData("10", 10)]
    [InlineData("3600", 3600)]
    [InlineData("7", 60)]
    [InlineData("abc", 60)]
    [InlineData(null, 60)]
    public void Interval_parses_with_default(string? value, int expected) =>
        CustomCommandText.ParseInterval(value).Should().Be(expected);

    [Theory]
    [InlineData("300", 300)]
    [InlineData("250", 150)]
    [InlineData(null, 150)]
    public void Width_parses_with_default(string? value, int expected) =>
        CustomCommandText.ParseWidth(value).Should().Be(expected);

    [Fact]
    public void Interval_labels() =>
        CustomCommandText.Intervals.Select(CustomCommandText.IntervalLabel).Should().Equal("10 s", "30 s", "1 min", "5 min", "15 min", "1 h");

    [Fact]
    public void Evaluate_uses_first_line_and_full_tooltip()
    {
        CustomCommandResult r = CustomCommandText.Evaluate(new CommandOutcome(0, false, "\nuno\ndos\n", ""), null, Lang.Es);
        r.Should().Be(new CustomCommandResult(false, "uno", "\nuno\ndos".TrimStart('\n')));
    }

    [Fact]
    public void Evaluate_applies_the_json_path_and_reports_a_missing_one()
    {
        CustomCommandText.Evaluate(new CommandOutcome(0, false, """{"a":{"b":5}}""", ""), "a.b", Lang.Es).Value.Should().Be("5");
        CustomCommandResult bad = CustomCommandText.Evaluate(new CommandOutcome(0, false, """{"a":1}""", ""), "a.b", Lang.Es);
        bad.IsError.Should().BeTrue();
        bad.Tooltip.Should().Be("no se encontró «a.b»");
    }

    [Fact]
    public void Evaluate_reports_exit_code_stderr_and_timeout()
    {
        CustomCommandResult code = CustomCommandText.Evaluate(new CommandOutcome(3, false, "x", "\nboom\nmás"), null, Lang.En);
        code.IsError.Should().BeTrue();
        code.Tooltip.Should().Be("Exit code 3: boom");
        CustomCommandText.Evaluate(new CommandOutcome(1, false, "", ""), null, Lang.Es).Tooltip.Should().Be("Código de salida 1");
        CustomCommandText.Evaluate(new CommandOutcome(null, true, "", ""), null, Lang.Es).Tooltip.Should().Be("Tiempo agotado (10 s)");
        CustomCommandText.Evaluate(new CommandOutcome(null, false, "", "", "no existe"), null, Lang.Es).IsError.Should().BeTrue();
    }

    [Fact]
    public void Tooltip_is_capped_at_20_lines_and_empty_output_is_labelled()
    {
        string many = string.Join('\n', Enumerable.Range(1, 30).Select(i => $"l{i}"));
        string tip = CustomCommandText.TooltipOutput(many, Lang.Es);
        tip.Split('\n').Should().HaveCount(20);
        tip.Should().EndWith("l20…");
        CustomCommandText.TooltipOutput("  \r\n", Lang.Es).Should().Be("(sin salida)");
        CustomCommandText.TooltipOutput("", Lang.En).Should().Be("(no output)");
    }

    [Fact]
    public void Widget_is_registered_with_options()
    {
        WidgetTypes.All.Should().Contain(WidgetTypes.Custom);
        WidgetCatalog.Name(WidgetTypes.Custom).Should().NotBe(WidgetTypes.Custom);
        WidgetCatalog.Glyph(WidgetTypes.Custom).Should().Be(CustomCommandText.CatalogGlyph);
        WidgetTypes.All.Where(t => WidgetCatalog.Glyph(t) == CustomCommandText.CatalogGlyph).Should().Equal(WidgetTypes.Custom);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Custom, 48).Should().BeGreaterThan(0);

        var w = new WidgetInstance { Id = "c", Type = WidgetTypes.Custom, Settings = new Dictionary<string, string> { ["command"] = " echo Hi ", ["interval"] = "30", ["json"] = "a.b", ["prefix"] = "T:", ["width"] = "200" } };
        WidgetOptions.CustomCommand(w).Should().Be("echo Hi");
        WidgetOptions.CustomInterval(w).Should().Be(30);
        WidgetOptions.CustomJsonPath(w).Should().Be("a.b");
        WidgetOptions.CustomPrefix(w).Should().Be("T:");
        WidgetOptions.CustomWidth(w).Should().Be(200);
        var empty = new WidgetInstance { Id = "e", Type = WidgetTypes.Custom };
        WidgetOptions.CustomCommand(empty).Should().BeNull();
        WidgetOptions.CustomInterval(empty).Should().Be(60);
        WidgetOptions.CustomWidth(empty).Should().Be(150);
    }
}
