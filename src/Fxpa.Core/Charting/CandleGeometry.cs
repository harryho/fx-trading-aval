using System;
using Fxpa.Core.Data;

namespace Fxpa.Core.Charting;

/// <summary>Which way a bar closed.</summary>
public enum BarDirection
{
    Rising,
    Falling,
}

/// <summary>
/// One candlestick's geometry in a pane's drawing space: the body
/// rectangle, the two shadow segments and the optional open=close line,
/// with the flags that say which width-dependent branch applied. Prices
/// are the bar's own values; the left edge is the bar's slot in the item
/// pitch.
/// </summary>
public sealed record CandleShape(
    BarDirection Direction,
    float BodyLeft,
    float BodyAnchorPrice,
    float BodyWidth,
    float BodyHeight,
    float ShadowX,
    float LowerShadowFromPrice,
    float LowerShadowToPrice,
    float UpperShadowFromPrice,
    float UpperShadowToPrice,
    bool DrawsBodyOutline,
    bool FillsBody,
    bool DrawsOpenCloseLine,
    float OpenCloseLineY);

/// <summary>
/// The candlestick geometry of the source's chart: the body rectangle, the
/// two shadow segments and the branches that choose between them.
/// </summary>
public static class CandleGeometry
{
    /// <summary>
    /// Builds the geometry of one bar, or null when the bar carries a
    /// missing value - such a bar is not drawn at all.
    /// </summary>
    /// <param name="isHigherPrev">
    /// True when the bar opened above the previous bar's close; a
    /// zero-length body then counts as rising.
    /// </param>
    public static CandleShape? TryBuild(in Bar bar, int barIndex, bool isHigherPrev,
        float itemWidth, float itemMargin)
    {
        if (HasValues(bar) == false)
        {
            return null;
        }

        double bodyLength = Math.Abs(bar.Open - bar.Close);
        bool rising = bar.Close > bar.Open || (isHigherPrev && bodyLength == 0);

        float bodyLeft = barIndex * (itemWidth + itemMargin);
        float shadowX = bodyLeft + itemWidth / 2f;

        if (rising)
        {
            return new CandleShape(
                Direction: BarDirection.Rising,
                BodyLeft: bodyLeft,
                BodyAnchorPrice: (float)bar.Open,
                BodyWidth: itemWidth,
                BodyHeight: (float)bodyLength,
                ShadowX: shadowX,
                LowerShadowFromPrice: (float)bar.Low,
                LowerShadowToPrice: (float)bar.Open,
                UpperShadowFromPrice: (float)bar.High,
                UpperShadowToPrice: (float)bar.Close,
                DrawsBodyOutline: itemWidth > 4f,
                FillsBody: itemWidth <= 4f,
                DrawsOpenCloseLine: itemWidth > 4f && bodyLength <= 0,
                OpenCloseLineY: (float)bar.Close);
        }

        return new CandleShape(
            Direction: BarDirection.Falling,
            BodyLeft: bodyLeft,
            BodyAnchorPrice: (float)bar.Close,
            BodyWidth: itemWidth,
            BodyHeight: (float)bodyLength,
            ShadowX: shadowX,
            LowerShadowFromPrice: (float)bar.Low,
            LowerShadowToPrice: (float)bar.Close,
            UpperShadowFromPrice: (float)bar.High,
            UpperShadowToPrice: (float)bar.Open,
            DrawsBodyOutline: itemWidth >= 4f,
            FillsBody: true,
            DrawsOpenCloseLine: bodyLength <= 0,
            OpenCloseLineY: (float)bar.Close);
    }

    private static bool HasValues(in Bar bar)
        => double.IsNaN(bar.Open) == false && double.IsNaN(bar.High) == false
           && double.IsNaN(bar.Low) == false && double.IsNaN(bar.Close) == false;
}
