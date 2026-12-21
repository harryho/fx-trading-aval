using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The session's period: one of the source's eight intervals, the shortest
/// by default, and changing it re-buckets the session's bars and announces
/// the change.
/// </summary>
public class SessionPeriodTests
{
    private static List<Bar> MinuteBars(int count)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + i * 0.0010d;
            bars.Add(new Bar(start.AddMinutes(i), open, open + 0.0005d, open - 0.0005d, open + 0.0002d, 0d));
        }

        return bars;
    }

    [Fact]
    public void The_period_is_one_of_the_eight_source_intervals()
    {
        Assert.Equal(8, Enum.GetValues<Interval>().Length);

        var session = new AnalysisSession(Symbol.GBPUSD);
        Assert.Contains(session.Period, Enum.GetValues<Interval>());
    }

    [Fact]
    public void The_shortest_interval_is_the_default()
    {
        var session = new AnalysisSession(Symbol.GBPUSD);

        Assert.Equal(Interval.MIN1, session.Period);
    }

    [Fact]
    public void Changing_the_period_re_buckets_the_bars()
    {
        AppConst.InitAppSettings();

        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(60));

        Assert.Equal(60, session.Bars.Count);

        session.SetPeriod(Interval.MIN15);

        Assert.Equal(4, session.Bars.Count);
        Assert.Equal(new DateTime(2010, 12, 27, 14, 40, 0), session.Bars[0].Time);
        Assert.Equal(new DateTime(2010, 12, 27, 14, 55, 0), session.Bars[1].Time);
        Assert.Equal(new DateTime(2010, 12, 27, 15, 10, 0), session.Bars[2].Time);
        Assert.Equal(new DateTime(2010, 12, 27, 15, 25, 0), session.Bars[3].Time);

        // The first bucket holds the first fifteen minute bars: its open is
        // the first bar's open, its high the highest of the fifteen, its low
        // the lowest and its close the last bar's close.
        Assert.Equal(1.1000d, session.Bars[0].Open, 8);
        Assert.Equal(1.1000d + 14 * 0.0010d + 0.0005d, session.Bars[0].High, 8);
        Assert.Equal(1.1000d - 0.0005d, session.Bars[0].Low, 8);
        Assert.Equal(1.1000d + 14 * 0.0010d + 0.0002d, session.Bars[0].Close, 8);
    }

    [Fact]
    public void The_period_change_is_announced()
    {
        AppConst.InitAppSettings();

        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(30));

        var announced = new List<Interval>();
        session.PeriodChanged += (_, interval) => announced.Add(interval);

        session.SetPeriod(Interval.MIN5);

        Assert.Equal(new[] { Interval.MIN5 }, announced);
        Assert.Equal(Interval.MIN5, session.Period);
    }
}
