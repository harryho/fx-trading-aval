using System;
using System.Collections.Generic;
using Fxpa.Core;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Ported contract tests for interval aggregation. Source of truth:
/// fx-trading-dotnet tests/fxpa.tests/IntervalAggregationTests.cs at commit
/// 4e978927f7075e371a4cdc00186358b5e8e5efc2; every expected value below is
/// ported unchanged.
/// </summary>
public class IntervalAggregationTests
{
    /// <summary>
    /// The interval table is filled by an explicit startup call
    /// (AppConst.InitAppSettings) rather than by a static constructor, so
    /// a host that does not initialise the application - like this test
    /// host - sees an empty table and every aggregation call throws
    /// KeyNotFoundException. Initialize it once here.
    ///
    /// InitAppSettings uses Dictionary.Add, so calling it twice throws.
    /// A static constructor or TryAdd would make it idempotent.
    /// </summary>
    private static void EnsureAppSettings()
    {
        if (!AppConst.AppTimeSpans.ContainsKey(Interval.MIN1))
        {
            AppConst.InitAppSettings();
        }
    }

    [Fact]
    public void Interval_durations_are_the_documented_ones()
    {
        EnsureAppSettings();

        Assert.Equal(TimeSpan.FromMinutes(1), AppConst.AppTimeSpans[Interval.MIN1]);
        Assert.Equal(TimeSpan.FromMinutes(3), AppConst.AppTimeSpans[Interval.MIN3]);
        Assert.Equal(TimeSpan.FromMinutes(5), AppConst.AppTimeSpans[Interval.MIN5]);
        Assert.Equal(TimeSpan.FromMinutes(15), AppConst.AppTimeSpans[Interval.MIN15]);
        Assert.Equal(TimeSpan.FromMinutes(30), AppConst.AppTimeSpans[Interval.MIN30]);
        Assert.Equal(TimeSpan.FromMinutes(60), AppConst.AppTimeSpans[Interval.MIN60]);
        Assert.Equal(TimeSpan.FromMinutes(120), AppConst.AppTimeSpans[Interval.MIN120]);
        Assert.Equal(TimeSpan.FromDays(1), AppConst.AppTimeSpans[Interval.DAY1]);
    }

    [Fact]
    public void Current_interval_time_advances_in_whole_intervals()
    {
        EnsureAppSettings();

        var last = new DateTime(2010, 12, 27, 14, 40, 0);

        // Inside the same 15-minute bucket: unchanged.
        Assert.Equal(last, AppUtil.GetCurrentIntervalTime(last, last.AddMinutes(14), Interval.MIN15));

        // Crossing the boundary: advances by exactly one interval.
        Assert.Equal(last.AddMinutes(15), AppUtil.GetCurrentIntervalTime(last, last.AddMinutes(15), Interval.MIN15));
        Assert.Equal(last.AddMinutes(30), AppUtil.GetCurrentIntervalTime(last, last.AddMinutes(30), Interval.MIN15));

        // A long gap advances by whole intervals only.
        Assert.Equal(last.AddMinutes(45), AppUtil.GetCurrentIntervalTime(last, last.AddMinutes(52), Interval.MIN15));
    }

    [Fact]
    public void Current_interval_time_is_stable_for_every_interval()
    {
        EnsureAppSettings();

        var last = new DateTime(2010, 12, 27, 14, 40, 0);
        foreach (Interval interval in Enum.GetValues<Interval>())
        {
            TimeSpan span = AppConst.AppTimeSpans[interval];
            DateTime stepped = AppUtil.GetCurrentIntervalTime(last, last.Add(span), interval);
            Assert.Equal(last.Add(span), stepped);
        }
    }

    [Fact]
    public void Latest_interval_time_keeps_the_previous_bucket_for_a_dense_series()
    {
        EnsureAppSettings();

        var last = new DateTime(2010, 12, 27, 14, 40, 0);

        // One full interval later: the bucket is still the old one.
        Assert.Equal(last, AppUtil.GetLatestIntervalTime(last, last.AddMinutes(15), Interval.MIN15));
    }

    [Fact]
    public void Latest_interval_time_does_not_advance_across_a_two_interval_gap()
    {
        // Characterized source behaviour, not fixed here: GetLatestIntervalTime
        // only advances when the gap is SMALLER than one interval; for a gap of
        // one interval or more it returns the previous bucket start unchanged.
        // Changing it would shift bar timestamps on screen - a product decision,
        // not a refactor.
        EnsureAppSettings();

        var last = new DateTime(2010, 12, 27, 14, 40, 0);

        // Gap smaller than the interval: advances to the new time.
        Assert.Equal(last.AddMinutes(5),
            AppUtil.GetLatestIntervalTime(last, last.AddMinutes(5), Interval.MIN15));

        // Gap of exactly one interval: unchanged.
        Assert.Equal(last,
            AppUtil.GetLatestIntervalTime(last, last.AddMinutes(15), Interval.MIN15));

        // Gap of two intervals: still unchanged.
        Assert.Equal(last,
            AppUtil.GetLatestIntervalTime(last, last.AddMinutes(30), Interval.MIN15));

        // Gap of ten intervals: still unchanged.
        Assert.Equal(last,
            AppUtil.GetLatestIntervalTime(last, last.AddMinutes(150), Interval.MIN15));
    }
}
