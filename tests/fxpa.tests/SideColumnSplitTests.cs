using Fxpa.App;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

public class SideColumnSplitTests
{
    [Fact]
    public void The_column_and_its_handle_take_what_the_column_alone_took_before()
    {
        Assert.Equal(250, SideColumnSplit.OwnWidth);
        Assert.Equal(5, SideColumnSplit.HandleWidth);
        Assert.Equal(545, SideColumnSplit.LeastChartWidth);
        Assert.Equal(TraderWindow.SmallestWidth, SideColumnSplit.OwnWidth + SideColumnSplit.HandleWidth + (double)SideColumnSplit.LeastChartWidth);
        Assert.Equal(new[] { "Watchlist", "Indicators", "Properties" }, SideColumnSplit.Sections);
    }

    [Theory]
    [InlineData(800, 250)]
    [InlineData(801, 251)]
    [InlineData(1024, 474)]
    [InlineData(1920, 1370)]
    [InlineData(640, 250)]
    public void The_widest_the_column_can_be_leaves_the_chart_what_it_has_in_the_smallest_window(double window, int most)
        => Assert.Equal(most, SideColumnSplit.Most(window));

    [Fact]
    public void A_drag_moves_the_column_with_the_pointer_between_its_own_width_and_the_most()
    {
        var split = new SideColumnSplit();
        Assert.Equal(250, split.Shown(1024));

        Assert.Equal(350, split.DragTo(250, 100, 1024));
        Assert.Equal(310, split.DragTo(350, -40, 1024));
        Assert.Equal(250, split.DragTo(310, -400, 1024));
        Assert.Equal(474, split.DragTo(250, 5000, 1024));

        // The column moves by whole units.
        Assert.Equal(300, split.DragTo(250, 49.5, 1024));
        Assert.Equal(299, split.DragTo(250, 49.4, 1024));
    }

    [Fact]
    public void A_window_made_narrower_shows_what_it_has_room_for_and_the_width_comes_back()
    {
        var split = new SideColumnSplit();
        split.DragTo(250, 200, 1280);
        Assert.Equal(450, split.Shown(1280));
        Assert.Equal(274, split.Shown(824));
        Assert.Equal(250, split.Shown(800));
        Assert.Equal(450, split.Shown(1280));
        Assert.Equal(450, split.Wished);
    }

    [Fact]
    public void An_arrow_key_moves_the_column_fifteen_units_from_the_width_shown()
    {
        var split = new SideColumnSplit();
        Assert.Equal(265, split.Step(1, 1024));
        Assert.Equal(295, split.Step(2, 1024));
        Assert.Equal(280, split.Step(-1, 1024));
        Assert.Equal(250, split.Step(-5, 1024));

        // From a width the window cut short, a step starts at what is shown.
        split.DragTo(250, 200, 1280);
        Assert.Equal(274 - 15, split.Step(-1, 824));
    }

    [Fact]
    public void A_remembered_width_is_taken_and_never_under_the_columns_own_and_a_reset_is_its_own()
    {
        var split = new SideColumnSplit();
        split.Wish(400);
        Assert.Equal(400, split.Wished);
        Assert.Equal(400, split.Shown(1280));
        split.Wish(10);
        Assert.Equal(250, split.Wished);
        split.Wish(400);
        split.Reset();
        Assert.Equal(250, split.Wished);
    }

    [Fact]
    public void An_arrow_key_on_the_tabs_handle_is_a_row()
    {
        var rows = new OrderRowsSplit();
        const double room = 403 + (4 * 22);
        Assert.Equal(4, rows.Step(1, room, 22));
        Assert.Equal(6, rows.Step(2, room, 22));
        Assert.Equal(7, rows.Step(1, room, 22));
        Assert.Equal(7, rows.Step(1, room, 22));
        Assert.Equal(6, rows.Step(-1, room, 22));
        Assert.Equal(3, rows.Step(-9, room, 22));
    }
}
