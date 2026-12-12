using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Contracts for the drawn surface: the indicator overlay is the result
/// set's own values, nothing is drawn during the warm-up region, and the
/// panes' series line up.
/// </summary>
public class ChartSurfaceTests
{
    private static readonly List<Bar> Bars = SyntheticVolumeBars.Bars();

    /// <summary>
    /// A real computed result set over the slice's close prices - the
    /// catalogue's own surface, not a fabricated array. The catalogue
    /// returns its values compacted at index zero and reports the warm-up
    /// start separately, so the values are put back on their own bars
    /// before they are bound.
    /// </summary>
    private static double[] ComputeEma(double[] closes, int period)
    {
        double[][] inputs = { closes };
        double[][] outputs = { new double[closes.Length] };
        int begIdx;
        int nbElement;
        IndicatorCatalog.Compute("Ema", inputs, new object[] { period },
            out begIdx, out nbElement, outputs);

        return IndicatorBinding.Expand(outputs[0], begIdx, nbElement, closes.Length);
    }

    private static ChartSurface BuildSurface(IReadOnlyList<OverlaySeries> overlays)
    {
        var request = new ChartSurfaceRequest
        {
            Bars = Bars,
            FirstBar = 0,
            BarCount = Bars.Count,
            OriginIndex = 0,
            PixelWidth = 640,
            PixelHeight = 480,
            SubPaneHeight = 200,
            MeasuredSampleWidth = 40,
            Overlays = overlays,
        };

        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));
        return new ChartSurfaceBuilder(chart).Build(request);
    }

    [Fact]
    public void The_overlay_is_drawn_from_the_result_sets_own_values()
    {
        double[] closes = Bars.Select(b => b.Close).ToArray();
        double[] ema = ComputeEma(closes, 10);
        var overlay = new OverlaySeries("ema", ema);

        ChartSurface surface = BuildSurface(new[] { overlay });
        PaneSurface pane = surface.Panes[1];

        Assert.NotEmpty(pane.OverlayLines);

        // Every drawn point is the result set's own value - no smoothing,
        // no resampling.
        var drawn = new List<float>();
        foreach (LineSegment segment in pane.OverlayLines)
        {
            drawn.Add(segment.Y1);
            drawn.Add(segment.Y2);
        }

        foreach (float value in drawn)
        {
            Assert.Contains(ema, candidate => Math.Abs(candidate - value) < 1e-5);
        }
    }

    [Fact]
    public void Nothing_is_drawn_during_the_result_sets_warm_up_region()
    {
        double[] closes = Bars.Select(b => b.Close).ToArray();
        double[] ema = ComputeEma(closes, 10);

        int warmUp = 0;
        while (warmUp < ema.Length && double.IsNaN(ema[warmUp]))
        {
            warmUp++;
        }

        Assert.True(warmUp > 0, "the fixture's result set has no warm-up region");

        ChartSurface surface = BuildSurface(new[] { new OverlaySeries("ema", ema) });
        PaneSurface main = surface.Panes[0];
        PaneSurface pane = surface.Panes[1];

        Assert.NotEmpty(pane.OverlayLines);

        // The first drawn point is the first value after the warm-up
        // region, on its own bar: nothing is drawn before it, and the
        // value drawn there is the result set's own value for that bar.
        CandleShape firstBar = main.Candles[warmUp];
        LineSegment first = pane.OverlayLines[0];
        Assert.Equal(firstBar.BodyLeft, first.X1, 5);
        Assert.Equal((float)ema[warmUp], first.Y1, 5);

        foreach (LineSegment segment in pane.OverlayLines)
        {
            Assert.False(float.IsNaN(segment.Y1));
            Assert.False(float.IsNaN(segment.Y2));
        }
    }

    [Fact]
    public void The_two_panes_line_their_series_up_at_the_same_horizontal_positions()
    {
        double[] closes = Bars.Select(b => b.Close).ToArray();
        double[] ema = ComputeEma(closes, 10);

        ChartSurface surface = BuildSurface(new[] { new OverlaySeries("ema", ema) });
        PaneSurface main = surface.Panes[0];
        PaneSurface sub = surface.Panes[1];

        // The panes share the horizontal scale and the left margin.
        float[] mainElements = main.Transform.DrawingSpaceTransform.Elements;
        float[] subElements = sub.Transform.DrawingSpaceTransform.Elements;
        Assert.Equal(mainElements[0], subElements[0], 5);
        Assert.Equal(mainElements[4], subElements[4], 5);
        Assert.Equal(main.PlotArea.X, sub.PlotArea.X, 5);

        // The candles of the main pane and the overlay of the sub pane sit
        // on the same item pitch: the candle's body starts at the item's
        // left edge, and the overlay's segment starts at that same edge.
        CandleShape candle = main.Candles[12];
        LineSegment segment = sub.OverlayLines.First(s => s.X1 >= candle.BodyLeft);
        Assert.Equal(candle.BodyLeft, segment.X1, 5);

        // The overlay is index-based and never supplies the pane's time
        // source: its pane's X labels are the bar indices, while the
        // price pane's are the bars' own date-times.
        Assert.NotEmpty(main.XTicks);
        Assert.NotEmpty(sub.XTicks);
        Assert.Equal("0", sub.XTicks[0].Label);
        Assert.Equal("27/12/2010 14:40", main.XTicks[0].Label);
    }

    [Fact]
    public void The_panes_pixels_differ_with_and_without_the_overlay()
    {
        double[] closes = Bars.Select(b => b.Close).ToArray();
        double[] ema = ComputeEma(closes, 10);

        var options = new RenderOptions
        {
            Width = 640,
            Height = 480,
            FirstBar = 0,
            BarCount = Bars.Count,
            SubPaneHeight = 200,
        };

        using SKBitmap without = HeadlessChartRenderer.Render(Bars, options);

        var withOptions = options with { Overlays = new[] { new OverlaySeries("ema", ema) } };
        using SKBitmap with = HeadlessChartRenderer.Render(Bars, withOptions);

        int different = 0;
        for (int y = 0; y < without.Height; y++)
        {
            for (int x = 0; x < without.Width; x++)
            {
                if (without.GetPixel(x, y) != with.GetPixel(x, y))
                {
                    different++;
                }
            }
        }

        Assert.True(different > 0, "the overlay drew nothing - the pane's pixels are identical");

        // Each result set keeps its own colour: the palette gives every
        // overlay its own entry, and that entry's colour reaches the
        // pixels.
        Assert.NotEqual(HeadlessChartRenderer.OverlayColour("other"), HeadlessChartRenderer.OverlayColour("ema"));

        SKColor overlayColour = HeadlessChartRenderer.OverlayColour("ema");
        int painted = 0;
        for (int y = 0; y < with.Height; y++)
        {
            for (int x = 0; x < with.Width; x++)
            {
                if (with.GetPixel(x, y) == overlayColour)
                {
                    painted++;
                }
            }
        }

        Assert.True(painted > 0, "the overlay's own colour was never painted");
    }
}
