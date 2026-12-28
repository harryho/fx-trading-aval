using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// A drawing keeps its place in time across a period change: each point
/// is kept as a moment and a price, and placed from them under the period
/// in force. The bars are the first hour of the bundled one-minute
/// history, holes and all.
/// </summary>
public class DrawingPeriodTests
{
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    private static AnalysisSession Session()
        => DrawingFixture.Session(DrawingFixture.BundledBars().GetRange(0, 60));

    /// <summary>
    /// The slot of a moment worked out the long way: the bar whose span
    /// holds it, and the fraction of the span it has run.
    /// </summary>
    private static double SlotInItsBar(IReadOnlyList<Bar> bars, TimeSpan period, DateTime moment)
    {
        for (int i = 0; i < bars.Count; i++)
        {
            if (moment >= bars[i].Time && moment < bars[i].Time + period)
            {
                return i + (moment - bars[i].Time).Ticks / (double)period.Ticks;
            }
        }

        throw new InvalidOperationException("the moment is in no bar's span");
    }

    [Fact]
    public void A_coarser_period_puts_each_point_in_the_bar_that_holds_its_moment_and_the_way_back_is_exact()
    {
        AnalysisSession session = Session();
        Drawing segment = DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            DrawingFixture.Pixel(10f, 1.30f),
            DrawingFixture.Pixel(20.5f, 1.15f));

        DrawingAnchor[] kept = { segment.Anchors[0], segment.Anchors[1] };
        Assert.Equal(session.Bars[10].Time, kept[0].Time);
        Assert.Equal(session.Bars[20].Time.AddSeconds(30), kept[1].Time);
        IReadOnlyList<Pt> before = session.Drawings.Placements()[0].Points;

        session.SetPeriod(Interval.MIN5);

        IReadOnlyList<Pt> coarse = session.Drawings.Placements()[0].Points;
        for (int i = 0; i < 2; i++)
        {
            double slot = SlotInItsBar(session.Bars, FiveMinutes, kept[i].Time);
            Assert.Equal(slot * 8d, coarse[i].X, 3);
            Assert.Equal(before[i].Y, coarse[i].Y);
        }

        // The points moved: fewer, wider bars lie under the same moments.
        Assert.True(coarse[0].X < before[0].X);

        // Nothing the session keeps was touched.
        Assert.Equal(kept, new[] { segment.Anchors[0], segment.Anchors[1] });

        session.SetPeriod(Interval.MIN1);

        IReadOnlyList<Pt> after = session.Drawings.Placements()[0].Points;
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(before[i].X, after[i].X);
            Assert.Equal(before[i].Y, after[i].Y);
        }
    }

    [Fact]
    public void A_point_past_the_last_bar_stays_past_it_by_the_same_time()
    {
        AnalysisSession session = Session();
        int last = session.Bars.Count - 1;
        DateTime lastTime = session.Bars[last].Time;

        // Three slots past the last bar, in the empty plot to its right.
        Drawing line = DrawingFixture.Build(
            session, DrawingKind.VerticalLine, DrawingFixture.Pixel(last + 3f, 1.20f));
        Assert.Equal(lastTime.AddMinutes(3), line.Anchors[0].Time);
        float before = session.Drawings.Placements()[0].Points[0].X;

        session.SetPeriod(Interval.MIN5);

        int coarseLast = session.Bars.Count - 1;
        double periodsPast = (line.Anchors[0].Time - session.Bars[coarseLast].Time).Ticks / (double)FiveMinutes.Ticks;
        Assert.True(periodsPast > 0d);
        Assert.Equal((coarseLast + periodsPast) * 8d, session.Drawings.Placements()[0].Points[0].X, 3);

        session.SetPeriod(Interval.MIN1);
        Assert.Equal(before, session.Drawings.Placements()[0].Points[0].X);
    }

    [Fact]
    public void A_point_whose_moment_falls_in_a_gap_sits_at_the_trailing_edge_and_returns_exactly()
    {
        AnalysisSession session = Session();
        IReadOnlyList<Bar> minutes = session.Bars;

        // The first hole in the one-minute bars: a minute with no bar.
        int holeAfter = -1;
        for (int i = 0; i + 1 < minutes.Count && holeAfter < 0; i++)
        {
            if (minutes[i + 1].Time - minutes[i].Time > TimeSpan.FromMinutes(1)
                && minutes[i].Time.Minute % 5 < 3)
            {
                holeAfter = i;
            }
        }

        Assert.True(holeAfter > 0, "the bundled hour has no hole to test with");
        DateTime inTheHole = minutes[holeAfter].Time.AddSeconds(90);
        Assert.True(inTheHole < minutes[holeAfter + 1].Time);

        // The point is placed under the five-minute period, whose bar
        // spans the hole.
        session.SetPeriod(Interval.MIN5);
        double slot = SlotInItsBar(session.Bars, FiveMinutes, inTheHole);
        Drawing line = DrawingFixture.Build(
            session, DrawingKind.VerticalLine, DrawingFixture.Pixel((float)slot, 1.20f));
        DateTime kept = line.Anchors[0].Time;
        Assert.True(Math.Abs((kept - inTheHole).TotalSeconds) < 1d);
        float before = session.Drawings.Placements()[0].Points[0].X;

        session.SetPeriod(Interval.MIN1);

        // No one-minute bar holds the moment: the point sits at the
        // trailing edge of the last bar that starts before it.
        Assert.Equal((holeAfter + 1) * 8f, session.Drawings.Placements()[0].Points[0].X);
        Assert.Equal(kept, line.Anchors[0].Time);

        session.SetPeriod(Interval.MIN5);
        Assert.Equal(before, session.Drawings.Placements()[0].Points[0].X);
    }

    [Fact]
    public void A_session_with_no_bars_arms_no_tool_and_takes_no_drawing()
    {
        AnalysisSession session = DrawingFixture.Session(Array.Empty<Bar>());

        Assert.False(session.Drawings.Arm(DrawingKind.Segment));

        Assert.Null(session.Drawings.ArmedTool);
        Assert.Equal(DrawingSet.NoBarsRefusal, session.Drawings.ArmRefusal);
        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(DrawingFixture.Pixel(10f, 1.2f), 1));
        Assert.Equal(0, session.Drawings.Count);
        Assert.Empty(session.Drawings.Placements());

        // Bars arrive, the tool arms and the refusal is gone.
        session.LoadBars(DrawingFixture.MinuteBars(120));
        Assert.True(session.Drawings.Arm(DrawingKind.Segment));
        Assert.Null(session.Drawings.ArmRefusal);
    }
}
