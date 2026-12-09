using System;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the candlestick geometry: the body rectangle, the
/// two shadow segments, the width-dependent branches, the rising/falling
/// classification and the bar that is not drawn at all.
/// </summary>
public class CandleGeometryTests
{
    private const float ItemWidth = 6f;
    private const float ItemMargin = 2f;
    private const float Pitch = ItemWidth + ItemMargin;

    private static Bar Bar(double open, double high, double low, double close)
        => new(new DateTime(2010, 12, 27, 14, 40, 0), open, high, low, close, 0d);

    [Fact]
    public void Rising_bar_body_spans_open_to_close_at_the_bars_own_item_slot()
    {
        CandleShape shape = CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, 1.1400), barIndex: 3, isHigherPrev: false,
            ItemWidth, ItemMargin)!;

        Assert.Equal(BarDirection.Rising, shape.Direction);
        Assert.Equal(24f, shape.BodyLeft, 5);          // 3 items x 8 px pitch
        Assert.Equal(6f, shape.BodyWidth, 5);
        Assert.Equal(1.10000f, shape.BodyAnchorPrice, 5);  // anchored at the open
        Assert.Equal(0.04000f, shape.BodyHeight, 5);       // |open - close|
        Assert.Equal(27f, shape.ShadowX, 5);               // the body's horizontal middle
    }

    [Fact]
    public void Falling_bar_body_spans_close_to_open()
    {
        CandleShape shape = CandleGeometry.TryBuild(
            Bar(1.1400, 1.1500, 1.0900, 1.1000), barIndex: 0, isHigherPrev: false,
            ItemWidth, ItemMargin)!;

        Assert.Equal(BarDirection.Falling, shape.Direction);
        Assert.Equal(0f, shape.BodyLeft, 5);
        Assert.Equal(1.10000f, shape.BodyAnchorPrice, 5);  // anchored at the close
        Assert.Equal(0.04000f, shape.BodyHeight, 5);
    }

    [Fact]
    public void The_wick_is_two_segments_that_never_cross_the_body()
    {
        CandleShape rising = CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, 1.1400), barIndex: 3, isHigherPrev: false,
            ItemWidth, ItemMargin)!;

        // Lower shadow: low -> open. Upper shadow: high -> close.
        Assert.Equal(1.09000f, rising.LowerShadowFromPrice, 5);
        Assert.Equal(1.10000f, rising.LowerShadowToPrice, 5);
        Assert.Equal(1.15000f, rising.UpperShadowFromPrice, 5);
        Assert.Equal(1.14000f, rising.UpperShadowToPrice, 5);

        // The body's own price span is [open, close]; the shadows meet its
        // edges and never run inside it.
        Assert.Equal(rising.BodyAnchorPrice, rising.LowerShadowToPrice, 5);
        Assert.Equal(rising.BodyAnchorPrice + rising.BodyHeight, rising.UpperShadowToPrice, 5);

        CandleShape falling = CandleGeometry.TryBuild(
            Bar(1.1400, 1.1500, 1.0900, 1.1000), barIndex: 3, isHigherPrev: false,
            ItemWidth, ItemMargin)!;

        // Lower shadow: low -> close. Upper shadow: high -> open.
        Assert.Equal(1.09000f, falling.LowerShadowFromPrice, 5);
        Assert.Equal(1.10000f, falling.LowerShadowToPrice, 5);
        Assert.Equal(1.15000f, falling.UpperShadowFromPrice, 5);
        Assert.Equal(1.14000f, falling.UpperShadowToPrice, 5);
        Assert.Equal(falling.BodyAnchorPrice, falling.LowerShadowToPrice, 5);
        Assert.Equal(falling.BodyAnchorPrice + falling.BodyHeight, falling.UpperShadowToPrice, 5);
    }

    [Fact]
    public void The_width_dependent_branches_switch_at_four_and_four_pixels()
    {
        // A rising bar is outlined only above four pixels; at or below it,
        // the body is filled green instead.
        CandleShape risingNarrow = CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, 1.1400), barIndex: 0, isHigherPrev: false,
            itemWidth: 4f, itemMargin: 2f)!;
        Assert.False(risingNarrow.DrawsBodyOutline);
        Assert.True(risingNarrow.FillsBody);

        CandleShape risingWide = CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, 1.1400), barIndex: 0, isHigherPrev: false,
            itemWidth: 4.5f, itemMargin: 2f)!;
        Assert.True(risingWide.DrawsBodyOutline);
        Assert.False(risingWide.FillsBody);

        // A falling bar is outlined from four pixels upwards and is always
        // filled.
        CandleShape fallingNarrow = CandleGeometry.TryBuild(
            Bar(1.1400, 1.1500, 1.0900, 1.1000), barIndex: 0, isHigherPrev: false,
            itemWidth: 3.9f, itemMargin: 2f)!;
        Assert.False(fallingNarrow.DrawsBodyOutline);
        Assert.True(fallingNarrow.FillsBody);

        CandleShape fallingWide = CandleGeometry.TryBuild(
            Bar(1.1400, 1.1500, 1.0900, 1.1000), barIndex: 0, isHigherPrev: false,
            itemWidth: 4f, itemMargin: 2f)!;
        Assert.True(fallingWide.DrawsBodyOutline);
        Assert.True(fallingWide.FillsBody);
    }

    [Fact]
    public void A_zero_length_body_above_the_previous_close_is_rising()
    {
        // A bar that opened above the previous bar's close and has a
        // zero-length body counts as rising.
        CandleShape doji = CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, 1.1000), barIndex: 5, isHigherPrev: true,
            ItemWidth, ItemMargin)!;
        Assert.Equal(BarDirection.Rising, doji.Direction);
        Assert.Equal(0f, doji.BodyHeight, 5);
        Assert.True(doji.DrawsOpenCloseLine);
        Assert.Equal(1.10000f, doji.OpenCloseLineY, 5);

        // Any other zero-length body is falling, and its open=close line
        // is drawn too.
        CandleShape plainDoji = CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, 1.1000), barIndex: 5, isHigherPrev: false,
            ItemWidth, ItemMargin)!;
        Assert.Equal(BarDirection.Falling, plainDoji.Direction);
        Assert.True(plainDoji.DrawsOpenCloseLine);

        // A rising bar's open=close line needs the wide branch; a narrow
        // rising bar is filled green and carries no line.
        CandleShape narrowDoji = CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, 1.1000), barIndex: 5, isHigherPrev: true,
            itemWidth: 4f, itemMargin: 2f)!;
        Assert.False(narrowDoji.DrawsOpenCloseLine);
    }

    [Fact]
    public void A_bar_with_a_missing_value_is_not_drawn()
    {
        Assert.Null(CandleGeometry.TryBuild(
            Bar(double.NaN, 1.1500, 1.0900, 1.1400), barIndex: 0, isHigherPrev: false,
            ItemWidth, ItemMargin));
        Assert.Null(CandleGeometry.TryBuild(
            Bar(1.1000, double.NaN, 1.0900, 1.1400), barIndex: 0, isHigherPrev: false,
            ItemWidth, ItemMargin));
        Assert.Null(CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, double.NaN, 1.1400), barIndex: 0, isHigherPrev: false,
            ItemWidth, ItemMargin));
        Assert.Null(CandleGeometry.TryBuild(
            Bar(1.1000, 1.1500, 1.0900, double.NaN), barIndex: 0, isHigherPrev: false,
            ItemWidth, ItemMargin));
    }
}
