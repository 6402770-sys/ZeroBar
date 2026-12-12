using FluentAssertions;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class WidgetOptionsTests
{
    private static WidgetInstance With(string key, string value) =>
        new() { Id = "x", Type = "clock", Settings = new Dictionary<string, string> { [key] = value } };

    private static readonly WidgetInstance Empty = new() { Id = "x", Type = "clock" };

    [Fact]
    public void Missing_or_invalid_values_give_the_defaults()
    {
        WidgetOptions.MediaVisualizer(Empty).Should().BeTrue();
        WidgetOptions.ClockDate(Empty).Should().Be(ClockDateMode.Auto);
        WidgetOptions.StatsShow(Empty).Should().Be(StatsShowMode.Both);

        WidgetOptions.MediaVisualizer(With("visualizer", "maybe")).Should().BeTrue();
        WidgetOptions.ClockDate(With("date", "sometimes")).Should().Be(ClockDateMode.Auto);
        WidgetOptions.StatsShow(With("show", "gpu")).Should().Be(StatsShowMode.Both);
        WidgetOptions.ClockDate(new WidgetInstance { Settings = null! }).Should().Be(ClockDateMode.Auto);
    }

    [Fact]
    public void Valid_values_are_read_ignoring_case_and_spaces()
    {
        WidgetOptions.MediaVisualizer(With("visualizer", "off")).Should().BeFalse();
        WidgetOptions.MediaVisualizer(With("visualizer", " OFF ")).Should().BeFalse();
        WidgetOptions.MediaVisualizer(With("visualizer", "on")).Should().BeTrue();
        WidgetOptions.ClockDate(With("date", "always")).Should().Be(ClockDateMode.Always);
        WidgetOptions.ClockDate(With("date", "Never")).Should().Be(ClockDateMode.Never);
        WidgetOptions.StatsShow(With("show", "cpu")).Should().Be(StatsShowMode.Cpu);
        WidgetOptions.StatsShow(With("show", "RAM")).Should().Be(StatsShowMode.Ram);
    }

    [Fact]
    public void Value_strings_round_trip()
    {
        foreach (var mode in Enum.GetValues<ClockDateMode>())
            WidgetOptions.ClockDate(With("date", WidgetOptions.ClockDateValue(mode))).Should().Be(mode);
        foreach (var mode in Enum.GetValues<StatsShowMode>())
            WidgetOptions.StatsShow(With("show", WidgetOptions.StatsShowValue(mode))).Should().Be(mode);
        WidgetOptions.MediaVisualizer(With("visualizer", WidgetOptions.VisualizerValue(false))).Should().BeFalse();
        WidgetOptions.MediaVisualizer(With("visualizer", WidgetOptions.VisualizerValue(true))).Should().BeTrue();
    }

    [Fact]
    public void Every_widget_type_has_a_name_in_both_languages_and_a_glyph()
    {
        var before = L.Current;
        try
        {
            foreach (string type in WidgetTypes.All)
            {
                WidgetCatalog.Glyph(type).Should().HaveLength(1, type);
                L.Set(Lang.Es);
                string es = WidgetCatalog.Name(type);
                L.Set(Lang.En);
                string en = WidgetCatalog.Name(type);
                es.Should().NotBeNullOrWhiteSpace().And.NotBe(type);
                en.Should().NotBeNullOrWhiteSpace().And.NotBe(type);
            }
            // Un glifo por tipo, salvo los que comparten a propósito: los dos widgets de notificaciones (la campana, T17d2) y los "X de Windows",
            // que llevan el glifo de su widget propio (eso se comprueba en NativeTwinTests).
            WidgetTypes.All.Where(t => t != WidgetTypes.NotificationCenter && !WidgetTypes.IsNativeTwin(t)).Select(WidgetCatalog.Glyph).Should().OnlyHaveUniqueItems();
        }
        finally { L.Set(before); }
    }
}
