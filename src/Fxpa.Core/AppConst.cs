namespace Fxpa.Core;

public class AppConst
{
    public static Dictionary<Interval, TimeSpan> AppTimeSpans = new Dictionary<Interval, TimeSpan>();

    public static void InitAppSettings()
    {
        AppTimeSpans.Add(Interval.MIN1, TimeSpan.FromMinutes(1));
        AppTimeSpans.Add(Interval.MIN3, TimeSpan.FromMinutes(3));
        AppTimeSpans.Add(Interval.MIN5, TimeSpan.FromMinutes(5));
        AppTimeSpans.Add(Interval.MIN15, TimeSpan.FromMinutes(15));
        AppTimeSpans.Add(Interval.MIN30, TimeSpan.FromMinutes(30));
        AppTimeSpans.Add(Interval.MIN60, TimeSpan.FromMinutes(60));
        AppTimeSpans.Add(Interval.MIN120, TimeSpan.FromMinutes(120));
        AppTimeSpans.Add(Interval.DAY1, TimeSpan.FromDays(1));
    }
}
