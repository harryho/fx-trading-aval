using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// A list's window onto rows of one height: how much of a height whole
/// rows fill, and where a scroll comes to rest.
/// </summary>
public class RowWindowTests
{
    [Theory]
    [InlineData(55, 22, 44)]
    [InlineData(44, 22, 44)]
    [InlineData(43.9, 22, 22)]
    [InlineData(120, 25, 100)]
    [InlineData(125, 25, 125)]
    public void A_height_keeps_the_whole_rows_it_has_room_for(double height, double row, double whole)
    {
        Assert.Equal(whole, RowWindow.Whole(height, row), 6);
    }

    [Fact]
    public void Rows_a_hair_short_of_their_sum_are_still_all_shown()
    {
        // Three rows of 21.6 add up to 64.8 only to the last binary place.
        Assert.Equal(64.8, RowWindow.Whole(21.6 + 21.6 + 21.6, 21.6), 6);
        Assert.Equal(64.8, RowWindow.Whole(64.8 - 0.0001, 21.6), 3);
        Assert.Equal(43.2, RowWindow.Whole(64.8 - 0.5, 21.6), 6);
    }

    [Theory]
    [InlineData(12, 22)]
    [InlineData(50, 0)]
    [InlineData(double.PositiveInfinity, 22)]
    public void A_height_with_no_room_for_a_row_or_no_row_to_measure_is_left_as_it_is(double height, double row)
    {
        Assert.Equal(height, RowWindow.Whole(height, row));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 0)]
    [InlineData(12, 22)]
    [InlineData(31, 22)]
    [InlineData(34, 44)]
    [InlineData(70, 66)]
    public void A_scroll_comes_to_rest_on_the_nearest_rows_top(double asked, double rest)
    {
        Assert.Equal(rest, RowWindow.Rest(asked, 22, last: 220));
    }

    [Fact]
    public void A_scroll_rests_no_further_than_the_last_row_top_and_no_earlier_than_the_first()
    {
        Assert.Equal(44, RowWindow.Rest(60, 22, last: 44));
        Assert.Equal(0, RowWindow.Rest(-30, 22, last: 44));
        Assert.Equal(0, RowWindow.Rest(30, 22, last: -5));
        Assert.Equal(37, RowWindow.Rest(37, 0, last: 44));
    }

    [Fact]
    public void A_step_is_so_many_rows_from_the_row_nearest_where_the_rows_stand()
    {
        Assert.Equal(44, RowWindow.Step(22, 22, 1, last: 220));
        Assert.Equal(0, RowWindow.Step(22, 22, -1, last: 220));
        Assert.Equal(44, RowWindow.Step(30, 22, 1, last: 220));
        Assert.Equal(220, RowWindow.Step(210, 22, 3, last: 220));
        Assert.Equal(0, RowWindow.Step(10, 22, -2, last: 220));
    }
}
