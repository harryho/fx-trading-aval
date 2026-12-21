using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The session's indicator set: an indicator is computed before it joins,
/// the joining and the leaving are announced, and a removed indicator
/// leaves no series behind.
/// </summary>
public class SessionIndicatorSetTests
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

    private static AnalysisSession Session()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(120));
        return session;
    }

    [Fact]
    public void An_indicator_is_computed_before_it_joins_the_session()
    {
        AnalysisSession session = Session();

        var ema = new EMA();
        SessionIndicator indicator = session.AddIndicator(ema);

        Assert.Single(session.Indicators);
        Assert.NotNull(ema.Results);
        Assert.Single(ema.Results!.ResultSets);
        Assert.NotEmpty(ema.Results.ResultSets[0].Values);

        // The indicator joined with its values already produced.
        Assert.Single(indicator.Outputs);
        Assert.NotEmpty(indicator.Outputs[0].Values);
    }

    [Fact]
    public void The_added_announcement_is_raised()
    {
        AnalysisSession session = Session();

        var announced = new List<SessionIndicator>();
        session.IndicatorAdded += (_, indicator) => announced.Add(indicator);

        session.AddIndicator(new EMA());

        Assert.Single(announced);
        Assert.Same(session.Indicators[0], announced[0]);
    }

    [Fact]
    public void The_removed_announcement_is_raised()
    {
        AnalysisSession session = Session();

        var announced = new List<SessionIndicator>();
        session.IndicatorRemoved += (_, indicator) => announced.Add(indicator);

        SessionIndicator indicator = session.AddIndicator(new EMA());
        Assert.True(session.RemoveIndicator(indicator));

        Assert.Single(announced);
        Assert.Same(indicator, announced[0]);
        Assert.Empty(session.Indicators);
    }

    [Fact]
    public void The_removal_leaves_no_series_and_no_pane()
    {
        AnalysisSession session = Session();

        SessionIndicator indicator = session.AddIndicator(new EMA());
        Assert.Single(session.Indicators);
        Assert.Single(session.Series);
        Assert.Single(session.Panes);
        Assert.Single(indicator.Outputs);

        Assert.True(session.RemoveIndicator(indicator));

        Assert.Empty(session.Indicators);
        Assert.Empty(session.Series);
        Assert.Empty(session.Panes);
    }
}
