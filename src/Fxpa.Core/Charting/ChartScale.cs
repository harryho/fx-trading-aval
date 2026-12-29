using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace Fxpa.Core.Charting;

public static class ChartScale
{
    /// <summary>
    /// Widens the caller's min/max with a series' extremes plus headroom:
    /// 5% of the range on each side (padding applied twice), with a floor
    /// that keeps flat series from collapsing to a zero-height window.
    /// Does not consider series visibility, as in the source.
    /// </summary>
    public static void GetSingleSeriesMinMax(ValueSeries series, int? startIndex, int? endIndex,
        ref float min, ref float max)
    {
        int actualStartIndex = 0;
        int actualEndIndex = series.MaximumIndex;
        if (startIndex.HasValue)
        {
            actualStartIndex = startIndex.Value;
        }

        if (endIndex.HasValue)
        {
            actualEndIndex = endIndex.Value;
        }

        min = Math.Min(min, series.GetTotalMinimum(actualStartIndex, actualEndIndex));
        max = Math.Max(max, series.GetTotalMaximum(actualStartIndex, actualEndIndex));

        if (min < float.MaxValue && float.IsNaN(min) == false
            && max > float.MinValue && float.IsNaN(max) == false)
        {
            float differencePart = Math.Abs(max - min) / 20f;

            if (differencePart < 0.001)
            {
                differencePart = 0.001001f;
            }

            max += differencePart * 2f;
            min -= differencePart * 2f;
        }
    }

    /// <summary>
    /// The price range a run of bars is drawn in: their highs, then their
    /// lows, each through the series rule above, so the headroom is taken
    /// twice - as the price pane's display limit takes it, which is this
    /// rule over every bar. The end index is exclusive, as the source's
    /// is. The answer is whether the run held a bar at all.
    /// </summary>
    public static bool TryPriceRange(
        IReadOnlyList<Bar> bars, int startIndex, int endIndex, out float min, out float max)
    {
        int start = Math.Max(0, startIndex);
        int count = Math.Max(0, Math.Min(bars.Count, endIndex) - start);
        var highs = new float[count];
        var lows = new float[count];
        for (int i = 0; i < count; i++)
        {
            highs[i] = (float)bars[start + i].High;
            lows[i] = (float)bars[start + i].Low;
        }

        min = float.MaxValue;
        max = float.MinValue;
        GetSingleSeriesMinMax(new ValueSeries("high", highs), null, null, ref min, ref max);
        GetSingleSeriesMinMax(new ValueSeries("low", lows), null, null, ref min, ref max);
        return min < float.MaxValue && max > float.MinValue;
    }
}
