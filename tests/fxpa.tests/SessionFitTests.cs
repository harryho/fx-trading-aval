using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The prices a fitted view shows, on the bundled history and with no
/// chart host: the range of the bars in view by the rule the display limit
/// is built with, widened to take in a retracement or a text that
/// stands among those bars and a segment as far as the plot shows it
/// across, none of them past the prices the series has - and by
/// nothing else. Past those prices the plot still has its grid and its
/// labels, from its top to its bottom.
/// </summary>
public class SessionFitTests
{
    private const int ChartWidth = 720;
    private const int ChartHeight = 539;

    private static AnalysisSession Bundled(out ChartHostBinding host)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        // These facts are of the view's own arithmetic, from the plot's
        // one edge to the other: the room the chart shift keeps at the
        // end has facts of its own.
        session.SetChartShift(false);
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

        // The plot is 662 pixels wide, so those bars are the newest 662
        // of 3,300.
        Assert.Equal(3300 - 662, first);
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
        DrawingFixture.Text(session, At(newest + 100f, 0.97f), "note");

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
        Assert.Equal(3300 - 662 - 662, first);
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
    public void A_segment_that_runs_out_of_the_plots_side_widens_the_fitted_prices_as_far_as_it_is_in_view_and_no_further()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();

        // Zoomed out, the plot shows the whole series' prices. A segment
        // is drawn from near the lowest of them, among the oldest bars in
        // view, up to near the highest, a hundred bars short of the
        // newest.
        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.2f);
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            view.PixelAt(new Pt(fitted.X + 50f * view.Pitch, limit.Y + limit.Height * 0.10f)),
            view.PixelAt(new Pt(limit.Right - 100f * view.Pitch, limit.Y + limit.Height * 0.97f)));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Pt foot = ends[0].Y < ends[1].Y ? ends[0] : ends[1];
        Pt head = ends[0].Y < ends[1].Y ? ends[1] : ends[0];

        // Whole in view, the segment is taken in whole, as the source
        // takes it: the prices reach down to its foot.
        session.FitView();
        AssertNear(foot.Y, view.DrawingSpaceWindow().Y);

        // Two steps of the zoom leave the newest quarter of those bars
        // in view, and the foot far beyond the plot's left side.
        session.ZoomView(default, 2f);
        session.ZoomView(default, 2f);
        RectF window = view.DrawingSpaceWindow();
        Assert.True(foot.X < window.X - 300f * view.Pitch && head.X > window.X && head.X < window.Right);

        int first = (int)(window.X / view.Pitch);
        (float low, float high) = RangeOf(session.Bars, first, session.Bars.Count);
        float atTheSide = foot.Y + (head.Y - foot.Y) * (window.X - foot.X) / (head.X - foot.X);
        Assert.True(head.Y > high && atTheSide > low, "the stretch in view does not stand over the bars in view");

        // The prices reach up to the end in view and down to the bars'
        // own lowest. The foot is not in view and no room is made for it.
        AssertNear(head.Y, window.Top);
        AssertNear(low, window.Y);
        Assert.True(foot.Y < window.Y - limit.Height * 0.2f);
    }

    [Fact]
    public void A_segment_that_leaves_the_plots_side_under_the_bars_in_view_is_followed_down_to_the_side_and_no_further()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();

        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.2f);
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            view.PixelAt(new Pt(fitted.X + 50f * view.Pitch, limit.Y + limit.Height * 0.05f)),
            view.PixelAt(new Pt(limit.Right - 100f * view.Pitch, limit.Y + limit.Height * 0.45f)));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Pt older = ends[0].X < ends[1].X ? ends[0] : ends[1];
        Pt newer = ends[0].X < ends[1].X ? ends[1] : ends[0];

        session.ZoomView(default, 2f);
        session.ZoomView(default, 2f);
        RectF window = view.DrawingSpaceWindow();
        Assert.True(older.X < window.X && newer.X > window.X && newer.X < window.Right);

        int first = (int)(window.X / view.Pitch);
        (float low, _) = RangeOf(session.Bars, first, session.Bars.Count);
        float atTheSide = older.Y + (newer.Y - older.Y) * (window.X - older.X) / (newer.X - older.X);
        Assert.True(atTheSide < low && older.Y < atTheSide - limit.Height * 0.05f, "the segment does not leave the side under the bars in view");
        AssertNear(atTheSide, window.Y);
    }

    [Fact]
    public void A_segment_whose_stretch_in_view_is_wholly_over_the_series_prices_does_not_widen_the_fitted_prices()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();

        // Zoomed far out, the plot shows prices the series never had. A
        // segment climbs from among the series' own prices, at the
        // oldest bars in view, to well over the highest of them.
        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.1f);
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            view.PixelAt(new Pt(fitted.X + 50f * view.Pitch, limit.Top - limit.Height * 0.2f)),
            view.PixelAt(new Pt(limit.Right - 100f * view.Pitch, limit.Top + limit.Height * 0.6f)));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Pt older = ends[0].X < ends[1].X ? ends[0] : ends[1];
        Pt newer = ends[0].X < ends[1].X ? ends[1] : ends[0];
        Assert.True(older.Y < limit.Top && newer.Y > limit.Top);

        session.ZoomView(default, 2f);
        session.ZoomView(default, 2f);
        RectF window = view.DrawingSpaceWindow();
        float atTheSide = older.Y + (newer.Y - older.Y) * (window.X - older.X) / (newer.X - older.X);
        Assert.True(older.X < window.X && atTheSide > limit.Top, "the stretch in view reaches the series' own prices");

        // The prices are the bars' own: what the plot would show of the
        // segment is over every price the chart has a bar for.
        int first = (int)(window.X / view.Pitch);
        (float low, float high) = RangeOf(session.Bars, first, session.Bars.Count);
        AssertNear(low, window.Y);
        AssertNear(high, window.Top);
    }

    [Fact]
    public void A_falling_segment_that_runs_out_of_the_plots_left_side_widens_the_fitted_prices_down_to_its_end_in_view()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();

        // A resistance line: from over the middle of the series' prices,
        // among the oldest bars in view, down to near the lowest of them,
        // a hundred bars short of the newest.
        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.2f);
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            view.PixelAt(new Pt(fitted.X + 50f * view.Pitch, limit.Y + limit.Height * 0.60f)),
            view.PixelAt(new Pt(limit.Right - 100f * view.Pitch, limit.Y + limit.Height * 0.05f)));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Pt older = ends[0].X < ends[1].X ? ends[0] : ends[1];
        Pt newer = ends[0].X < ends[1].X ? ends[1] : ends[0];

        session.ZoomView(default, 2f);
        session.ZoomView(default, 2f);
        RectF window = view.DrawingSpaceWindow();
        Assert.True(older.X < window.X && newer.X > window.X && newer.X < window.Right);

        int first = (int)(window.X / view.Pitch);
        (float low, float high) = RangeOf(session.Bars, first, session.Bars.Count);
        float atTheSide = older.Y + (newer.Y - older.Y) * (window.X - older.X) / (newer.X - older.X);
        Assert.True(
            newer.Y < low - limit.Height * 0.05f && atTheSide > newer.Y + limit.Height * 0.02f && atTheSide < high,
            "the line does not come in over its lower end and end under the bars in view");

        // The lower end is the one in view, and the prices reach down to
        // it whichever end the line was begun at.
        AssertNear(newer.Y, window.Y);
        AssertNear(high, window.Top);
    }

    [Fact]
    public void A_vertical_segment_that_runs_under_every_price_of_the_series_widens_the_fitted_prices_down_to_the_lowest_and_no_further()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();
        Assert.True(fitted.Y > limit.Y + limit.Height * 0.05f, "the bars in view reach the series' lowest price");

        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.1f);
        Pt head = view.PixelAt(new Pt(fitted.X + fitted.Width / 2f, fitted.Y + fitted.Height / 2f));
        Pt foot = view.PixelAt(new Pt(fitted.X + fitted.Width / 2f, limit.Y - 0.02f));
        DrawingFixture.Build(session, DrawingKind.Segment, head, new Pt(head.X, foot.Y));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Assert.Equal(ends[0].X, ends[1].X);
        Assert.True(ends.Min(end => end.Y) < limit.Y - 0.01f, "the segment stops at the series' own prices");

        session.FitView();

        // Followed down as far as the chart has a bar for: under that
        // there is nothing to read the segment against.
        RectF window = view.DrawingSpaceWindow();
        AssertNear(limit.Y, window.Y);
        AssertNear(fitted.Top, window.Top);
    }

    [Fact]
    public void A_segment_begun_in_the_room_before_the_first_bar_is_taken_in_from_where_it_begins()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;

        // With the limit off, the view is dragged back until the first
        // bar stands a hundred and twenty pixels into the plot.
        session.SetLimitedView(false);
        float firstBarAt = view.PixelAt(new Pt(0f, limit.Y)).X;
        session.DragView(new Pt(view.PlotArea.X + 120f - firstBarAt, 0f), free: true);
        RectF dragged = view.DrawingSpaceWindow();
        Assert.True(dragged.X < -100f / view.ViewZoom, "the plot does not begin before the first bar");

        (float low, float high) = RangeOf(session.Bars, 0, (int)(dragged.Right / view.Pitch));
        Assert.True(high < limit.Top - limit.Height * 0.2f, "the oldest bars reach the series' highest price");

        // A line from over those bars, in the room before the first of
        // them, down into them.
        view.ZoomVertical(new Pt(0f, dragged.Y + dragged.Height / 2f), 0.2f);
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            new Pt(view.PlotArea.X + 20f, view.PixelAt(new Pt(0f, high + limit.Height * 0.15f)).Y),
            new Pt(view.PlotArea.X + 420f, view.PixelAt(new Pt(0f, (low + high) / 2f)).Y));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Pt begun = ends[0].X < ends[1].X ? ends[0] : ends[1];
        Pt ended = ends[0].X < ends[1].X ? ends[1] : ends[0];
        float atTheFirstBar = begun.Y + (ended.Y - begun.Y) * (0f - begun.X) / (ended.X - begun.X);
        Assert.True(begun.X < 0f && begun.Y > atTheFirstBar + limit.Height * 0.02f && begun.Y < limit.Top);

        session.DragView(new Pt(-1f, 0f), free: true);

        // The plot shows the line from its own beginning, so the prices
        // reach up to that and not only to where it meets the first bar.
        RectF window = view.DrawingSpaceWindow();
        Assert.True(window.X < begun.X);
        AssertNear(begun.Y, window.Top);
        AssertNear(low, window.Y);
    }

    [Fact]
    public void A_segment_that_comes_in_by_the_plots_side_from_over_every_price_of_the_series_widens_the_fitted_prices_up_to_the_highest_and_no_further()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();

        // Zoomed far out, a line from well over the series' highest
        // price, among the oldest bars in view, down into the bars a
        // hundred short of the newest.
        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.1f);
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            view.PixelAt(new Pt(fitted.X + 50f * view.Pitch, limit.Top + 0.08f)),
            view.PixelAt(new Pt(limit.Right - 100f * view.Pitch, fitted.Y + fitted.Height / 2f)));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Pt older = ends[0].X < ends[1].X ? ends[0] : ends[1];
        Pt newer = ends[0].X < ends[1].X ? ends[1] : ends[0];

        // One step of the zoom leaves the newest half of those bars in
        // view. The line crosses the plot's left side over every price
        // the chart has a bar for.
        session.ZoomView(default, 2f);
        RectF window = view.DrawingSpaceWindow();
        float atTheSide = older.Y + (newer.Y - older.Y) * (window.X - older.X) / (newer.X - older.X);
        Assert.True(older.X < window.X && newer.X > window.X && atTheSide > limit.Top + 0.005f, "the line comes in under the series' highest price");

        int first = (int)(window.X / view.Pitch);
        (float low, float high) = RangeOf(session.Bars, first, session.Bars.Count);
        Assert.True(high < limit.Top - 0.002f && newer.Y > low);
        AssertNear(limit.Top, window.Top);
        AssertNear(low, window.Y);
    }

    [Fact]
    public void A_retracement_whole_in_view_that_reaches_over_every_price_of_the_series_widens_the_fitted_prices_up_to_the_highest_and_no_further()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();
        float across = fitted.X + fitted.Width / 2f;
        Assert.True(fitted.Top < limit.Top - 0.002f, "the bars in view reach the series' highest price");

        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height / 2f), 0.1f);
        DrawingFixture.Build(
            session,
            DrawingKind.FibonacciRetracement,
            view.PixelAt(new Pt(across, fitted.Y + fitted.Height / 2f)),
            view.PixelAt(new Pt(across + 400f, limit.Top + 0.03f)));
        Assert.True(session.Drawings.Placements()[0].Points.Max(point => point.Y) > limit.Top + 0.02f);

        session.FitView();

        RectF window = view.DrawingSpaceWindow();
        AssertNear(limit.Top, window.Top);
        AssertNear(fitted.Y, window.Y);
    }

    [Theory]
    [InlineData(0.5f, 0.2f)]
    [InlineData(0f, 0.4f)]
    [InlineData(1f, 0.4f)]
    public void A_plot_that_shows_prices_past_the_series_own_has_the_grid_and_the_price_labels_from_its_top_to_its_bottom(float about, float factor)
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        RectF fitted = view.DrawingSpaceWindow();
        DrawingFixture.Paint(session, out ChartSurface inside, ChartWidth, ChartHeight).Dispose();
        float[] before = inside.Panes[0].YLabels.Select(label => label.Value).ToArray();

        // The prices zoomed out about the plot's middle, its bottom or
        // its top: over the highest price, under the lowest, or both.
        view.ZoomVertical(new Pt(0f, fitted.Y + fitted.Height * about), factor);
        RectF window = view.DrawingSpaceWindow();
        Assert.True(window.Top > limit.Top + limit.Height * 0.2f || window.Y < limit.Y - limit.Height * 0.2f, "the plot shows no price past the series' own");

        using SKBitmap frame = DrawingFixture.Paint(session, out ChartSurface surface, ChartWidth, ChartHeight);
        PaneSurface pane = surface.Panes[0];
        PixelRect plot = pane.PlotArea;
        float[] labels = pane.YLabels.Select(label => label.Value).OrderBy(value => value).ToArray();
        float step = labels[1] - labels[0];
        float stepInPixels = step * plot.Height / window.Height;

        // The labels are a step apart from end to end, the first and the
        // last within a step of the plot's own ends.
        Assert.All(Enumerable.Range(1, labels.Length - 1), i => Assert.Equal(step, labels[i] - labels[i - 1], 5));
        Assert.True(labels[0] - window.Y <= step * 1.01f && window.Top - labels[^1] <= step * 1.01f, $"the labels run {labels[0]} to {labels[^1]} and the plot {window.Y} to {window.Top}");
        Assert.True(stepInPixels >= AxisLayout.MinimumPriceLineGap - 0.5f);

        // The prices the series has keep the labels they would have at
        // this scale with the plot inside them: multiples of the step.
        decimal rung = (decimal)Math.Round(step, 5);
        Assert.All(labels, value => Assert.Equal(0m, (decimal)Math.Round(value, 5) % rung));
        Assert.Contains(labels, value => before.Any(was => Math.Abs(was - value) < 0.00001f));

        // The level lines reach as far, and the upright ones run the
        // plot's whole height.
        float[] levels = pane.GridLines.Where(line => line.Y1 == line.Y2).Select(line => line.Y1).OrderBy(y => y).ToArray();
        float pixel = window.Height / plot.Height;
        Assert.True(levels[0] - window.Y <= step * 1.01f && window.Top - levels[^1] <= step * 1.01f, "the level lines stop short of the plot's ends");
        Assert.All(
            pane.GridLines.Where(line => line.X1 == line.X2),
            line => Assert.True(Math.Min(line.Y1, line.Y2) <= window.Y + pixel && Math.Max(line.Y1, line.Y2) >= window.Top - pixel, "an upright line stops short"));
        string grid = view.Appearance.Palette.GridColour;
        Assert.True(DrawingFixture.Count(frame, grid, plot.X, plot.Y + 1f, plot.Right, plot.Y + 13f) > 0, "no grid in the plot's first rows");
        Assert.True(DrawingFixture.Count(frame, grid, plot.X, plot.Bottom - 13f, plot.Right, plot.Bottom - 1f) > 0, "no grid in the plot's last rows");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Prices_zoom_out_no_further_than_the_grid_and_the_labels_are_carried_and_a_notch_more_moves_nothing(bool withControlToo)
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        var inside = new Pt(view.PlotArea.X + 100f, view.PlotArea.Y + 100f);
        var keys = new GestureModifiers(withControlToo, true);
        if (withControlToo)
        {
            // With Control too the bars are zoomed as well and the prices
            // fitted to them, so that zoom of the prices only stays where
            // the plot has no bar: far before the first, with the limit off.
            session.SetLimitedView(false);
            session.DragView(new Pt(20f * view.PlotArea.Width, 0f), free: true);
        }

        for (int notch = 0; notch < 60; notch++)
        {
            session.WheelView(-1f, keys, inside);
        }

        RectF window = view.DrawingSpaceWindow();
        (float low, float high) = ChartSurfaceBuilder.LadderEnds(limit);
        Assert.True(
            window.Y >= low && window.Top <= high && window.Height > limit.Height * 10f,
            $"the plot shows {window.Y} to {window.Top} and the ladder reaches {low} to {high}");

        // A notch more is not taken, and a notch in is.
        Assert.Equal(withControlToo, session.WheelView(-1f, keys, inside));
        RectF more = view.DrawingSpaceWindow();
        Assert.True(more.Y == window.Y && more.Top == window.Top, $"a notch more moved the prices to {more.Y}-{more.Top}");

        DrawingFixture.Paint(session, out ChartSurface surface, ChartWidth, ChartHeight).Dispose();
        PaneSurface pane = surface.Panes[0];
        float[] labels = pane.YLabels.Select(label => label.Value).OrderBy(value => value).ToArray();
        Assert.True(labels.Length >= pane.PlotArea.Height / LeastPixelsALabel, $"{labels.Length} labels in a plot {pane.PlotArea.Height} high");
        float step = labels[1] - labels[0];
        Assert.True(
            labels[0] >= 0f && labels[0] - window.Y <= step * 1.01f && window.Top - labels[^1] <= step * 1.01f,
            $"the labels run {labels[0]} to {labels[^1]} and the plot {window.Y} to {window.Top}");

        Assert.True(session.WheelView(1f, keys, inside));
        Assert.True(view.DrawingSpaceWindow().Height < window.Height);
    }

    // A plot zoomed out as far as it goes has a label at least this often.
    private const float LeastPixelsALabel = 50f;

    [Fact]
    public void A_plot_dragged_past_the_ladders_reach_has_its_grid_and_labels_as_far_as_the_reach_and_no_further()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        (_, float high) = ChartSurfaceBuilder.LadderEnds(limit);

        // With the limit off: off the bars, and up until the reach's end
        // is inside the plot.
        session.SetLimitedView(false);
        session.DragView(new Pt(-(view.PlotArea.Width + 200f), 0f), free: true);
        for (int drag = 0; drag < 400 && view.DrawingSpaceWindow().Top < high + (limit.Height * 0.3f); drag++)
        {
            session.DragView(new Pt(0f, 50f), free: true);
        }

        RectF window = view.DrawingSpaceWindow();
        Assert.True(window.Y < high && window.Top > high + (limit.Height * 0.2f), $"the plot shows {window.Y} to {window.Top} and the reach ends at {high}");

        DrawingFixture.Paint(session, out ChartSurface surface, ChartWidth, ChartHeight).Dispose();
        PaneSurface pane = surface.Panes[0];
        Assert.NotEmpty(pane.YLabels);
        Assert.All(pane.YLabels, label => Assert.True(label.Value <= high + 0.0001f, $"a label reads{label.Text}"));
        Assert.All(pane.GridLines, line => Assert.True(Math.Max(line.Y1, line.Y2) <= high + 0.0001f, $"a grid line runs {line.Y1} to {line.Y2}"));
    }

    [Fact]
    public void A_series_near_nought_zooms_out_no_lower_than_nought_and_dragged_under_it_has_no_label_or_level_line_there()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.SetChartShift(false);
        var start = new DateTime(2010, 12, 30, 10, 0, 0);
        session.LoadBars(Enumerable.Range(0, 400).Select(i =>
        {
            double middle = 1.0 + (0.4 * Math.Sin(i / 20.0));
            return new Bar(start.AddMinutes(i), middle, middle + 0.05, middle - 0.05, middle + 0.01, 10);
        }).ToList());
        var host = new ChartHostBinding();
        host.Bind(session, ChartHeight);
        DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        RectF limit = view.DisplayLimit;
        Assert.True(limit.Y > 0.2f && limit.Y - (limit.Height * ChartSurfaceBuilder.LadderReach) < -5f, "nought is beyond the ladder's reach");

        // Nought is nearer than the reach here, and the zoom stops at it.
        var inside = new Pt(view.PlotArea.X + 100f, view.PlotArea.Y + 100f);
        var shift = new GestureModifiers(false, true);
        for (int notch = 0; notch < 24; notch++)
        {
            session.WheelView(-1f, shift, inside);
        }

        RectF zoomed = view.DrawingSpaceWindow();
        Assert.True(zoomed.Y >= 0f && zoomed.Y < limit.Y * 0.5f, $"the plot's lowest price is {zoomed.Y}");
        Assert.False(session.WheelView(-1f, shift, inside));

        // With the limit off the plot is dragged off the bars and down,
        // to where it shows prices under nought.
        session.SetLimitedView(false);
        session.DragView(new Pt(-(view.PlotArea.Width + 200f), 0f), free: true);
        session.DragView(new Pt(0f, -200f), free: true);
        RectF window = view.DrawingSpaceWindow();
        Assert.True(window.Y < -0.3f && window.Top > 0.5f, $"the plot shows {window.Y} to {window.Top}");

        DrawingFixture.Paint(session, out ChartSurface surface, ChartWidth, ChartHeight).Dispose();
        PaneSurface pane = surface.Panes[0];
        float[] labels = pane.YLabels.Select(label => label.Value).OrderBy(value => value).ToArray();
        Assert.True(labels.Length > 2);
        float step = labels[1] - labels[0];

        // Down to nought and no lower, and on up to the plot's top.
        Assert.True(labels[0] >= 0f && labels[0] <= step * 1.01f, $"the lowest label is {labels[0]}");
        Assert.True(window.Top - labels[^1] <= step * 1.01f, $"the highest label is {labels[^1]} and the plot's top {window.Top}");
        Assert.All(pane.YLabels, label => Assert.DoesNotContain('-', label.Text));
        Assert.All(pane.GridLines, line => Assert.True(Math.Min(line.Y1, line.Y2) >= -0.0001f, $"a grid line runs {line.Y1} to {line.Y2}"));
    }

    [Fact]
    public void A_plot_dragged_far_from_its_bars_and_zoomed_in_there_still_paints_and_has_no_ladder_so_far_off()
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        var inside = new Pt(view.PlotArea.X + 100f, view.PlotArea.Y + 100f);
        var shift = new GestureModifiers(false, true);

        // With the limit off: off the bars, zoomed out as far as that
        // goes, dragged up by more drags than a hand makes, taken as
        // one, and a hundred notches in again.
        session.SetLimitedView(false);
        session.DragView(new Pt(-(view.PlotArea.Width + 200f), 0f), free: true);
        for (int notch = 0; notch < 100; notch++)
        {
            session.WheelView(-1f, shift, inside);
        }

        session.DragView(new Pt(0f, 60000000f), free: true);
        for (int notch = 0; notch < 100; notch++)
        {
            session.WheelView(1f, shift, inside);
        }

        RectF window = view.DrawingSpaceWindow();
        Assert.True(Math.Abs(window.Y) > 150000f && window.Height < 1f, $"the plot shows {window.Y} to {window.Top}");

        // Counting from the bars' prices to there by the ladder's step
        // would never end: a number that large does not take the step.
        ChartSurface? surface = null;
        var paint = new Thread(() => DrawingFixture.Paint(session, out surface, ChartWidth, ChartHeight).Dispose()) { IsBackground = true };
        paint.Start();
        Assert.True(paint.Join(TimeSpan.FromSeconds(30)), "the paint did not return");
        Assert.Empty(surface!.Panes[0].YLabels);
        Assert.True(surface.Panes[0].GridLines.Count <= 200, $"{surface.Panes[0].GridLines.Count} grid lines");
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
        DrawingFixture.Text(session, view.PixelAt(new Pt(across + 200f, limit.Top + 0.03f)), "note");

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
