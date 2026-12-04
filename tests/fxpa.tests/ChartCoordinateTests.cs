using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Ported contract tests for the chart coordinate mapping. Source of
/// truth: fx-trading-dotnet tests/fxpa.tests/ChartCoordinateTests.cs at
/// commit 4e978927f7075e371a4cdc00186358b5e8e5efc2. System.Drawing types
/// are re-hosted on the core's Pt/Matrix2x3/ChartTransform; every expected
/// value below is ported unchanged.
/// </summary>
public class ChartCoordinateTests
{
    private static List<Bar> Bars()
    {
        var close = new double[] { 1.0, 2.0, 3.0, 4.0, 5.0 };
        var high = new double[] { 1.1, 2.1, 3.1, 4.1, 5.1 };
        var low = new double[] { 0.9, 1.9, 2.9, 3.9, 4.9 };
        var volume = new double[] { 10, 20, 30, 40, 50 };
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>();
        for (int i = 0; i < close.Length; i++)
        {
            bars.Add(new Bar(start.AddMinutes(i), close[i], high[i], low[i], close[i], volume[i]));
        }

        return bars;
    }

    private static int GetBarIndexAtTime(List<Bar> units, DateTime time)
        => units.FindIndex(b => b.Time >= time);

    // ---------------------------------------------------------------
    // time -> bar index
    // ---------------------------------------------------------------

    [Fact]
    public void Exact_time_maps_to_its_bar()
    {
        var bars = Bars();

        Assert.Equal(0, GetBarIndexAtTime(bars, new DateTime(2010, 12, 27, 14, 40, 0)));
        Assert.Equal(4, GetBarIndexAtTime(bars, new DateTime(2010, 12, 27, 14, 44, 0)));
    }

    [Fact]
    public void Time_between_bars_maps_to_the_next_bar()
    {
        var bars = Bars();

        // 14:41:30 falls between bar 1 (14:41) and bar 2 (14:42); the
        // contract is "first bar at or after the requested time".
        Assert.Equal(2, GetBarIndexAtTime(bars, new DateTime(2010, 12, 27, 14, 41, 30)));
    }

    [Fact]
    public void Time_outside_the_data_range_has_no_bar()
    {
        var bars = Bars();

        // Contract is "first bar at or after the requested time", so a
        // time before the data clamps to the first bar rather than
        // reporting "not found". Only a time past the last bar yields -1.
        Assert.Equal(0, GetBarIndexAtTime(bars, new DateTime(2000, 1, 1, 0, 0, 0)));
        Assert.Equal(-1, GetBarIndexAtTime(bars, new DateTime(2020, 1, 1, 0, 0, 0)));
    }

    // ---------------------------------------------------------------
    // pixel space <-> drawing space
    // ---------------------------------------------------------------

    [Fact]
    public void Default_transform_flips_the_y_axis()
    {
        var wrapper = new ChartTransform();
        var elements = wrapper.DrawingSpaceTransform.Elements;

        // The constructor scales Y by -1: painting goes top to bottom,
        // while charts grow bottom up. X is untouched.
        Assert.Equal(1f, elements[0], 5);  // x scale
        Assert.Equal(-1f, elements[3], 5); // y scale - flipped!
        Assert.Equal(0f, elements[4], 5);  // x translate
        Assert.Equal(0f, elements[5], 5);  // y translate
    }

    [Fact]
    public void Pixel_and_drawing_space_round_trip_to_each_other()
    {
        var wrapper = new ChartTransform();
        wrapper.ScaleDrawingSpaceTransform(7f, 0.4f);
        wrapper.TranslateDrawingSpaceTransform(123f, -55f);

        foreach (var point in new[]
                 {
                     new Pt(0f, 0f),
                     new Pt(1f, 100.5f),
                     new Pt(-30.25f, 7f),
                     new Pt(640f, 480f),
                 })
        {
            Pt drawing = wrapper.ActualSpaceToDrawingSpace(point, true);
            Pt actual = wrapper.DrawingSpaceToActualSpace(drawing, true);

            Assert.Equal(point.X, actual.X, 3);
            Assert.Equal(point.Y, actual.Y, 3);
        }
    }

    [Fact]
    public void One_drawing_unit_is_zoom_times_one_pixel()
    {
        var wrapper = new ChartTransform();

        // At zoom 1, one bar spans one pixel.
        Pt zero = wrapper.DrawingSpaceToActualSpace(new Pt(0f, 0f), true);
        Pt oneBar = wrapper.DrawingSpaceToActualSpace(new Pt(1f, 0f), true);
        Assert.Equal(1f, oneBar.X - zero.X, 5);

        // Zoom in by 10: the same bar now spans ten pixels. Y is unaffected.
        wrapper.ScaleDrawingSpaceTransform(10f, 1f);
        zero = wrapper.DrawingSpaceToActualSpace(new Pt(0f, 0f), true);
        oneBar = wrapper.DrawingSpaceToActualSpace(new Pt(1f, 0f), true);
        Assert.Equal(10f, oneBar.X - zero.X, 4);
        Assert.Equal(0f, oneBar.Y - zero.Y, 5);
    }

    [Fact]
    public void Bar_index_n_paints_at_pixel_offset_n_times_bar_width()
    {
        // Default (Prepend) order: a pan applied before a zoom stays in
        // pixels - pixel = pan + zoom * bar. This is the composition the
        // chart's own zoom/pan handlers use.
        const float barWidth = 8f;
        var wrapper = new ChartTransform();
        wrapper.TranslateDrawingSpaceTransform(100f, 0f); // pan so bar 0 starts at pixel 100
        wrapper.ScaleDrawingSpaceTransform(barWidth, 1f); // default order: Prepend

        Pt bar3 = wrapper.DrawingSpaceToActualSpace(new Pt(3f, 0f), true);
        Assert.Equal(124f, bar3.X, 4);
    }

    [Fact]
    public void Append_order_puts_the_scale_outside_the_pan()
    {
        // Contrast for the test above: with Append, the new scale is
        // applied after the accumulated transform, so the pan offset is
        // magnified by the zoom: pixel = zoom * (bar + pan). Recorded to
        // lock the semantics of the two orders.
        const float barWidth = 8f;
        var wrapper = new ChartTransform();
        wrapper.TranslateDrawingSpaceTransform(100f, 0f);
        wrapper.ScaleDrawingSpaceTransform(barWidth, 1f, TransformOrder.Append);

        Pt bar3 = wrapper.DrawingSpaceToActualSpace(new Pt(3f, 0f), true);
        Assert.Equal(barWidth * (3f + 100f), bar3.X, 4); // 824
    }

    [Fact]
    public void Vector_mode_ignores_translation()
    {
        var wrapper = new ChartTransform();
        wrapper.ScaleDrawingSpaceTransform(5f, 5f);
        wrapper.TranslateDrawingSpaceTransform(1000f, 2000f);

        // Vector mode transforms only direction and length - used for
        // measuring distances, not placing points. The Y component keeps
        // the constructor's downward flip: (1,1) maps to (5,-5).
        Pt vector = wrapper.DrawingSpaceToActualSpace(new Pt(1f, 1f), false);
        Assert.Equal(5f, vector.X, 5);
        Assert.Equal(-5f, vector.Y, 5);
    }

    [Fact]
    public void Non_invertible_transform_yields_origin_instead_of_throwing()
    {
        var wrapper = new ChartTransform();
        wrapper.ScaleDrawingSpaceTransform(0f, 0f); // degenerate: not invertible
        Assert.False(wrapper.DrawingSpaceTransform.IsInvertible);

        Pt result = wrapper.ActualSpaceToDrawingSpace(new Pt(42f, 24f), true);
        Assert.Equal(0f, result.X, 5);
        Assert.Equal(0f, result.Y, 5);
    }

    [Fact]
    public void Sub_pane_synchronization_copies_x_but_not_y()
    {
        // The invariant behind pane alignment: every sub chart pane must
        // share the main pane's horizontal zoom and pan (so the candles
        // line up), while keeping its own vertical scale (each indicator
        // has its own price range).
        var master = new ChartTransform();
        master.ScaleDrawingSpaceTransform(13f, 2f);
        master.TranslateDrawingSpaceTransform(40f, 500f);

        var slave = new ChartTransform();
        slave.ScaleDrawingSpaceTransform(0.5f, 9f);
        slave.TranslateDrawingSpaceTransform(-17f, 3f);

        float[] slaveBefore = slave.DrawingSpaceTransform.Elements;
        slave.SynchronizeDrawingSpaceXAxis(master);
        var masterElements = master.DrawingSpaceTransform.Elements;
        var slaveElements = slave.DrawingSpaceTransform.Elements;

        // X follows the master (note: master's translate is carried in
        // already-zoomed matrix form, and the slave adopts it verbatim).
        Assert.Equal(masterElements[0], slaveElements[0], 5); // x scale copied
        Assert.Equal(masterElements[4], slaveElements[4], 5); // x translate copied

        // Y is untouched: whatever the sub pane's own vertical state was
        // (scale -9 from its y flip, translate -27 from composing its own
        // translate with that scale) survives the synchronization.
        Assert.Equal(slaveBefore[3], slaveElements[3], 5);
        Assert.Equal(slaveBefore[5], slaveElements[5], 5);
        Assert.Equal(-9f, slaveElements[3], 5);
    }
}
