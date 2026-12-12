using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the crosshair: the per-symbol format table, the
/// readout's content under the pointer, the index fallback, the legacy
/// indicator values' absence, and the visibility toggle.
/// </summary>
public class ChartCrosshairTests
{
    private static ChartViewState State()
        => new()
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 597f, 435f),
            DisplayLimit = new RectF(0f, 0f, 800f, 100f),
        };

    private static List<Bar> Slice()
    {
        var bars = new List<Bar>();
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        for (int i = 0; i < 100; i++)
        {
            bars.Add(new Bar(start.AddMinutes(i), 1.1d, 1.2d, 1.0d, 1.1d, 0d));
        }

        return bars;
    }

    private static IReadOnlyList<DateTime> Times(List<Bar> bars)
    {
        var times = new List<DateTime>(bars.Count);
        foreach (Bar bar in bars)
        {
            times.Add(bar.Time);
        }

        return times;
    }

    [Fact]
    public void The_price_format_follows_the_symbol()
    {
        Assert.Equal("0.00000; -0.00000", AppConst.PriceFormatFor(Symbol.GBPUSD));
        Assert.Equal("0.00; -0.00", AppConst.PriceFormatFor(Symbol.GOLD));
        Assert.Equal("0.000; -0.000", AppConst.PriceFormatFor(Symbol.EURJPY));
        Assert.Equal("0.000; -0.000", AppConst.PriceFormatFor(Symbol.GBPJPY));
        Assert.Equal("0.0000; -0.0000", AppConst.PriceFormatFor(Symbol.USDJPY));
        Assert.Equal("0.0000; -0.0000", AppConst.PriceFormatFor(Symbol.AUDJPY));

        Assert.Equal("0.0000; -0.0000", AppConst.MessageFormatFor(Symbol.GBPUSD));
        Assert.Equal("0.00000; -0.00000", AppConst.MessageFormatFor(Symbol.EURJPY));

        Assert.Equal(Symbol.EURJPY, AppConst.ParseSymbol("EURJPY"));
        Assert.Equal(Symbol.UNKNOWN, AppConst.ParseSymbol("nope"));
    }

    [Fact]
    public void The_readout_carries_the_price_and_the_time_under_the_pointer()
    {
        ChartViewState state = State();
        List<Bar> slice = Slice();

        // Pointer at pixel (100, 222.5): drawing x 57 puts the bar index at
        // 7 and drawing y 50 is the price under the pointer.
        CrosshairReadout readout = CrosshairRules.ReadoutAt(
            state, new Pt(100f, 222.5f), slice, Symbol.GBPUSD, Times(slice));

        Assert.Equal(7, readout.BarIndex);
        Assert.Equal("27/12/2010 14:47", readout.TimeText);
        Assert.Equal(50d.ToString("0.00000; -0.00000", CultureInfo.InvariantCulture), readout.PriceText);
        Assert.StartsWith("27/12/2010 14:47", readout.MessageText);
    }

    [Fact]
    public void The_readout_falls_back_to_the_bar_index_without_a_time_series()
    {
        ChartViewState state = State();
        List<Bar> slice = Slice();

        CrosshairReadout readout = CrosshairRules.ReadoutAt(
            state, new Pt(100f, 222.5f), slice, Symbol.GBPUSD, barTimes: null);

        Assert.Equal(7, readout.BarIndex);
        Assert.Equal("7", readout.TimeText);
        Assert.StartsWith("7", readout.MessageText);
    }

    [Fact]
    public void The_message_carries_the_ohlc_and_no_legacy_indicator_values()
    {
        ChartViewState state = State();
        List<Bar> slice = Slice();

        CrosshairReadout readout = CrosshairRules.ReadoutAt(
            state, new Pt(100f, 222.5f), slice, Symbol.GBPUSD, Times(slice));

        Assert.Contains(" O 1.1000", readout.MessageText);
        Assert.Contains(" C 1.1000", readout.MessageText);
        Assert.Contains(" L 1.0000", readout.MessageText);
        Assert.Contains(" H 1.2000", readout.MessageText);
        Assert.DoesNotContain("SAR", readout.MessageText);
        Assert.DoesNotContain("RSI", readout.MessageText);
        Assert.DoesNotContain("CCI", readout.MessageText);
        Assert.DoesNotContain("LWR", readout.MessageText);
        Assert.DoesNotContain("WR", readout.MessageText);
    }

    [Fact]
    public void The_crosshair_starts_hidden_and_toggles()
    {
        ChartViewState state = State();
        Assert.False(state.CrosshairVisible);

        state.ToggleCrosshair();
        Assert.True(state.CrosshairVisible);

        state.ToggleCrosshair();
        Assert.False(state.CrosshairVisible);
    }
}
