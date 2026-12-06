using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

public class StartAnchorTests
{
    [Fact]
    public void Bottom_bar_anchors_at_top_edge_of_surface()
    {
        // Barra de 48 abajo en 1080: superficie y 1032..1080; botón 40 centrado: y 1036..1076.
        StartAnchor.Compute(new PixelRect(8, 1036, 40, 40), BarEdge.Bottom, 48, 1.0).Should().Be((28, 1032));
    }

    [Fact]
    public void Top_bar_anchors_at_bottom_edge_of_surface()
    {
        StartAnchor.Compute(new PixelRect(8, 4, 40, 40), BarEdge.Top, 48, 1.0).Should().Be((28, 48));
    }

    [Fact]
    public void Scale_1_5_uses_physical_height()
    {
        // Alto 48 * 1.5 = 72 físicos; botón 60x60 en y 1008..1068 (centro 1038): borde = 1038 - 36 = 1002.
        StartAnchor.Compute(new PixelRect(12, 1008, 60, 60), BarEdge.Bottom, 48, 1.5).Should().Be((42, 1002));
    }

    [Fact]
    public void Odd_rect_rounds_to_integers()
    {
        // centro X = 10 + 7/2 = 13.5 -> 14; centro Y = 100 + 5/2 = 102.5; half = 15 * 1.25 / 2 = 9.375 -> 93.125 -> 93.
        StartAnchor.Compute(new PixelRect(10, 100, 7, 5), BarEdge.Bottom, 15, 1.25).Should().Be((14, 93));
    }
}
