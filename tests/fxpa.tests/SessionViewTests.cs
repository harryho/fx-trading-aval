using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The moves of the session's view, on the bundled history and with no
/// window: a drag, a wheel step, the menu's zoom and a plot that changes
/// size. Each one that changes the bars in view leaves the prices on those
/// bars; a zoom of the prices alone is the trader's and stays.
/// </summary>
public class SessionViewTests
{
    private static readonly GestureModifiers Plain = new(Control: false, Shift: false);
    private static readonly GestureModifiers WithControl = new(Control: true, Shift: false);
    private static readonly GestureModifiers WithShift = new(Control: false, Shift: true);
    private static readonly GestureModifiers WithBoth = new(Control: true, Shift: true);

    /// <summary>
    /// The session painted once at a chart's size and fitted. The sizes
    /// are the chart's in the trader's window: 720 by 539 in the 1024 by
    /// 640 window, 1616 by 939 in the 1920 by 1040 one, 496 by 499 in the
    /// 800 by 600 one.
    /// </summary>
    private static AnalysisSession Fitted(int width = 720, int height = 539)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        // These facts are of the view's own arithmetic, from the plot's
        // one edge to the other: the room the chart shift keeps at the
        // end has facts of its own.
        session.SetChartShift(false);
        session.LoadBars(DrawingFixture.BundledBars());
        var host = new ChartHostBinding();
        host.Bind(session, height);
        DrawingFixture.Paint(session, out _, width, height).Dispose();
        Assert.True(session.ApplyFit(host.Binding!));
        return session;
    }

    private static Pt InPlot(AnalysisSession session, float across, float down)
    {
        PixelRect plot = session.View.PlotArea;
        return new Pt(plot.X + plot.Width * across, plot.Y + plot.Height * down);
    }

    /// <summary>The bars the plot shows, the end exclusive, to the nearest bar.</summary>
    private static (int First, int End) BarsInView(AnalysisSession session)
    {
        ChartViewState view = session.View;
        RectF window = view.DrawingSpaceWindow();
        RectF limit = view.DisplayLimit;
        return (
            (int)Math.Round(Math.Max(window.X, limit.X) / view.Pitch),
            (int)Math.Round(Math.Min(window.Right, limit.Right) / view.Pitch));
    }

    /// <summary>
    /// The plot's prices are the range of the bars it shows, by the rule
    /// the display limit is built with and the bars the fit counts.
    /// </summary>
    private static void AssertPricesAreTheBarsInView(AnalysisSession session)
    {
        ChartViewState view = session.View;
        RectF window = view.DrawingSpaceWindow();
        RectF limit = view.DisplayLimit;
        int first = (int)(Math.Max(window.X, limit.X) / view.Pitch);
        int end = (int)(Math.Min(window.Right, limit.Right) / view.Pitch);

        float low = float.MaxValue;
        float high = float.MinValue;
        var run = session.Bars.Skip(first).Take(end - first).ToList();
        ChartScale.GetSingleSeriesMinMax(
            new ValueSeries("high", run.Select(bar => (float)bar.High).ToArray()), null, null, ref low, ref high);
        ChartScale.GetSingleSeriesMinMax(
            new ValueSeries("low", run.Select(bar => (float)bar.Low).ToArray()), null, null, ref low, ref high);

        Assert.InRange(window.Y, low - 0.00002f, low + 0.00002f);
        Assert.InRange(window.Top, high - 0.00002f, high + 0.00002f);
    }

    [Fact]
    public void A_drag_pans_the_view_and_the_prices_follow_the_bars_it_brings_in()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        RectF fitted = view.DrawingSpaceWindow();
        Assert.Equal((2638, 3300), BarsInView(session));

        session.DragView(new Pt(360f, 40f), free: false);

        // 360 pixels at a pixel a bar. The drag's vertical part does not
        // last: the prices are those of the bars now in view, which reach
        // lower than the newest bars did.
        Assert.Equal((2278, 2940), BarsInView(session));
        AssertPricesAreTheBarsInView(session);
        Assert.True(view.DrawingSpaceWindow().Y < fitted.Y - 0.005f, "the prices in view are still the newest bars'");
    }

    [Fact]
    public void A_drag_past_the_newest_bar_is_refused_unless_it_is_a_free_one()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        float pan = view.ViewPan;

        // The fitted view ends at the newest bar and nothing lies beyond.
        session.DragView(new Pt(-200f, 0f), free: false);

        Assert.Equal(pan, view.ViewPan, 2);
        Assert.True(view.EndsAtTheLimit);

        // A free drag is the trader's own, and goes where the trader takes it.
        session.DragView(new Pt(-200f, 0f), free: true);

        Assert.Equal(pan - 200f, view.ViewPan, 2);
        Assert.False(view.EndsAtTheLimit);
        AssertPricesAreTheBarsInView(session);
    }

    [Fact]
    public void A_plain_wheel_step_pans_and_the_prices_follow()
    {
        AnalysisSession session = Fitted();

        Assert.True(session.WheelView(-3f, Plain, InPlot(session, 0.5f, 0.5f)));

        // Three notches toward the older bars, 120 pixels each.
        Assert.Equal((2278, 2940), BarsInView(session));
        AssertPricesAreTheBarsInView(session);
    }

    [Fact]
    public void A_step_with_control_held_zooms_across_and_the_prices_follow()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        Pt over = InPlot(session, 0.5f, 0.5f);
        session.WheelView(-3f, Plain, over);
        RectF wide = view.DrawingSpaceWindow();
        float zoom = view.ViewZoom;

        Assert.True(session.WheelView(1f, WithControl, over));

        // Fewer bars from the same left edge, and the prices are theirs:
        // a narrower range than the wider stretch had.
        RectF closer = view.DrawingSpaceWindow();
        Assert.Equal(zoom * 1.12f, view.ViewZoom, 5);
        Assert.Equal(wide.X, closer.X, 1);
        AssertPricesAreTheBarsInView(session);
        Assert.True(closer.Height < wide.Height - 0.004f, "the prices in view are still the wider stretch's");
    }

    [Fact]
    public void A_step_with_control_and_shift_held_zooms_about_the_pointer_and_the_prices_follow()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        session.WheelView(-3f, Plain, InPlot(session, 0.5f, 0.5f));
        float zoom = view.ViewZoom;
        Pt pointer = InPlot(session, 0.25f, 0.5f);
        float under = view.DrawingPointAt(pointer).X;

        Assert.True(session.WheelView(1f, WithBoth, pointer));

        // The bar under the pointer stays under it. The step's vertical
        // half does not last: the prices are those of the bars in view.
        Assert.Equal(zoom * 1.12f, view.ViewZoom, 5);
        Assert.Equal(under, view.DrawingPointAt(pointer).X, 1);
        AssertPricesAreTheBarsInView(session);
    }

    [Fact]
    public void A_step_with_shift_held_zooms_the_prices_alone_and_they_stay_through_a_step_across_until_a_fit()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        Pt over = InPlot(session, 0.5f, 0.5f);
        RectF fitted = view.DrawingSpaceWindow();

        Assert.True(session.WheelView(1f, WithShift, over));

        // The trader's own zoom of the prices: the same bars, and a
        // range no fit has taken back.
        RectF zoomed = view.DrawingSpaceWindow();
        Assert.Equal(fitted.Height / 1.12f, zoomed.Height, 5);
        Assert.Equal(fitted.X, zoomed.X, 2);
        Assert.Equal(fitted.Width, zoomed.Width, 2);

        // A step that moves the bars across keeps them, as a scale the
        // trader fixed does; a fit gives them back to the bars in view.
        Assert.True(session.WheelView(-1f, Plain, over));
        RectF panned = view.DrawingSpaceWindow();
        Assert.NotEqual(zoomed.X, panned.X);
        Assert.Equal(zoomed.Y, panned.Y, 5);
        Assert.Equal(zoomed.Top, panned.Top, 5);

        session.FitPrices();
        AssertPricesAreTheBarsInView(session);
    }

    [Fact]
    public void At_the_newest_bar_a_step_with_control_held_keeps_it_and_one_with_shift_as_well_keeps_the_pointers_bar()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        Assert.True(view.EndsAtTheLimit);

        // Control: the zoom with no centre of the trader's choosing. The
        // view ends at the newest bar after it, as it did before.
        Assert.True(session.WheelView(2f, WithControl, InPlot(session, 0.5f, 0.5f)));

        Assert.Equal(0.125f * 1.24f, view.ViewZoom, 5);
        Assert.True(view.EndsAtTheLimit);
        AssertPricesAreTheBarsInView(session);

        // Control and Shift: the zoom about the pointer. The bar under
        // it stays there, and the newest bars leave by the right edge.
        Pt pointer = InPlot(session, 0.25f, 0.5f);
        float under = view.DrawingPointAt(pointer).X;

        Assert.True(session.WheelView(2f, WithBoth, pointer));

        Assert.Equal(under, view.DrawingPointAt(pointer).X, 1);
        Assert.False(view.EndsAtTheLimit);
        AssertPricesAreTheBarsInView(session);
    }

    [Fact]
    public void A_wheel_step_outside_the_plot_is_no_move_of_the_view()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        (float, float, float, float) before = (view.ViewZoom, view.ViewPan, view.ViewZoomY, view.ViewPanY);
        var onThePriceAxis = new Pt(view.PlotArea.X - 10f, view.PlotArea.Y + 50f);

        Assert.False(session.WheelView(1f, WithControl, onThePriceAxis));
        Assert.False(session.WheelView(-1f, Plain, onThePriceAxis));

        Assert.Equal(before, (view.ViewZoom, view.ViewPan, view.ViewZoomY, view.ViewPanY));
    }

    [Fact]
    public void The_sessions_zoom_keeps_the_newest_bars_of_a_fitted_view_and_the_prices_follow()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        RectF fitted = view.DrawingSpaceWindow();

        session.ZoomView(new Pt(fitted.X, fitted.Top), 2f);

        // Two pixels a bar: the newer half of the 662 bars, ending at the
        // newest, under a narrower range of prices.
        RectF closer = view.DrawingSpaceWindow();
        Assert.Equal(0.25f, view.ViewZoom, 5);
        Assert.True(view.EndsAtTheLimit);
        Assert.Equal(3300, BarsInView(session).End);
        Assert.InRange(BarsInView(session).First, 2969, 2970);
        AssertPricesAreTheBarsInView(session);
        Assert.True(closer.Height < fitted.Height - 0.01f, "the prices in view are still the wider stretch's");

        // Out again it is the fitted view.
        session.ZoomView(new Pt(closer.X, closer.Top), 0.5f);

        Assert.Equal((2638, 3300), BarsInView(session));
        Assert.InRange(view.DrawingSpaceWindow().Y, fitted.Y - 0.00002f, fitted.Y + 0.00002f);
        Assert.InRange(view.DrawingSpaceWindow().Top, fitted.Top - 0.00002f, fitted.Top + 0.00002f);
    }

    [Fact]
    public void A_plot_made_too_narrow_for_its_bars_keeps_the_prices_on_the_bars_it_still_shows()
    {
        // The chart of the 1920 by 1040 window: 1558 bars at a pixel each.
        AnalysisSession session = Fitted(1616, 939);
        ChartViewState view = session.View;
        Assert.Equal(1558f, view.PlotArea.Width);
        Assert.Equal((1742, 3300), BarsInView(session));

        // The charts of the 1024 by 640 and the 800 by 600 windows. The
        // scale is at its floor, so each narrower plot keeps the newest
        // of its bars and lets the oldest go - and the prices are those
        // of the bars it keeps.
        foreach ((int width, int height, int first) in new[] { (720, 539, 2638), (496, 499, 2862) })
        {
            DrawingFixture.Paint(session, out _, width, height).Dispose();

            Assert.Equal((first, 3300), BarsInView(session));
            AssertPricesAreTheBarsInView(session);
        }

        // Wide again, the plot shows those 438 bars spread wider, under
        // the prices they had.
        RectF small = view.DrawingSpaceWindow();
        DrawingFixture.Paint(session, out _, 1616, 939).Dispose();

        RectF large = view.DrawingSpaceWindow();
        Assert.Equal(1558f, view.PlotArea.Width);
        Assert.Equal((2862, 3300), BarsInView(session));
        Assert.Equal(small.Y, large.Y, 4);
        Assert.Equal(small.Top, large.Top, 4);
    }

    [Fact]
    public void A_plot_that_changes_size_and_keeps_its_bars_keeps_the_prices_the_trader_set()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        session.WheelView(1f, WithShift, InPlot(session, 0.5f, 0.5f));
        RectF zoomed = view.DrawingSpaceWindow();

        // A larger plot shows the same bars spread wider: nothing has
        // changed that the prices should follow.
        DrawingFixture.Paint(session, out _, 1616, 939).Dispose();

        RectF larger = view.DrawingSpaceWindow();
        Assert.Equal((2638, 3300), BarsInView(session));
        Assert.Equal(zoomed.Y, larger.Y, 4);
        Assert.Equal(zoomed.Top, larger.Top, 4);

        // A plot too narrow for those bars lets the oldest go, and the
        // prices are fitted to the bars it keeps.
        DrawingFixture.Paint(session, out _, 496, 499).Dispose();

        Assert.Equal((2862, 3300), BarsInView(session));
        AssertPricesAreTheBarsInView(session);
    }

    [Fact]
    public void The_sessions_sync_takes_the_geometry_and_answers_whether_the_view_followed()
    {
        AnalysisSession session = Fitted();
        ChartViewState view = session.View;
        PixelRect plot = view.PlotArea;
        RectF limit = view.DisplayLimit;

        // The geometry it already has is no change.
        Assert.False(session.SyncView(plot, limit));

        var wider = new PixelRect(plot.X, plot.Y, plot.Width + 100f, plot.Height);
        Assert.True(session.SyncView(wider, limit));
        Assert.Equal(wider, view.PlotArea);
        Assert.Equal((2638, 3300), BarsInView(session));

        // A view's first geometry is taken and is no follow: nothing is
        // fitted to it before the fit the session owes is applied.
        var unpainted = new AnalysisSession(Symbol.GBPUSD);
        unpainted.LoadBars(DrawingFixture.BundledBars());
        ChartViewState first = unpainted.View;
        (float, float) prices = (first.ViewZoomY, first.ViewPanY);

        Assert.False(unpainted.SyncView(plot, limit));
        Assert.Equal(plot, first.PlotArea);
        Assert.Equal(prices, (first.ViewZoomY, first.ViewPanY));
    }
}
