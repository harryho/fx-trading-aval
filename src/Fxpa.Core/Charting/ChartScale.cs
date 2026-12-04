using System;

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
}
