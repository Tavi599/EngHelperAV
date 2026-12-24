using EngHelper.Core;

namespace EngHelper.Core.Tests;

public class PlacementTests
{
    private static readonly ScreenRect Screen = new(0, 0, 1000, 800);

    [Fact]
    public void Prefers_the_space_below() =>
        Assert.Equal((100, 158), Placement.Near(new(100, 100, 300, 50), 400, 200, Screen));

    [Fact]
    public void Goes_above_at_the_bottom_of_the_screen() =>
        Assert.Equal((100, 492), Placement.Near(new(100, 700, 300, 50), 400, 200, Screen));

    [Fact]
    public void Goes_beside_a_tall_selection() =>
        Assert.Equal((408, 50), Placement.Near(new(100, 50, 300, 700), 400, 200, Screen));

    [Fact]
    public void Stays_on_the_screen_at_the_right_edge() =>
        Assert.Equal((600, 158), Placement.Near(new(900, 100, 90, 50), 400, 200, Screen));

    [Fact]
    public void Works_on_a_monitor_to_the_left() =>
        Assert.Equal((-900, 158), Placement.Near(new(-900, 100, 90, 50), 400, 200, new(-1000, 0, 1000, 800)));

    [Fact]
    public void Covers_the_text_only_when_there_is_no_other_place() =>
        Assert.Equal((0, 600), Placement.Near(new(0, 0, 1000, 800), 400, 200, Screen));
}
