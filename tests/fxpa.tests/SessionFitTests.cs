using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The prices a fitted view shows, on the bundled history and with no
/// chart host: the range of the bars in view by the rule the display limit
/// is built with, widened to take in a segment, a retracement or a text
/// that stands among those bars - and by nothing else.
/// </summary>
public class SessionFitTests
{
    private const int ChartWidth = 720;
    private const int ChartHeight = 539;

    private static AnalysisSession Bundled(out ChartHostBinding host)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        host = new ChartHostBinding();
        host.Bind(session, ChartHeight);

        // One paint, so the view carries the geometry the fit works on.
        DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        return session;
    }

    /// <summary>The range the series rule gives a run of bars, the end exclusive.</summary>
    private static (float Low, float High) RangeOf(IReadOnlyList<Bar> bars, int first, int end)
    {
        float min = float.MaxValue;
        float max = float.MinValue;
        var run = bars.Skip(first).Take(end - first).ToList();
        ChartScale.GetSingleSeriesMinMax(
            new ValueSeries("high", run.Select(bar => (float)bar.High).ToArray()), null, null, ref min, ref max);
        ChartScale.GetSingleSeriesMinMax(
            new ValueSeries("low", run.Select(bar => (float)bar.Low).ToArray()), null, null, ref min, ref max);
        return (min, max);
    }

    private static void AssertNear(float expected, float actual)
        => Assert.InRange(actual, expected - 0.00002f, expected + 0.00002f);

    [Fact]
    public void The_fit_scales_the_prices_to_the_bars_in_view()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);

        ChartViewState view = session.View;
        RectF window = view.DrawingSpaceWindow();
        RectF limit = view.DisplayLimit;

        // The plot's bottom and top are the range the series rule gives
        // the bars in view, which is narrower than the whole series'.
        int first = (int)(window.X / view.Pitch);
        int end = (int)(window.Right / view.Pitch);
        (float low, float high) = RangeOf(session.Bars, first, end);
        AssertNear(low, window.Y);
        AssertNear(high, window.Top);
        Assert.True(window.Height < limit.Height * 0.9f, "the prices in view are the whole series' range");

        // The plot is 677 pixels wide, so those bars are the newest 677
        // of 3,300.
        Assert.Equal(3300 - 677, first);
        Assert.Equal(3300, end);

        // Every bar in view is inside it, and they fill it: the lowest low
        // and the highest high are each within a quarter of its height of
        // an edge.
        double lowest = session.Bars.Skip(first).Min(bar => bar.Low);
        double highest = session.Bars.Skip(first).Max(bar => bar.High);
        Assert.True(lowest >= window.Y && highest <= window.Top);
        Assert.True(lowest - window.Y < window.Height * 0.25f);
        Assert.True(window.Top - highest < window.Height * 0.25f);
    }

    [Fact]
    public void A_segment_and_a_text_among_the_bars_in_view_widen_the_fitted_prices_and_no_other_drawing_does()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        float bottom = limit.Y;
        float height = limit.Height;

        // Before the fit the view is at rest: eight pixels a bar, the whole
        // series' prices on the plot. Panned to the series' end it shows
        // the newest bars, which the fit will keep in view.
        view.Pan(new Pt(-(limit.Right - view.PlotArea.Width), 0f), applySpaceLimit: false);
        float newest = limit.Right - 300f;
        Pt At(float x, float up) => view.PixelAt(new Pt(x, bottom + height * up));

        // Among those bars: a segment that dips to a tenth of the way up
        // the whole range, and a text nearly at its top.
        DrawingFixture.Build(session, DrawingKind.Segment, At(newest, 0.10f), At(newest + 200f, 0.40f));
        Assert.True(session.Drawings.Arm(DrawingKind.Text));
        session.Drawings.TextTyped("note");
        session.Drawings.KeyPressed(DrawingKey.Enter);
        session.Drawings.PointerPressed(At(newest + 100f, 0.97f), 1);
        session.Drawings.PointerReleased();

        // Lower still, and counted by nothing: a horizontal line, an
        // endless line, and - back at the series' start - a segment the
        // fitted view will not hold.
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, At(newest, 0.02f));
        DrawingFixture.Build(session, DrawingKind.Line, At(newest, 0.04f), At(newest + 200f, 0.05f));
        view.Pan(new Pt(limit.Right - view.PlotArea.Width, 0f), applySpaceLimit: false);
        DrawingFixture.Build(session, DrawingKind.Segment, At(100f, 0.03f), At(300f, 0.06f));
        Assert.Equal(5, session.Drawings.Count);

        session.ApplyFit(host.Binding!);

        RectF window = view.DrawingSpaceWindow();
        int first = (int)(window.X / view.Pitch);
        (float low, float high) = RangeOf(session.Bars, first, session.Bars.Count);
        IReadOnlyList<DrawingPlacement> placed = session.Drawings.Placements();
        float segmentLow = Math.Min(placed[0].Points[0].Y, placed[0].Points[1].Y);
        float textAt = placed[1].Points[0].Y;

        // The fitted prices reach exactly as far as each of the two that
        // count, and both lie outside the bars' own range.
        AssertNear(segmentLow, window.Y);
        AssertNear(textAt, window.Top);
        Assert.True(segmentLow < low && textAt > high, "the segment and the text lie inside the range of the bars in view");
    }

    [Fact]
    public void The_price_range_of_a_run_of_bars_is_the_display_limits_rule_over_that_run()
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>
        {
            new(start, 10d, 12d, 9d, 11d, 0d),
            new(start.AddMinutes(1), 11d, 14d, 10d, 13d, 0d),
            new(start.AddMinutes(2), 13d, 20d, 12d, 19d, 0d),
            new(start.AddMinutes(3), 19d, 30d, 1d, 25d, 0d),
        };

        // The second and the third bar: the end is exclusive, so the
        // fourth, with its extremes, is not counted. Highs 14 to 20, with
        // their headroom 13.4 to 20.6; then the lows, 10 to 12, and the
        // headroom of the whole: 8.94 to 21.66.
        Assert.True(ChartScale.TryPriceRange(bars, 1, 3, out float min, out float max));
        Assert.Equal(8.94f, min, 3);
        Assert.Equal(21.66f, max, 3);

        // A run that holds no bar has no range.
        Assert.False(ChartScale.TryPriceRange(bars, 2, 2, out _, out _));
        Assert.False(ChartScale.TryPriceRange(new List<Bar>(), 0, 4, out _, out _));

        // Over every bar it is the price pane's own display limit, to the
        // bit: one rule, two users.
        AnalysisSession session = Bundled(out _);
        Assert.True(ChartScale.TryPriceRange(session.Bars, 0, session.Bars.Count, out float low, out float high));
        Assert.Equal(session.View.DisplayLimit.Y, low);
        Assert.Equal(session.View.DisplayLimit.Height, high - low);
    }

    [Fact]
    public void The_sessions_fit_run_again_lands_on_the_view_it_opened_with()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        (float Zoom, float Pan, float ZoomY, float PanY) opening =
            (view.ViewZoom, view.ViewPan, view.ViewZoomY, view.ViewPanY);

        view.Zoom(new Pt(view.DrawingSpaceWindow().X, 0f), 3f);
        view.Pan(new Pt(120f, 45f), applySpaceLimit: false);
        Assert.NotEqual(opening.Zoom, view.ViewZoom);

        // No fit is owed, so nothing is applied on a host's behalf; run
        // outright, the fit is the opening view again.
        Assert.False(session.ApplyFit(host.Binding!));
        session.FitView();

        Assert.Equal(opening.Zoom, view.ViewZoom, 5);
        Assert.Equal(opening.Pan, view.ViewPan, 2);
        Assert.Equal(opening.ZoomY, view.ViewZoomY, 4);
        Assert.Equal(opening.PanY, view.ViewPanY, 1);
    }

    [Fact]
    public void The_price_fit_alone_follows_the_bars_a_pan_brings_into_view()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        float zoom = view.ViewZoom;

        // One plot's width toward the older bars: other bars, under the
        // prices the fit left.
        view.Pan(new Pt(view.PlotArea.Width, 0f), applySpaceLimit: true);
        RectF panned = view.DrawingSpaceWindow();
        int first = (int)(panned.X / view.Pitch);
        int end = (int)(panned.Right / view.Pitch);
        Assert.Equal(3300 - 677 - 677, first);
        (float low, float high) = RangeOf(session.Bars, first, end);
        Assert.True(Math.Abs(panned.Y - low) > 0.001f, "the pan alone already left the prices on the bars in view");

        session.FitPrices();

        // The prices are those bars' now, and the view has not moved
        // across: the same scale, the same bars.
        RectF window = view.DrawingSpaceWindow();
        AssertNear(low, window.Y);
        AssertNear(high, window.Top);
        Assert.Equal(zoom, view.ViewZoom);
        Assert.Equal(panned.X, window.X, 2);
        Assert.Equal(panned.Right, window.Right, 2);
    }

    [Fact]
    public void A_retracement_among_the_bars_in_view_widens_the_fitted_prices_and_one_still_being_built_does_not()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF fitted = view.DrawingSpaceWindow();
        float across = fitted.X + fitted.Width / 2f;
        float middle = fitted.Y + fitted.Height / 2f;

        // Zoomed out, the plot shows prices under the bars in view, and a
        // retracement is drawn from the middle down into them.
        view.ZoomVertical(new Pt(0f, middle), 0.5f);
        RectF wide = view.DrawingSpaceWindow();
        DrawingFixture.Build(
            session,
            DrawingKind.FibonacciRetracement,
            view.PixelAt(new Pt(across, middle)),
            view.PixelAt(new Pt(across + 400f, wide.Y + wide.Height * 0.15f)));
        float foot = session.Drawings.Placements()[0].Points.Min(point => point.Y);
        Assert.True(foot < fitted.Y, "the retracement's foot is inside the range of the bars in view");

        session.FitView();
        AssertNear(foot, view.DrawingSpaceWindow().Y);

        // A segment begun among the bars, its open end following the
        // pointer down past the retracement's foot, is no drawing yet and
        // moves nothing.
        view.ZoomVertical(new Pt(0f, middle), 0.5f);
        RectF wider = view.DrawingSpaceWindow();
        Assert.True(session.Drawings.Arm(DrawingKind.Segment));
        session.Drawings.PointerPressed(view.PixelAt(new Pt(across + 600f, middle)), 1);
        session.Drawings.PointerReleased();
        session.Drawings.PointerMoved(view.PixelAt(new Pt(across + 800f, wider.Y + wider.Height * 0.05f)));
        DrawingPlacement begun = session.Drawings.Placements()[1];
        Assert.True(begun.Building && begun.Points.Count == 2 && begun.Points[1].Y < foot);

        session.FitView();
        AssertNear(foot, view.DrawingSpaceWindow().Y);
    }

    [Fact]
    public void A_drawing_wholly_above_or_wholly_below_every_price_of_the_series_does_not_widen_the_fitted_prices()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();
        float across = fitted.X + fitted.Width / 2f;

        // Zoomed far out, the plot shows prices the series never had,
        // above its highest and below its lowest.
        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.1f);
        RectF wide = view.DrawingSpaceWindow();
        Assert.True(wide.Y < limit.Y - 0.05f && wide.Top > limit.Top + 0.05f);

        // Among the bars in view, a segment drawn wholly under them and a
        // text placed wholly over them.
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            view.PixelAt(new Pt(across, limit.Y - 0.04f)),
            view.PixelAt(new Pt(across + 400f, limit.Y - 0.01f)));
        Assert.True(session.Drawings.Arm(DrawingKind.Text));
        session.Drawings.TextTyped("note");
        session.Drawings.KeyPressed(DrawingKey.Enter);
        session.Drawings.PointerPressed(view.PixelAt(new Pt(across + 200f, limit.Top + 0.03f)), 1);
        session.Drawings.PointerReleased();

        IReadOnlyList<DrawingPlacement> placed = session.Drawings.Placements();
        Assert.Equal(2, placed.Count);
        Assert.True(placed[0].Points.Max(point => point.Y) < limit.Y, "the segment reaches the series' own prices");
        Assert.True(placed[1].Points[0].Y > limit.Top, "the text is not above the series' own prices");

        session.FitView();

        // The fitted prices are the bars' own range, as they were with
        // no drawing: taking either in would flatten the chart.
        RectF window = view.DrawingSpaceWindow();
        AssertNear(fitted.Y, window.Y);
        AssertNear(fitted.Top, window.Top);
    }
}
