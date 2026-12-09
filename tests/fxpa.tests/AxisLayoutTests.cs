using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the axis and grid layout: the price ladder that
/// sets the horizontal grid spacing and the price-label spacing, the
/// vertical grid spacing, the X ticks and their labels, and the margins.
/// </summary>
public class AxisLayoutTests
{
    private const float ItemWidth = 6f;
    private const float ItemMargin = 2f;
    private const float TotalItemWidth = ItemWidth + ItemMargin;

    private static ChartTransform Transform()
    {
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(1f, 100f);
        transform.TranslateDrawingSpaceTransform(0f, 25f, TransformOrder.Append);
        return transform;
    }

    [Fact]
    public void The_price_ladder_rounds_on_its_own_midpoints()
    {
        // The input is the display limit's height divided by ten; the
        // result is the ladder's rounded step, scaled back and halved.
        Assert.Equal(5.00000f, PriceLadder.ComputeLabelSpacing(100f), 5);
        Assert.Equal(2.50000f, PriceLadder.ComputeLabelSpacing(40f), 5);
        Assert.Equal(1.00000f, PriceLadder.ComputeLabelSpacing(30f), 5);
        Assert.Equal(0.50000f, PriceLadder.ComputeLabelSpacing(15f), 5);
        Assert.Equal(0.25000f, PriceLadder.ComputeLabelSpacing(7f), 5);
        Assert.Equal(0.10000f, PriceLadder.ComputeLabelSpacing(3.4f), 5);
        Assert.Equal(0.02500f, PriceLadder.ComputeLabelSpacing(0.5f), 5);
    }

    [Fact]
    public void The_horizontal_grid_spacing_and_the_price_label_spacing_are_the_same_value()
    {
        // The ladder's own spacing for this fixture's price height. The
        // price height (0.2) spans eight of them, so the fixture carries
        // several labels and several horizontal grid lines.
        float spacing = PriceLadder.ComputeLabelSpacing(0.5f);

        // The price labels sit every spacing unit...
        IReadOnlyList<YAxisLabel> labels = AxisLayout.BuildYAxisLabels(
            new RectF(0f, 0f, 20f, 0.2f), spacing, leftMargin: 50,
            measuredSampleWidth: 40, transform: Transform(),
            plotArea: new PixelRect(0f, 0f, 20f, 30f));

        Assert.True(labels.Count >= 2);
        Assert.Equal(spacing, labels[1].Value - labels[0].Value, 5);

        // ...and the horizontal grid lines sit on the same spacing. The
        // vertical lines come first in the list, so the horizontal ones
        // are picked out before their spacing is measured.
        IReadOnlyList<GridLine> lines = AxisLayout.BuildGridLines(
            new RectF(0f, 0f, 20f, 0.2f), new RectF(-8f, -0.2f, 36f, 0.6f),
            verticalSpacingInItems: 10f, totalItemWidth: TotalItemWidth,
            horizontalSpacing: spacing);

        var horizontal = new List<float>();
        foreach (GridLine line in lines)
        {
            if (line.Y1 == line.Y2)
            {
                horizontal.Add(line.Y1);
            }
        }

        Assert.True(horizontal.Count >= 2);
        Assert.Equal(spacing, horizontal[1] - horizontal[0], 5);
    }

    [Fact]
    public void The_vertical_grid_lines_are_spaced_every_ten_items()
    {
        IReadOnlyList<GridLine> lines = AxisLayout.BuildGridLines(
            new RectF(0f, 0f, 400f, 10f), new RectF(-8f, -8f, 416f, 26f),
            verticalSpacingInItems: 10f, totalItemWidth: TotalItemWidth,
            horizontalSpacing: 5f);

        int vertical = 0;
        foreach (GridLine line in lines)
        {
            if (line.X1 == line.X2)
            {
                vertical++;
            }
        }

        // Ten items of eight pixels: 0, 80, 160, 240, 320, 400.
        Assert.Equal(6, vertical);
        Assert.Equal(0f, lines[0].X1, 5);
        Assert.Equal(80f, lines[1].X1, 5);
        Assert.Equal(0f, lines[0].Y1, 5);
        Assert.Equal(10f, lines[0].Y2, 5);
    }

    [Fact]
    public void The_x_ticks_are_spaced_every_twenty_items()
    {
        IReadOnlyList<XAxisTick> ticks = AxisLayout.BuildXAxisTicks(
            new RectF(0f, 0f, 400f, 10f), totalItemWidth: TotalItemWidth,
            xAxisLabelSpacing: 20f, barTimes: null, transform: Transform(),
            plotArea: new PixelRect(0f, 0f, 400f, 30f));

        // Twenty items of eight pixels: the ticks sit at 0, 160 and 320.
        Assert.Equal(3, ticks.Count);
        Assert.Equal(0, ticks[0].BarIndex);
        Assert.Equal(20, ticks[1].BarIndex);
        Assert.Equal(40, ticks[2].BarIndex);
        Assert.Equal(0f, ticks[0].PixelX, 5);
        Assert.Equal(160f, ticks[1].PixelX, 5);
        Assert.Equal(320f, ticks[2].PixelX, 5);
    }

    [Fact]
    public void The_x_label_is_the_bars_short_date_time_when_a_time_based_series_is_present()
    {
        var times = new List<DateTime>();
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        for (int i = 0; i < 100; i++)
        {
            times.Add(start.AddMinutes(i));
        }

        IReadOnlyList<XAxisTick> ticks = AxisLayout.BuildXAxisTicks(
            new RectF(0f, 0f, 400f, 10f), totalItemWidth: TotalItemWidth,
            xAxisLabelSpacing: 20f, barTimes: times, transform: Transform(),
            plotArea: new PixelRect(0f, 0f, 400f, 30f));

        Assert.Equal(3, ticks.Count);
        Assert.Equal("27/12/2010 14:40", ticks[0].Label);
        Assert.Equal("27/12/2010 15:00", ticks[1].Label);
    }

    [Fact]
    public void The_x_label_is_the_bars_index_when_no_time_based_series_is_present()
    {
        IReadOnlyList<XAxisTick> ticks = AxisLayout.BuildXAxisTicks(
            new RectF(0f, 0f, 400f, 10f), totalItemWidth: TotalItemWidth,
            xAxisLabelSpacing: 20f, barTimes: null, transform: Transform(),
            plotArea: new PixelRect(0f, 0f, 400f, 30f));

        Assert.Equal("0", ticks[0].Label);
        Assert.Equal("20", ticks[1].Label);
        Assert.Equal("40", ticks[2].Label);
    }

    [Fact]
    public void The_price_labels_sit_three_pixels_inside_the_margin_with_their_own_tick()
    {
        IReadOnlyList<YAxisLabel> labels = AxisLayout.BuildYAxisLabels(
            new RectF(0f, 0f, 20f, 0.2f), yAxisLabelSpacing: 0.05f, leftMargin: 50,
            measuredSampleWidth: 40, transform: Transform(),
            plotArea: new PixelRect(0f, 0f, 20f, 30f));

        Assert.Equal(4, labels.Count);
        Assert.Equal(0.00000f, labels[0].Value, 5);
        Assert.Equal(0.05000f, labels[1].Value, 5);
        Assert.Equal(0.10000f, labels[2].Value, 5);
        Assert.Equal(0.15000f, labels[3].Value, 5);

        // The label sits at margin - measured width - 3; its tick runs
        // from margin - 5 to the margin.
        Assert.Equal(7f, labels[0].LabelX, 5);
        Assert.Equal(45f, labels[0].TickLeftX, 5);
        Assert.Equal(50f, labels[0].TickRightX, 5);

        // The source's own format: a leading space for a positive value,
        // and the word Zero for no value at all.
        Assert.Equal(" 0.05", labels[1].Text);
        Assert.Equal(" Zero", labels[0].Text);
    }

    [Fact]
    public void The_margins_follow_the_sources_rules()
    {
        // The left margin is the measured width of the fixed sample
        // string plus five.
        Assert.Equal(45, AxisLayout.ComputeLeftMargin(40));

        // The bottom margin is twenty pixels with labels and eight
        // without; the top margin is five, or thirty with series labels.
        Assert.Equal(20, AxisLayout.BottomMarginFor(hasAxisLabels: true));
        Assert.Equal(8, AxisLayout.BottomMarginFor(hasAxisLabels: false));
        Assert.Equal(30, AxisLayout.TopMarginFor(showSeriesLabels: true));
        Assert.Equal(5, AxisLayout.TopMarginFor(showSeriesLabels: false));
    }
}
