namespace Fxpa.Core;

public class AppUtil
{
    public static DateTime GetLatestIntervalTime(DateTime lastTime, DateTime newTime, Interval interval)
    {
        if (newTime.Subtract(lastTime) < AppConst.AppTimeSpans[interval].Add(AppConst.AppTimeSpans[interval])
            && newTime.Subtract(lastTime) >= AppConst.AppTimeSpans[interval])
        {
            return lastTime;
        }
        else
        {
            while (newTime.Subtract(lastTime) < AppConst.AppTimeSpans[interval].Add(AppConst.AppTimeSpans[interval]))
            {
                if (lastTime.CompareTo(newTime) >= 0)
                {
                    lastTime = newTime;
                    break;
                }
                lastTime = lastTime.Add(AppConst.AppTimeSpans[interval]);
            }
            return lastTime;
        }
    }

    public static DateTime GetCurrentIntervalTime(DateTime lastTime, DateTime newTime, Interval interval)
    {
        if (newTime.Subtract(lastTime) < AppConst.AppTimeSpans[interval])
        {
            return lastTime;
        }
        else
        {
            while (newTime.Subtract(lastTime) >= AppConst.AppTimeSpans[interval])
            {
                lastTime = lastTime.Add(AppConst.AppTimeSpans[interval]);
            }
            return lastTime;
        }
    }
}
