using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace Fxpa.Core.Session;

/// <summary>
/// Re-buckets a bar series into the session's period. A bucket closes when
/// the bar's time has moved a full interval past the bucket's start, the
/// closed bucket carries the bucket's own start as its time, and the next
/// bucket starts at the current interval time. This rule is the rewrite's
/// own: the source buckets inside its cache, labels a closed bar with the
/// latest interval time and advances with the bar's own time, so the two
/// disagree about the label of a bucket that spans a gap in the series.
/// </summary>
public static class IntervalBucketer
{
    public static IReadOnlyList<Bar> Bucket(IReadOnlyList<Bar> bars, Interval interval)
    {
        if (bars.Count == 0)
        {
            return Array.Empty<Bar>();
        }

        TimeSpan span = AppConst.AppTimeSpans[interval];
        var bucketed = new List<Bar>();
        DateTime lastTime = bars[0].Time;
        double open = bars[0].Open;
        double high = bars[0].High;
        double low = bars[0].Low;
        double close = bars[0].Close;

        for (int i = 1; i < bars.Count; i++)
        {
            Bar bar = bars[i];
            if (bar.Time - lastTime < span)
            {
                high = Math.Max(high, bar.High);
                low = Math.Min(low, bar.Low);
                close = bar.Close;
                continue;
            }

            bucketed.Add(new Bar(lastTime, open, high, low, close, 0d));
            lastTime = AppUtil.GetCurrentIntervalTime(lastTime, bar.Time, interval);
            open = bar.Open;
            high = bar.High;
            low = bar.Low;
            close = bar.Close;
        }

        bucketed.Add(new Bar(lastTime, open, high, low, close, 0d));
        return bucketed;
    }
}
