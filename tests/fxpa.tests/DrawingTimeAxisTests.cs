using System;
using System.Collections.Generic;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The mapping a drawing's points ride through a period change: a bar
/// slot to a moment and back.
/// </summary>
public class DrawingTimeAxisTests
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    private static readonly DateTime Start = new(2010, 12, 27, 14, 40, 0);

    // Five one-minute bars with one hole: 14:40, 14:41, 14:42, 14:45, 14:46.
    private static List<Bar> BarsWithAGap()
    {
        var bars = new List<Bar>();
        foreach (int minute in new[] { 0, 1, 2, 5, 6 })
        {
            bars.Add(new Bar(Start.AddMinutes(minute), 1d, 1d, 1d, 1d, 0d));
        }

        return bars;
    }

    [Fact]
    public void A_slot_inside_a_bar_is_that_fraction_of_the_period_after_the_bars_time()
    {
        List<Bar> bars = BarsWithAGap();

        Assert.Equal(Start.AddMinutes(1), TimeAxis.TimeAt(bars, Minute, 1d));
        Assert.Equal(Start.AddMinutes(1).AddSeconds(15), TimeAxis.TimeAt(bars, Minute, 1.25d));

        // The slot after the hole starts at its own bar's time, not one
        // period after the bar before it.
        Assert.Equal(Start.AddMinutes(5).AddSeconds(30), TimeAxis.TimeAt(bars, Minute, 3.5d));
    }

    [Fact]
    public void Past_the_last_bar_time_runs_on_at_one_period_per_slot()
    {
        List<Bar> bars = BarsWithAGap();

        // The last bar is slot 4, at 14:46.
        Assert.Equal(Start.AddMinutes(9), TimeAxis.TimeAt(bars, Minute, 7d));
        Assert.Equal(7d, TimeAxis.SlotAt(bars, Minute, Start.AddMinutes(9)), 9);
        Assert.Equal(4.5d, TimeAxis.SlotAt(bars, Minute, Start.AddMinutes(6).AddSeconds(30)), 9);
    }

    [Fact]
    public void Before_the_first_bar_time_runs_back_at_one_period_per_slot()
    {
        List<Bar> bars = BarsWithAGap();

        Assert.Equal(Start.AddMinutes(-3), TimeAxis.TimeAt(bars, Minute, -3d));
        Assert.Equal(-3d, TimeAxis.SlotAt(bars, Minute, Start.AddMinutes(-3)), 9);
    }

    [Fact]
    public void A_moment_maps_back_to_the_slot_it_came_from()
    {
        List<Bar> bars = BarsWithAGap();

        foreach (double slot in new[] { -2.75d, 0d, 0.5d, 2.999d, 3d, 3.25d, 4d, 4.75d, 9.125d })
        {
            DateTime moment = TimeAxis.TimeAt(bars, Minute, slot);
            Assert.Equal(slot, TimeAxis.SlotAt(bars, Minute, moment), 6);
        }
    }

    [Fact]
    public void A_moment_in_a_gap_sits_at_the_trailing_edge_of_the_last_bar_before_it()
    {
        List<Bar> bars = BarsWithAGap();

        // 14:43:30 and 14:44:59 are in no bar's span: the bar at 14:42 is
        // the last one starting before them, and its trailing edge is 3.
        Assert.Equal(3d, TimeAxis.SlotAt(bars, Minute, Start.AddMinutes(3).AddSeconds(30)), 9);
        Assert.Equal(3d, TimeAxis.SlotAt(bars, Minute, Start.AddMinutes(4).AddSeconds(59)), 9);

        // A moment inside that bar's own span is not in the gap.
        Assert.Equal(2.5d, TimeAxis.SlotAt(bars, Minute, Start.AddMinutes(2).AddSeconds(30)), 9);
    }

    [Fact]
    public void A_moment_past_the_last_bars_span_is_the_end_rule_and_never_the_gap_rule()
    {
        List<Bar> bars = BarsWithAGap();

        // Ten minutes after the last bar is ten slots after it, not its
        // trailing edge.
        Assert.Equal(14d, TimeAxis.SlotAt(bars, Minute, Start.AddMinutes(16)), 9);
    }
}
