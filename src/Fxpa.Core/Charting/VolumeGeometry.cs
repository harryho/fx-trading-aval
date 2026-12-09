using System;

namespace Fxpa.Core.Charting;

/// <summary>
/// One volume mark in a pane's drawing space: a vertical line anchored at
/// the bottom of the clip rectangle and growing upward.
/// </summary>
public readonly record struct VolumeMark(float X, float BottomPrice, float Height, float TopPrice);

/// <summary>
/// The volume geometry of the source's chart: each bar's share of the
/// largest volume in the set, times a quarter of the clip rectangle's
/// height, drawn from the clip's bottom edge upward.
/// </summary>
public static class VolumeGeometry
{
    /// <summary>
    /// The band's height: a quarter of the clip rectangle's height.
    /// </summary>
    public static float BandHeight(RectF clipRectangle) => clipRectangle.Height / 4f;

    /// <summary>
    /// Builds the mark for one bar, or null when there is nothing to draw:
    /// the bar carries no volume, or the set has no positive maximum to
    /// scale against.
    /// </summary>
    public static VolumeMark? TryBuild(double volume, float barX, RectF clipRectangle, double maxVolume)
    {
        if (double.IsNaN(maxVolume) || double.IsInfinity(maxVolume) || maxVolume <= 0d)
        {
            return null;
        }

        if (double.IsNaN(volume) || double.IsInfinity(volume) || volume <= 0d)
        {
            return null;
        }

        float height = (float)(volume * (BandHeight(clipRectangle) / maxVolume));
        return new VolumeMark(barX, clipRectangle.Y, height, clipRectangle.Y + height);
    }
}
