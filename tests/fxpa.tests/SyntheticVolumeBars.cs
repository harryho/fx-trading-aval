using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace fxpa.tests;

/// <summary>
/// The synthetic volume-bearing bar set: new test data, marked as such.
/// The bundled offline format carries no volume, so the volume path can
/// only be witnessed against bars that carry some. The volumes are
/// strictly positive and vary, so the set has a positive maximum and the
/// scale has something to divide by.
/// </summary>
public static class SyntheticVolumeBars
{
    public const int Count = 60;
    public const double MaxVolume = 500d;

    public static List<Bar> Bars()
    {
        var bars = new List<Bar>(Count);
        var start = new DateTime(2010, 12, 27, 14, 40, 0);

        for (int i = 0; i < Count; i++)
        {
            double open = 1.1000d + (i % 10) * 0.0010d;
            double close = open + (i % 2 == 0 ? 0.0004d : -0.0004d);
            double high = Math.Max(open, close) + 0.0010d;
            double low = Math.Min(open, close) - 0.0010d;
            double volume = 100d * (1 + (i % 5));

            bars.Add(new Bar(start.AddMinutes(i), open, high, low, close, volume));
        }

        return bars;
    }
}
