using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace Fxpa.Core.Drawings;

/// <summary>
/// The mapping between a bar slot and a moment. A slot stands for the span
/// from its bar's time to one period later, and past either end of the
/// bars time runs on at one period per slot. A drawing keeps moments, so
/// this mapping is what puts it back on its candles when the period
/// changes. The bars must not be empty.
/// </summary>
public static class TimeAxis
{
    public static DateTime TimeAt(IReadOnlyList<Bar> bars, TimeSpan period, double slot)
    {
        int last = bars.Count - 1;
        int index = slot < 0d ? 0 : slot >= last ? last : (int)Math.Floor(slot);
        return bars[index].Time.AddTicks((long)Math.Round((slot - index) * period.Ticks));
    }

    public static double SlotAt(IReadOnlyList<Bar> bars, TimeSpan period, DateTime time)
    {
        int last = bars.Count - 1;
        if (time < bars[0].Time)
        {
            return Periods(bars[0].Time, time, period);
        }

        if (time >= bars[last].Time)
        {
            return last + Periods(bars[last].Time, time, period);
        }

        int index = LastStartingAtOrBefore(bars, time);

        // A moment in no bar's span is in a gap: it sits at the trailing
        // edge of the last bar that starts before it.
        return index + Math.Min(Periods(bars[index].Time, time, period), 1d);
    }

    private static double Periods(DateTime from, DateTime to, TimeSpan period)
        => (to - from).Ticks / (double)period.Ticks;

    private static int LastStartingAtOrBefore(IReadOnlyList<Bar> bars, DateTime time)
    {
        int low = 0;
        int high = bars.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (bars[middle].Time <= time)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}
