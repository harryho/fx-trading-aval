using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The axes and the grid on a scaled-down axis: the time labels and the
/// vertical grid keep their distance in pixels however far the view is
/// zoomed out, a short pane's price labels thin out with its scale, and
/// an indicator pane's vertical scale is its own.
/// </summary>
public class ChartAxisScaleTests
{
    /// <summary>
    /// A thousand bars in the chart's own size in the restored window,
    /// with a ramp from 0 to 100 in a pane of its own when a pane height
    /// is given.
    /// </summary>
    private static ChartSurface Surface(float zoom = 1f, float zoomY = 1f, float panY = 0f, int paneHeight = 0)
    {
        List<Bar> bars = DrawingFixture.MinuteBars(1000);
        double[] ramp = Enumerable.Range(0, bars.Count).Select(i => i * 0.1d).ToArray();
        bool withPane = paneHeight > 0;

        return new ChartSurfaceBuilder(new ChartModel(new ChartPaneModel("main", isMain: true)))
            .Build(new ChartSurfaceRequest
            {
                Bars = bars,
                FirstBar = 0,
                BarCount = bars.Count,
                PixelWidth = 720,
                PixelHeight = 539,
                MeasuredSampleWidth = 38,
                ViewZoom = zoom,
                ViewZoomY = zoomY,
                ViewPanY = panY,
                Overlays = withPane
                    ? new[] { new OverlaySeries("ramp", ramp, "pane") }
                    : Array.Empty<OverlaySeries>(),
                Panes = withPane
                    ? new[] { new PaneLayout("pane", "ramp", paneHeight, PaneRightDragMode.HorizontalZoom) }
                    : Array.Empty<PaneLayout>(),
            });
    }

    [Fact]
    public void The_time_labels_and_the_vertical_grid_keep_their_distance_on_a_scaled_down_axis()
    {
        // Twenty items between labels and ten between grid lines, at eight
        // drawing units an item. From a scale of one half down, the
        // spacing is multiplied by the whole part of one over the scale,
        // so it never falls to half its pixels.
        var expected = new (float Zoom, float Labels, float Grid)[]
        {
            (1f, 160f, 80f),
            (0.6f, 96f, 48f),
            (0.5f, 160f, 80f),
            (0.3f, 144f, 72f),
            (0.125f, 160f, 80f),
        };

        foreach ((float zoom, float labels, float grid) in expected)
        {
            PaneSurface pane = Surface(zoom).Panes[0];

            List<float> ticks = pane.XTicks.Select(tick => tick.PixelX).OrderBy(x => x).ToList();
            Assert.True(ticks.Count >= 2, $"at a scale of {zoom} the time axis carries {ticks.Count} labels");
            for (int i = 1; i < ticks.Count; i++)
            {
                Assert.Equal(labels, ticks[i] - ticks[i - 1], 2);
            }

            List<float> columns = pane.GridLines.Where(line => line.X1 == line.X2)
                .Select(line => line.X1 * zoom).OrderBy(x => x).ToList();
            Assert.True(columns.Count >= 2, $"at a scale of {zoom} the grid has {columns.Count} vertical lines");
            for (int i = 1; i < columns.Count; i++)
            {
                Assert.Equal(grid, columns[i] - columns[i - 1], 2);
            }
        }
    }

    /// <summary>
    /// A pane's vertical transform alone: the given value at the plot's
    /// top row, and so many rows to a unit under it.
    /// </summary>
    private static ChartTransform Vertical(float rowsToAUnit, float top)
    {
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(1f, rowsToAUnit);
        transform.TranslateDrawingSpaceTransform(0f, top * rowsToAUnit, TransformOrder.Append);
        return transform;
    }

    [Fact]
    public void A_short_panes_price_labels_thin_out_with_its_scale()
    {
        // A ladder step of five over prices from -10 to 110. With more
        // than a row to a unit the labels stand five apart. With 0.13 of
        // a row to a unit - a little more than an eighth - the step is
        // taken seven times, the whole part of one over 0.13; at an eighth
        // exactly it would be taken eight times.
        var limit = new RectF(0f, -10f, 8000f, 120f);

        IReadOnlyList<YAxisLabel> tall = AxisLayout.BuildYAxisLabels(
            limit, 5f, leftMargin: 43, measuredSampleWidth: 38,
            transform: Vertical(rowsToAUnit: 1.2f, top: 110f), plotArea: new PixelRect(43f, 0f, 677f, 144f));
        Assert.Equal(5f, tall[1].Value - tall[0].Value, 3);

        IReadOnlyList<YAxisLabel> low = AxisLayout.BuildYAxisLabels(
            limit, 5f, leftMargin: 43, measuredSampleWidth: 38,
            transform: Vertical(rowsToAUnit: 0.13f, top: 110f), plotArea: new PixelRect(43f, 0f, 677f, 15.6f));
        Assert.Equal(new[] { 0f, 35f, 70f, 105f }, low.Select(label => label.Value).ToArray());
    }

    [Fact]
    public void An_indicator_pane_keeps_its_own_vertical_scale_when_the_price_pane_is_zoomed_or_panned()
    {
        ChartSurface rest = Surface(paneHeight: 160);
        ChartSurface moved = Surface(zoomY: 2f, panY: 50f, paneHeight: 160);

        // The price pane took the vertical zoom and the pan...
        float[] priceAtRest = rest.Panes[0].Transform.DrawingSpaceTransform.Elements;
        float[] priceMoved = moved.Panes[0].Transform.DrawingSpaceTransform.Elements;
        Assert.Equal(priceAtRest[3] * 2f, priceMoved[3], 2);
        Assert.Equal(priceAtRest[5] + 50f, priceMoved[5], 2);

        // ...and the indicator's pane did not: its series, its labels and
        // its clip are where they were.
        float[] paneAtRest = rest.Panes[1].Transform.DrawingSpaceTransform.Elements;
        float[] paneMoved = moved.Panes[1].Transform.DrawingSpaceTransform.Elements;
        Assert.Equal(paneAtRest[3], paneMoved[3]);
        Assert.Equal(paneAtRest[5], paneMoved[5]);
        Assert.Equal(rest.Panes[1].ClipRectangle, moved.Panes[1].ClipRectangle);
        Assert.Equal(rest.Panes[1].YLabels.Count, moved.Panes[1].YLabels.Count);
    }

    [Fact]
    public void The_scale_rule_multiplies_a_spacing_by_the_whole_part_of_one_over_the_scale()
    {
        // At a scale above one half the spacing stands.
        Assert.Equal(160f, AxisLayout.SpacingAtScale(160f, 2f));
        Assert.Equal(160f, AxisLayout.SpacingAtScale(160f, 1f));
        Assert.Equal(160f, AxisLayout.SpacingAtScale(160f, 0.6f));

        // From one half down it is taken twice, three times, eight times -
        // the whole part only, and whatever the scale's sign: a pane's
        // vertical scale is negative.
        Assert.Equal(320f, AxisLayout.SpacingAtScale(160f, 0.5f));
        Assert.Equal(480f, AxisLayout.SpacingAtScale(160f, 0.3f));
        Assert.Equal(1280f, AxisLayout.SpacingAtScale(160f, 0.125f));
        Assert.Equal(15f, AxisLayout.SpacingAtScale(5f, -0.29f));
        Assert.Equal(5f, AxisLayout.SpacingAtScale(5f, -100f));

        // No scale, no rule: a pane with no height is left its spacing.
        Assert.Equal(5f, AxisLayout.SpacingAtScale(5f, 0f));
        Assert.Equal(5f, AxisLayout.SpacingAtScale(5f, float.NaN));
    }

    [Fact]
    public void The_grid_takes_the_spacing_of_each_direction_at_that_directions_scale()
    {
        // A quarter of a pixel to a drawing unit across, a fifth of a row
        // to a unit down.
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(0.25f, 0.2f);

        IReadOnlyList<GridLine> lines = AxisLayout.BuildGridLines(
            new RectF(0f, 0f, 1600f, 100f), new RectF(0f, 0f, 1600f, 100f),
            verticalSpacingInItems: 10f, totalItemWidth: 8f, horizontalSpacing: 5f, transform);

        // Ten items of eight units, four times over; five units, five
        // times over.
        Assert.Equal(
            new[] { 0f, 320f, 640f, 960f, 1280f, 1600f },
            lines.Where(line => line.X1 == line.X2).Select(line => line.X1).ToArray());
        Assert.Equal(
            new[] { 0f, 25f, 50f, 75f, 100f },
            lines.Where(line => line.Y1 == line.Y2).Select(line => line.Y1).ToArray());

        // Without a transform the two spacings are taken as they are.
        IReadOnlyList<GridLine> plain = AxisLayout.BuildGridLines(
            new RectF(0f, 0f, 1600f, 100f), new RectF(0f, 0f, 1600f, 100f),
            verticalSpacingInItems: 10f, totalItemWidth: 8f, horizontalSpacing: 5f);
        Assert.Equal(21, plain.Count(line => line.X1 == line.X2));
        Assert.Equal(21, plain.Count(line => line.Y1 == line.Y2));
    }
}
