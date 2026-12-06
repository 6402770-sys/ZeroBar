using FluentAssertions;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class SliderMathTests
{
    // Pista de 200 px con inset 9: el centro del pulgar recorre 9..191 (182 px).
    private const double Width = 200, Inset = 9;

    [Theory]
    [InlineData(9, 0)]
    [InlineData(191, 100)]
    [InlineData(100, 50)]
    public void Position_maps_the_travel_to_0_100(double x, int expected) =>
        SliderMath.ValueFromPosition(x, Width, Inset).Should().Be(expected);

    [Theory]
    [InlineData(-50)]
    [InlineData(0)]
    [InlineData(8.9)]
    public void Position_before_the_start_clamps_to_0(double x) =>
        SliderMath.ValueFromPosition(x, Width, Inset).Should().Be(0);

    [Theory]
    [InlineData(191.1)]
    [InlineData(200)]
    [InlineData(5000)]
    public void Position_past_the_end_clamps_to_100(double x) =>
        SliderMath.ValueFromPosition(x, Width, Inset).Should().Be(100);

    [Fact]
    public void Position_rounds_to_the_nearest_value()
    {
        // 1 valor = 1.82 px: 9 + 0.9 px (0.49) redondea a 0; 9 + 0.92 px (0.505) redondea a 1.
        SliderMath.ValueFromPosition(9 + 0.89, Width, Inset).Should().Be(0);
        SliderMath.ValueFromPosition(9 + 0.92, Width, Inset).Should().Be(1);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(18, 9)]
    [InlineData(-5, 0)]
    public void Position_without_travel_is_0(double width, double inset) =>
        SliderMath.ValueFromPosition(5, width, inset).Should().Be(0);

    [Fact]
    public void Position_with_inset_larger_than_half_the_width_is_0() =>
        SliderMath.ValueFromPosition(10, 15, 9).Should().Be(0);

    [Fact]
    public void Position_of_nan_is_0() => SliderMath.ValueFromPosition(double.NaN, Width, Inset).Should().Be(0);

    [Theory]
    [InlineData(0, 9)]
    [InlineData(50, 100)]
    [InlineData(100, 191)]
    [InlineData(-10, 9)]
    [InlineData(250, 191)]
    public void Value_maps_to_the_thumb_center(int value, double expected) =>
        SliderMath.PositionFromValue(value, Width, Inset).Should().BeApproximately(expected, 1e-9);

    [Fact]
    public void Value_without_travel_centers_the_thumb() => SliderMath.PositionFromValue(40, 10, 9).Should().Be(5);

    [Fact]
    public void Value_and_position_round_trip_for_every_value()
    {
        for (int v = 0; v <= 100; v++)
            SliderMath.ValueFromPosition(SliderMath.PositionFromValue(v, Width, Inset), Width, Inset).Should().Be(v);
    }

    [Theory]
    [InlineData(50, 2, 52)]
    [InlineData(99, 2, 100)]
    [InlineData(1, -2, 0)]
    [InlineData(100, 10, 100)]
    [InlineData(0, -10, 0)]
    public void Step_clamps(int value, int delta, int expected) => SliderMath.Step(value, delta).Should().Be(expected);
}

public class AudioOutputListTests
{
    [Fact]
    public void Sort_orders_by_name_ignoring_case()
    {
        var sorted = AudioOutputList.Sort(
        [
            new AudioOutput("c", "Realtek HDMI", false),
            new AudioOutput("a", "altavoces", true),
            new AudioOutput("b", "Auriculares", false),
        ]);
        sorted.Select(o => o.Name).Should().Equal("altavoces", "Auriculares", "Realtek HDMI");
    }

    [Fact]
    public void Sort_breaks_name_ties_by_id()
    {
        var sorted = AudioOutputList.Sort([new AudioOutput("z", "Speakers", false), new AudioOutput("m", "Speakers", true)]);
        sorted.Select(o => o.Id).Should().Equal("m", "z");
    }

    [Fact]
    public void Sort_keeps_the_default_flag_and_handles_empty()
    {
        AudioOutputList.Sort([]).Should().BeEmpty();
        AudioOutputList.Sort([new AudioOutput("a", "X", true)]).Single().IsDefault.Should().BeTrue();
    }

    [Fact]
    public void Outputs_with_equal_fields_are_equal() =>
        new AudioOutput("a", "X", true).Should().Be(new AudioOutput("a", "X", true));
}
