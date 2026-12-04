using System;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Ported contract tests for the chart data-scaling math. Source of truth:
/// fx-trading-dotnet tests/fxpa.tests/ChartScaleTests.cs at commit
/// 4e978927f7075e371a4cdc00186358b5e8e5efc2; every expected value below is
/// ported unchanged. The source drove the function through a ChartPane
/// subclass; the extracted ChartScale is called directly instead.
/// </summary>
public class ChartScaleTests
{
    private static (float Min, float Max) MinMaxFor(ValueSeries series, int? startIndex, int? endIndex)
    {
        float min = float.MaxValue;
        float max = float.MinValue;
        ChartScale.GetSingleSeriesMinMax(series, startIndex, endIndex, ref min, ref max);
        return (min, max);
    }

    private static ValueSeries Series(params float[] values)
        => new("test", values);

    [Fact]
    public void Adds_ten_percent_headroom_around_the_series_extremes()
    {
        var (min, max) = MinMaxFor(Series(10f, 11f, 12f, 13f, 14f), null, null);

        // difference = (14-10)/20 = 0.2; padding = 2 * 0.2
        Assert.Equal(9.6f, min, 3f);
        Assert.Equal(14.4f, max, 3f);
    }

    [Fact]
    public void Uses_the_full_range_ignoring_index_defaults()
    {
        var (min, max) = MinMaxFor(Series(10f, 20f), null, null);

        Assert.Equal(9.0f, min, 3f);
        Assert.Equal(21.0f, max, 3f);
    }

    [Fact]
    public void Flat_series_get_the_minimum_headroom_floor()
    {
        var (min, max) = MinMaxFor(Series(5f, 5f, 5f), null, null);

        // difference floor = 0.001001; padding = 2 * floor
        Assert.Equal(5f - 0.002002f, min, 6f);
        Assert.Equal(5f + 0.002002f, max, 6f);
    }

    [Fact]
    public void Nan_values_are_skipped()
    {
        var (min, max) = MinMaxFor(Series(10f, float.NaN, 14f), null, null);

        Assert.Equal(9.6f, min, 3f);
        Assert.Equal(14.4f, max, 3f);
    }

    [Fact]
    public void Explicit_range_limits_the_window()
    {
        // Window [2, 4) over {10, 11, 12, 13, 14} -> values {12, 13}
        var (min, max) = MinMaxFor(Series(10f, 11f, 12f, 13f, 14f), 2, 4);

        Assert.Equal(11.9f, min, 3f);
        Assert.Equal(13.1f, max, 3f);
    }
}
