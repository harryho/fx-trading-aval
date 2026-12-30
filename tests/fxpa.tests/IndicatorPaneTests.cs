using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// An indicator's pane as the trader reads it: it is scaled to its values
/// in view, its price labels and horizontal grid lines keep their room
/// however short it is, and it prints no labels under its bottom axis.
/// </summary>
public class IndicatorPaneTests
{
    private const int ChartWidth = 720;
    private const int ChartHeight = 539;

    private static double Ramp(int bar) => bar * 0.1d;

    /// <summary>
    /// A thousand bars in the chart's own size in the restored window,
    /// with one series in a pane of its own: by default a ramp that climbs
    /// a tenth of a unit a bar, so a stretch's values say which stretch it
    /// is.
    /// </summary>
    private static RenderOptions Options(int paneHeight, float zoom = 1f, float pan = 0f, Func<int, double>? value = null)
    {
        double[] values = Enumerable.Range(0, 1000).Select(value ?? Ramp).ToArray();
        return new RenderOptions
        {
            Width = ChartWidth,
            Height = ChartHeight,
            FirstBar = 0,
            BarCount = 1000,
            ViewZoom = zoom,
            ViewPan = pan,
            Overlays = new[] { new OverlaySeries("ramp", values, "pane") },
            Panes = new[] { new PaneLayout("pane", "ramp", paneHeight, PaneRightDragMode.HorizontalZoom) },
        };
    }

    private static ChartSurface Painted(RenderOptions options, out SKBitmap bitmap)
    {
        bitmap = new SKBitmap(options.Width, options.Height);
        using var canvas = new SKCanvas(bitmap);
        return HeadlessChartRenderer.Render(canvas, DrawingFixture.MinuteBars(1000), options);
    }

    private static ChartSurface Surface(int paneHeight, float zoom = 1f, float pan = 0f, Func<int, double>? value = null)
    {
        ChartSurface surface = Painted(Options(paneHeight, zoom, pan, value), out SKBitmap bitmap);
        bitmap.Dispose();
        return surface;
    }

    /// <summary>The range the series rule gives a run of the series, the end exclusive.</summary>
    private static (float Low, float High) RangeOf(int first, int end, Func<int, double>? value = null)
    {
        float[] values = Enumerable.Range(0, 1000).Select(bar => (float)(value ?? Ramp)(bar)).ToArray();
        float low = float.MaxValue;
        float high = float.MinValue;
        ChartScale.GetSingleSeriesMinMax(new ValueSeries("ramp", values), first, end, ref low, ref high);
        return (low, high);
    }

    private static float RowOf(PaneSurface pane, float value)
        => pane.Transform.DrawingSpaceToActualSpace(new Pt(0f, value), true).Y;

    private static void AssertSpans(PaneSurface pane, (float Low, float High) range)
    {
        Assert.Equal(pane.PlotArea.Y, RowOf(pane, range.High), 2);
        Assert.Equal(pane.PlotArea.Bottom, RowOf(pane, range.Low), 2);
    }

    [Fact]
    public void An_indicator_pane_is_scaled_to_its_values_in_view()
    {
        // The plot is 677 pixels wide and a bar is eight: at rest it shows
        // bars 0 to 83 and a part of the next, which is not counted.
        // Panned four thousand pixels on, bars 500 to 583.
        AssertSpans(Surface(paneHeight: 160).Panes[1], RangeOf(0, 84));
        AssertSpans(Surface(paneHeight: 160, pan: -4000f).Panes[1], RangeOf(500, 584));

        // Twice as close and panned as far: bars 250 to 291.
        AssertSpans(Surface(paneHeight: 160, zoom: 2f, pan: -4000f).Panes[1], RangeOf(250, 292));

        // Where the plot holds the whole series the range is the whole
        // series', as it always was.
        AssertSpans(Surface(paneHeight: 160, zoom: 0.08f).Panes[1], RangeOf(0, 1000));

        // A stretch that holds no value - an indicator still warming up -
        // leaves the pane the whole series' range, and past the series'
        // end the pane keeps it too.
        static double LateStart(int bar) => bar < 600 ? double.NaN : bar * 0.1d;
        AssertSpans(Surface(paneHeight: 160, value: LateStart).Panes[1], RangeOf(0, 1000, LateStart));
        AssertSpans(Surface(paneHeight: 160, pan: -9000f).Panes[1], RangeOf(0, 1000));
    }

    [Fact]
    public void A_panes_price_labels_and_grid_lines_keep_their_room_however_short_it_is()
    {
        // The whole ramp in view, 0 to 100: a ladder of twenty-four lines
        // five apart, whatever the pane's height.
        foreach (int paneHeight in new[] { 200, 100, 60, 40, 30 })
        {
            ChartSurface surface = Surface(paneHeight, zoom: 0.08f);
            for (int index = 0; index < surface.Panes.Count; index++)
            {
                PaneSurface pane = surface.Panes[index];
                string where = $"with a pane of {paneHeight} rows, pane {index}";

                List<float> labels = pane.YLabels.Select(label => label.LabelY).OrderBy(y => y).ToList();
                for (int i = 1; i < labels.Count; i++)
                {
                    Assert.True(
                        labels[i] - labels[i - 1] >= 11.99f,
                        $"{where}: two price labels are {labels[i] - labels[i - 1]} pixels apart");
                }

                List<float> lines = pane.GridLines.Where(line => line.Y1 == line.Y2)
                    .Select(line => RowOf(pane, line.Y1)).OrderBy(y => y).ToList();
                for (int i = 1; i < lines.Count; i++)
                {
                    Assert.True(
                        lines[i] - lines[i - 1] >= 11.99f,
                        $"{where}: two horizontal grid lines are {lines[i] - lines[i - 1]} pixels apart");
                }

                // A label still annotates a grid line.
                foreach (YAxisLabel label in pane.YLabels)
                {
                    Assert.Contains(lines, line => Math.Abs(line - label.LabelY) < 0.01f);
                }
            }

            // The room is not bought with an empty axis: a pane with thirty
            // rows of plot or more still carries a label.
            if (surface.Panes[1].PlotArea.Height >= 30f)
            {
                Assert.NotEmpty(surface.Panes[1].YLabels);
            }
        }

        // The price pane's ladder has the same room when the price pane is
        // the short one: here it is left 99 rows of the chart.
        PaneSurface price = Surface(paneHeight: 440, zoom: 0.08f).Panes[0];
        Assert.Equal(74f, price.PlotArea.Height);
        List<float> rows = price.YLabels.Select(label => label.LabelY).OrderBy(y => y).ToList();
        Assert.True(rows.Count >= 2, $"the short price pane carries {rows.Count} labels");
        for (int i = 1; i < rows.Count; i++)
        {
            Assert.True(
                rows[i] - rows[i - 1] >= 11.99f,
                $"in a price pane of 99 rows two price labels are {rows[i] - rows[i - 1]} pixels apart");
        }
    }

    [Fact]
    public void An_indicator_pane_prints_no_labels_under_its_bottom_axis()
    {
        ChartSurface surface = Painted(Options(paneHeight: 160), out SKBitmap bitmap);
        using SKBitmap painted = bitmap;
        PaneSurface main = surface.Panes[0];
        PaneSurface sub = surface.Panes[1];

        // With nothing to print there the pane has the margin of a pane
        // without labels, eight rows, and its plot the rest: 160 less the
        // five above it and those eight.
        Assert.Equal(147f, sub.PlotArea.Height);
        Assert.Equal(ChartHeight - 8f, sub.PlotArea.Bottom);

        // Its ticks stand under the price pane's, each five rows long.
        Assert.Equal(
            main.XTicks.Select(tick => tick.PixelX).ToArray(),
            sub.XTicks.Select(tick => tick.PixelX).ToArray());
        Assert.All(sub.XTicks, tick => Assert.Equal(sub.PlotArea.Bottom + 5f, tick.TickBottomY));

        // Painted: away from the tick marks nothing is drawn under the
        // indicator's plot, where under the price pane's the times are.
        Assert.Equal(1, ColoursUnder(painted, sub));
        Assert.True(ColoursUnder(painted, main) > 1, "the price pane's times are not painted");

        // A pane with no room for a plot is still laid out, with no label.
        PaneSurface none = Surface(paneHeight: 13).Panes[1];
        Assert.Equal(0f, none.PlotArea.Height);
        Assert.Empty(none.YLabels);
    }

    [Fact]
    public void The_room_rule_climbs_the_ladders_rungs_to_a_line_of_the_axis_text_and_four_pixels()
    {
        Assert.Equal(15f, AxisLayout.MinimumPriceLineGap);
        Assert.Equal(AxisLayout.MinimumPriceLineGap - 4f, AppearanceSchemes.AppearanceFor(AppearanceScheme.Default).AxisLabelFontSize);

        // A step with the room is handed back as it is: five has fifteen
        // pixels at three rows to a unit.
        Assert.Equal(5f, AxisLayout.PriceSpacingWithRoom(5f, 3f));

        // Twelve pixels held a line of the smaller text the axes had;
        // they do not hold this one.
        Assert.Equal(10f, AxisLayout.PriceSpacingWithRoom(5f, 2.4f), 3);

        // Without it the step climbs the ladder's own rungs - one, two and
        // a half, five, times a power of ten - and stops at the first with
        // fifteen pixels between neighbours: at 1.56 rows to a unit a step
        // of five has 7.8 and ten has 15.6.
        Assert.Equal(10f, AxisLayout.PriceSpacingWithRoom(5f, 1.56f), 3);

        // A pane's vertical scale is negative, and the sign changes
        // nothing: ten has 7.25 at 0.725 rows to a unit, twenty-five 18.1.
        Assert.Equal(25f, AxisLayout.PriceSpacingWithRoom(5f, -0.725f), 3);

        // Prices: at 608 rows to a unit, steps of 0.0025, 0.005 and 0.01
        // have 1.5, 3 and 6 pixels, and 0.025 has 15.
        Assert.Equal(0.025f, AxisLayout.PriceSpacingWithRoom(0.0025f, 608f), 6);
        Assert.Equal(0.025f, AxisLayout.PriceSpacingWithRoom(0.001f, 608f), 6);

        // The room is measured as the label and the grid builders will
        // space the step, which on a scaled-down axis is several times
        // over: at 0.225 rows to a unit they take a step four times, so
        // ten has 9 pixels and twenty-five 22.5.
        Assert.Equal(25f, AxisLayout.PriceSpacingWithRoom(5f, 0.225f), 3);

        // No scale, no rule.
        Assert.Equal(5f, AxisLayout.PriceSpacingWithRoom(5f, 0f));
        Assert.Equal(5f, AxisLayout.PriceSpacingWithRoom(5f, float.NaN));
    }

    [Fact]
    public void The_price_pane_shows_its_time_labels_and_an_indicator_pane_keeps_its_own_to_itself()
    {
        ChartSurface surface = Surface(paneHeight: 160);

        // The indicator's ticks still say which bar they stand at; the
        // pane does not print it.
        Assert.True(surface.Panes[0].ShowXLabels);
        Assert.False(surface.Panes[1].ShowXLabels);
        Assert.Equal("0", surface.Panes[1].XTicks[0].Label);
    }

    /// <summary>
    /// How many colours the six rows under a pane's plot carry, away from
    /// the columns of its tick marks and of its vertical grid lines, which
    /// both run on below the plot.
    /// </summary>
    private static int ColoursUnder(SKBitmap painted, PaneSurface pane)
    {
        List<float> drawn = pane.XTicks.Select(tick => tick.PixelX)
            .Concat(pane.GridLines.Where(line => line.X1 == line.X2)
                .Select(line => pane.Transform.DrawingSpaceToActualSpace(new Pt(line.X1, 0f), true).X))
            .ToList();

        var colours = new HashSet<SKColor>();
        for (int y = (int)pane.PlotArea.Bottom + 2; y <= (int)pane.PlotArea.Bottom + 7; y++)
        {
            for (int x = (int)pane.PlotArea.X + 2; x < (int)pane.PlotArea.Right; x++)
            {
                if (!drawn.Any(column => Math.Abs(column - x) <= 2f))
                {
                    colours.Add(painted.GetPixel(x, y));
                }
            }
        }

        return colours.Count;
    }
}
