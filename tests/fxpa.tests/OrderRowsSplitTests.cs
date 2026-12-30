using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// How many orders the tabs under the chart show: three at the least,
/// as many more as the trader drags to while the chart keeps its least
/// height, and the same number again when a window that was too small
/// for them has grown back.
/// </summary>
public class OrderRowsSplitTests
{
    private const double Row = 26;

    [Theory]
    [InlineData(363, 3)]
    [InlineData(403, 3)]
    [InlineData(428.9, 3)]
    [InlineData(429, 4)]
    [InlineData(523, 7)]
    [InlineData(763, 16)]
    public void The_chart_gives_the_whole_rows_it_has_over_its_least_height(double chartWithThreeRows, int most)
        => Assert.Equal(most, OrderRowsSplit.Most(chartWithThreeRows, Row));

    [Fact]
    public void The_charts_least_is_what_it_has_in_the_restored_window()
        => Assert.Equal(403, OrderRowsSplit.LeastChartHeight);

    [Fact]
    public void Three_rows_are_shown_until_the_handle_is_dragged_whatever_room_there_is()
    {
        var split = new OrderRowsSplit();
        Assert.Equal(3, OrderRowsSplit.LeastRows);
        Assert.Equal(3, split.Wished);
        Assert.Equal(3, split.Shown(363, Row));
        Assert.Equal(3, split.Shown(803, Row));
    }

    [Theory]
    [InlineData(3, 12.9, 3)]
    [InlineData(3, 13, 4)]
    [InlineData(3, 38.9, 4)]
    [InlineData(3, 39, 5)]
    [InlineData(5, -12.9, 5)]
    [InlineData(5, -13, 4)]
    [InlineData(5, -52, 3)]
    public void A_drag_moves_a_whole_row_once_the_pointer_is_half_a_row_on(int rowsAtPress, double pixelsUp, int rows)
    {
        var split = new OrderRowsSplit();
        Assert.Equal(rows, split.DragTo(rowsAtPress, pixelsUp, 803, Row));
        Assert.Equal(rows, split.Wished);
        Assert.Equal(rows, split.Shown(803, Row));
    }

    [Fact]
    public void A_drag_stops_at_the_most_the_chart_can_give_and_at_three()
    {
        var split = new OrderRowsSplit();
        Assert.Equal(7, split.DragTo(3, 5000, 523, Row));
        Assert.Equal(7, split.Wished);
        Assert.Equal(3, split.DragTo(7, -5000, 523, Row));
        Assert.Equal(3, split.Wished);

        // Where the chart is at its least already, nothing is given.
        Assert.Equal(3, split.DragTo(3, 5000, 403, Row));
        Assert.Equal(3, split.DragTo(3, 5000, 363, Row));
    }

    [Fact]
    public void The_rows_dragged_to_are_kept_through_a_window_too_small_for_them()
    {
        var split = new OrderRowsSplit();
        split.DragTo(3, 4 * Row, 523, Row);

        Assert.Equal(3, split.Shown(403, Row));
        Assert.Equal(5, split.Shown(463, Row));
        Assert.Equal(7, split.Shown(523, Row));
        Assert.Equal(7, split.Shown(1163, Row));
        Assert.Equal(7, split.Wished);
    }

    [Fact]
    public void A_drag_in_a_window_that_shows_fewer_starts_from_the_rows_it_shows()
    {
        var split = new OrderRowsSplit();
        split.DragTo(3, 4 * Row, 523, Row);
        Assert.Equal(5, split.Shown(463, Row));

        Assert.Equal(4, split.DragTo(5, -Row, 463, Row));
        Assert.Equal(4, split.Shown(523, Row));
    }

    [Fact]
    public void A_reset_shows_three_again()
    {
        var split = new OrderRowsSplit();
        split.DragTo(3, 4 * Row, 523, Row);
        split.Reset();
        Assert.Equal(3, split.Wished);
        Assert.Equal(3, split.Shown(523, Row));
    }
}
