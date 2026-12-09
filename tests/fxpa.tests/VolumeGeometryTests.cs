using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the volume mark: a vertical line anchored at the
/// bottom of the clip rectangle and growing upward by the bar's share of
/// the largest volume, times a quarter of the clip rectangle's height.
/// </summary>
public class VolumeGeometryTests
{
    // A clip rectangle in drawing space: the bottom edge at price 1.0000 and
    // a price height of 0.1000, so the volume band is 0.0250.
    private static readonly RectF Clip = new(0f, 1.0000f, 480f, 0.1000f);

    private const float Pitch = 8f;

    [Fact]
    public void The_largest_volume_fills_the_bottom_quarter_of_the_clip_rectangle()
    {
        VolumeMark mark = VolumeGeometry.TryBuild(
            volume: 500d, barX: 24f, clipRectangle: Clip, maxVolume: 500d)!.Value;

        Assert.Equal(24f, mark.X, 5);                    // the bar's own slot
        Assert.Equal(1.00000f, mark.BottomPrice, 5);    // anchored at the clip's bottom
        Assert.Equal(0.02500f, mark.Height, 5);          // a quarter of the clip's height
        Assert.Equal(1.02500f, mark.TopPrice, 5);        // growing upward
    }

    [Fact]
    public void A_volume_mark_scales_by_the_bars_share_of_the_largest_volume()
    {
        VolumeMark half = VolumeGeometry.TryBuild(
            volume: 250d, barX: 0f, clipRectangle: Clip, maxVolume: 500d)!.Value;

        Assert.Equal(0.01250f, half.Height, 5);
        Assert.Equal(1.01250f, half.TopPrice, 5);

        VolumeMark quarter = VolumeGeometry.TryBuild(
            volume: 125d, barX: 0f, clipRectangle: Clip, maxVolume: 500d)!.Value;

        Assert.Equal(0.00625f, quarter.Height, 5);
    }

    [Fact]
    public void A_bar_without_volume_draws_no_mark_and_leaves_the_price_alone()
    {
        Assert.Null(VolumeGeometry.TryBuild(volume: 0d, barX: 0f, clipRectangle: Clip, maxVolume: 500d));
        Assert.Null(VolumeGeometry.TryBuild(volume: double.NaN, barX: 0f, clipRectangle: Clip, maxVolume: 500d));
        Assert.Null(VolumeGeometry.TryBuild(volume: double.PositiveInfinity, barX: 0f, clipRectangle: Clip, maxVolume: 500d));

        // The price drawing is untouched by the absence of volume.
        CandleShape shape = CandleGeometry.TryBuild(
            new Bar(new DateTime(2010, 12, 27, 14, 40, 0), 1.1000, 1.1500, 1.0900, 1.1400, 0d),
            barIndex: 0, isHigherPrev: false, itemWidth: 6f, itemMargin: 2f)!;
        Assert.Equal(BarDirection.Rising, shape.Direction);
    }

    [Fact]
    public void A_set_without_a_positive_maximum_draws_no_mark_at_all()
    {
        // The source divides by the largest volume, so a set whose volumes
        // are all zero has no scale to divide by. The branch is explicit
        // here: no mark is drawn, and nothing becomes NaN.
        Assert.Null(VolumeGeometry.TryBuild(volume: 0d, barX: 0f, clipRectangle: Clip, maxVolume: 0d));
        Assert.Null(VolumeGeometry.TryBuild(volume: 10d, barX: 0f, clipRectangle: Clip, maxVolume: 0d));
        Assert.Null(VolumeGeometry.TryBuild(volume: 10d, barX: 0f, clipRectangle: Clip, maxVolume: double.NaN));

        // The synthetic set does have a positive maximum.
        List<Bar> bars = SyntheticVolumeBars.Bars();
        double max = 0d;
        foreach (Bar bar in bars)
        {
            max = Math.Max(max, bar.Volume);
        }

        Assert.Equal(SyntheticVolumeBars.MaxVolume, max, 5);
    }
}
