using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using TicTacTec.TA.Library;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The property surface: the indicator's numeric parameters, the
/// moving-average type where it carries one and one colour per output
/// result set - and nothing else. The source's inert Enabled control is
/// not offered, and a newly added indicator's colour is the rewrite's
/// identity-derived one rather than the source's white smoke.
/// </summary>
public class SessionPropertyTests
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

    private static IndicatorProperty Property(SessionIndicator indicator, string label)
        => indicator.Properties.Single(p => p.Label == label);

    [Fact]
    public void The_numeric_parameters_are_offered()
    {
        AnalysisSession session = Session();

        SessionIndicator sma = session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("Sma")));
        SessionIndicator bbands = session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("Bbands")));

        Assert.Single(sma.Properties, p => p.Kind == IndicatorPropertyKind.Number);
        Assert.Equal(3, bbands.Properties.Count(p => p.Kind == IndicatorPropertyKind.Number));

        // A parameter is labelled by the name the library gives it.
        Assert.Equal("optInTimePeriod", Property(sma, "optInTimePeriod").Label);
        Assert.Equal(14, Property(sma, "optInTimePeriod").Value);
    }

    [Fact]
    public void The_moving_average_type_is_offered_where_the_indicator_carries_one()
    {
        AnalysisSession session = Session();

        SessionIndicator movingAverage = session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
        SessionIndicator sma = session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("Sma")));

        Assert.Single(movingAverage.Properties, p => p.Kind == IndicatorPropertyKind.MovingAverageType);
        Assert.DoesNotContain(sma.Properties, p => p.Kind == IndicatorPropertyKind.MovingAverageType);

        Assert.Equal("optInMAType", Property(movingAverage, "optInMAType").Label);
        Assert.Equal(Core.MAType.Sma, Property(movingAverage, "optInMAType").Value);
    }

    [Fact]
    public void One_colour_is_offered_per_result_set()
    {
        AnalysisSession session = Session();

        SessionIndicator macd = session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("Macd")));
        SessionIndicator ema = session.AddIndicator(EnhancedIndicators.Create("EMA"));

        Assert.Equal(3, macd.Outputs.Count);
        Assert.Equal(3, macd.Properties.Count(p => p.Kind == IndicatorPropertyKind.Colour));
        Assert.Single(ema.Outputs);
        Assert.Equal(1, ema.Properties.Count(p => p.Kind == IndicatorPropertyKind.Colour));

        Assert.Equal("outMACD", Property(macd, "outMACD").Label);
    }

    [Fact]
    public void Nothing_else_is_offered_and_no_enabled_control_is()
    {
        AnalysisSession session = Session();

        SessionIndicator ema = session.AddIndicator(EnhancedIndicators.Create("EMA"));
        SessionIndicator movingAverage = session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));

        foreach (SessionIndicator indicator in new[] { ema, movingAverage })
        {
            Assert.DoesNotContain(indicator.Properties, p => p.Label == "Enabled");
            Assert.All(indicator.Properties, p =>
                Assert.True(p.Kind == IndicatorPropertyKind.Number
                            || p.Kind == IndicatorPropertyKind.MovingAverageType
                            || p.Kind == IndicatorPropertyKind.Colour));
        }
    }

    [Fact]
    public void A_period_edit_changes_the_values_and_a_colour_edit_does_not()
    {
        AnalysisSession session = Session();

        SessionIndicator movingAverage = session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));

        double[] before = movingAverage.Outputs[0].Values.ToArray();
        movingAverage.Apply(Property(movingAverage, "optInTimePeriod"), 20);
        double[] after = movingAverage.Outputs[0].Values.ToArray();

        Assert.False(before.SequenceEqual(after));

        movingAverage.Apply(Property(movingAverage, "outReal"), "#123456");

        Assert.Equal("#123456", movingAverage.Outputs[0].Colour);
        Assert.True(after.SequenceEqual(movingAverage.Outputs[0].Values));
    }

    [Fact]
    public void The_default_colour_is_the_one_derived_from_the_indicators_name()
    {
        AnalysisSession session = Session();

        SessionIndicator ema = session.AddIndicator(EnhancedIndicators.Create("EMA"));

        IndicatorOutput output = ema.Outputs[0];

        Assert.Equal(OverlayColours.For(ema.Name), output.Colour);

        // The source paints a newly added indicator white smoke; the
        // rewrite's default is derived from the indicator's name.
        Assert.NotEqual("#F5F5F5", output.Colour);
    }
}
