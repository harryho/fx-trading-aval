namespace Fxpa.Core;

public enum Interval
{
    MIN1,
    MIN3,
    MIN5,
    MIN15,
    MIN30,
    MIN60,
    MIN120,
    DAY1,
}

public static class Intervals
{
    /// <summary>
    /// The period as a trader writes it: M for minutes, H for hours, D for
    /// days.
    /// </summary>
    public static string Label(Interval interval) => interval switch
    {
        Interval.MIN1 => "M1",
        Interval.MIN3 => "M3",
        Interval.MIN5 => "M5",
        Interval.MIN15 => "M15",
        Interval.MIN30 => "M30",
        Interval.MIN60 => "H1",
        Interval.MIN120 => "H2",
        Interval.DAY1 => "D1",
        _ => interval.ToString(),
    };
}
