using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The chart host's binding: the session's price series is a candlestick
/// series, its indicators' series are in their own panes, the drawing
/// space is fitted, a re-bind leaves no trace and unhooks the previous
/// session, and a session comes back with its pan, its zoom and its panes
/// as they were.
/// </summary>
public class SessionBindingTests
{
    private static List<Bar> MinuteBars(int count)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + i * 0.0010d;
            bars.Add(new Bar(start.AddMinutes(i), open, open + 0.0005d, open - 0.0005d, open + 0.0002d, 0d));
        }

        return bars;
    }

    private static AnalysisSession Session()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        // These facts are of the view's own arithmetic, from the plot's
        // one edge to the other: the room the chart shift keeps at the
        // end has facts of its own.
        session.SetChartShift(false);
        session.LoadBars(MinuteBars(120));
        return session;
    }

    private static ChartSurface Surface(SessionBinding binding)
        => new ChartSurfaceBuilder(new ChartModel(new ChartPaneModel("main", isMain: true)))
            .Build(new ChartSurfaceRequest
            {
                Bars = binding.Bars,
                FirstBar = 0,
                BarCount = binding.Bars.Count,
                PixelWidth = 1024,
                PixelHeight = 640,
                MeasuredSampleWidth = 40,
                Overlays = binding.Overlays,
                Panes = binding.Panes,
            });

    [Fact]
    public void The_price_series_is_a_candlestick_series()
    {
        AnalysisSession session = Session();
        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        SessionBinding binding = host.Binding!;
        ChartSurface surface = Surface(binding);

        Assert.Equal(120, binding.Bars.Count);
        Assert.NotEmpty(surface.Panes[0].Candles);
        Assert.Empty(surface.Panes[0].OverlayLines);
    }

    [Fact]
    public void The_indicators_series_are_in_their_own_panes()
    {
        AnalysisSession session = Session();
        session.AddIndicator(EnhancedIndicators.Create("EMA"));
        session.AddIndicator(EnhancedIndicators.Create("ATR"));

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        ChartSurface surface = Surface(host.Binding!);

        Assert.Equal(3, surface.Panes.Count);
        Assert.Equal("Exponential Moving Average", surface.Panes[1].Name);
        Assert.Equal("Average True Range", surface.Panes[2].Name);
        Assert.NotEmpty(surface.Panes[1].OverlayLines);
        Assert.NotEmpty(surface.Panes[2].OverlayLines);
    }

    [Fact]
    public void The_binding_fits_the_drawing_space()
    {
        AnalysisSession session = Session();
        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        SessionBinding binding = host.Binding!;
        Assert.True(binding.Initial);

        session.View.PlotArea = new PixelRect(43f, 5f, 981f, 315f);
        session.View.DisplayLimit = new RectF(0f, 1.1f, 960f, 0.12f);

        float zoomBefore = session.View.ViewZoom;
        session.ApplyFit(binding);

        Assert.NotEqual(zoomBefore, session.View.ViewZoom);

        // The source fits on the initial update only, so a later binding
        // does not fit again.
        host.Bind(session, 640);
        Assert.False(host.Binding!.Initial);

        float zoomAfter = session.View.ViewZoom;
        session.ApplyFit(host.Binding);
        Assert.Equal(zoomAfter, session.View.ViewZoom);
    }

    [Fact]
    public void The_fit_stays_owed_through_a_second_binding_until_a_host_applies_it()
    {
        AnalysisSession session = Session();

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        // A host that learns its height binds again before it has painted
        // once, and the fit it owes the trader must outlive that.
        host.Resize(480);
        Assert.True(host.Binding!.Initial);

        session.View.PlotArea = new PixelRect(43f, 5f, 981f, 315f);
        session.View.DisplayLimit = new RectF(0f, 1.1f, 960f, 0.12f);
        session.ApplyFit(host.Binding);

        Assert.Equal(981f / 960f, session.View.ViewZoom, 5);

        // Once applied the fit is owed no longer.
        host.Resize(640);
        Assert.False(host.Binding!.Initial);

        // A fresh load is the source's initial update over again.
        session.LoadBars(MinuteBars(60));
        Assert.True(host.Binding!.Initial);
    }

    [Fact]
    public void A_period_change_owes_the_view_a_fit_again()
    {
        AnalysisSession session = Session();

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        session.View.PlotArea = new PixelRect(43f, 5f, 981f, 315f);
        session.View.DisplayLimit = new RectF(0f, 1.1f, 960f, 0.12f);
        session.ApplyFit(host.Binding!);
        host.Resize(640);
        SessionBinding minutes = host.Binding!;
        Assert.False(minutes.Initial);

        // A hundred and twenty minute bars are twenty-four of five minutes:
        // a series a fifth as wide, under the view the minutes were fitted
        // to.
        session.SetPeriod(Interval.MIN5);
        Assert.Equal(24, session.Bars.Count);
        Assert.True(host.Binding!.Initial);

        // The fit is the new series' own: a binding made before the period
        // changed cannot spend it.
        session.View.DisplayLimit = new RectF(0f, 1.1f, 192f, 0.12f);
        session.ApplyFit(minutes);
        Assert.Equal(981f / 960f, session.View.ViewZoom, 5);

        session.ApplyFit(host.Binding);

        // The new series fills the plot from edge to edge.
        Assert.Equal(43f, session.View.PixelAt(new Pt(0f, 1.1f)).X, 2);
        Assert.Equal(1024f, session.View.PixelAt(new Pt(192f, 1.1f)).X, 2);
    }

    [Fact]
    public void The_fitted_view_ends_at_the_newest_bar_when_the_bars_outnumber_the_plots_pixels()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.SetChartShift(false);
        session.LoadBars(MinuteBars(1000));

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        // A thousand bars of eight drawing units each, for a plot 677
        // pixels wide: the scale stops at one pixel per bar and the plot
        // holds 677 of them.
        session.View.PlotArea = new PixelRect(43f, 5f, 677f, 514f);
        session.View.DisplayLimit = new RectF(0f, 1.1f, 8000f, 1.0f);
        session.ApplyFit(host.Binding!);

        Assert.Equal(0.125f, session.View.ViewZoom, 5);

        // They are the newest 677: the series ends at the plot's right
        // edge, and the bar 677 from the end starts at its left edge.
        Assert.Equal(720f, session.View.PixelAt(new Pt(8000f, 1.1f)).X, 2);
        Assert.Equal(43f, session.View.PixelAt(new Pt((1000 - 677) * 8f, 1.1f)).X, 2);
    }

    [Fact]
    public void The_fit_answers_whether_it_fitted()
    {
        AnalysisSession session = Session();

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        session.View.PlotArea = new PixelRect(43f, 5f, 981f, 315f);
        session.View.DisplayLimit = new RectF(0f, 1.1f, 960f, 0.12f);

        // The host paints again on a yes - the frame it had was painted
        // before the fit - and the same binding cannot spend the fit twice.
        Assert.True(session.ApplyFit(host.Binding!));

        session.View.Zoom(new Pt(300f, 0f), 2f);
        float zoom = session.View.ViewZoom;

        Assert.False(session.ApplyFit(host.Binding!));
        Assert.Equal(zoom, session.View.ViewZoom);
    }

    [Fact]
    public void The_re_bind_leaves_no_trace_and_unhooks()
    {
        AnalysisSession first = Session();
        AnalysisSession second = Session();

        var host = new ChartHostBinding();
        int changes = 0;
        host.Changed += (_) => changes++;

        host.Bind(first, 640);
        host.Bind(second, 640);

        Assert.Same(second, host.Session);
        Assert.Equal(2, changes);

        // The first session's announcements no longer reach the host.
        changes = 0;
        first.AddIndicator(EnhancedIndicators.Create("EMA"));
        Assert.Equal(0, changes);
    }

    [Fact]
    public void The_round_trip_restores_the_pan_the_zoom_and_the_pane_set()
    {
        AnalysisSession first = Session();
        AnalysisSession second = Session();

        var host = new ChartHostBinding();

        host.Bind(first, 640);
        first.AddIndicator(EnhancedIndicators.Create("EMA"));
        first.View.Pan(new Pt(-40f, 0f), applySpaceLimit: false);
        first.View.Zoom(new Pt(300f, 0f), 2f);

        float pan = first.View.ViewPan;
        float zoom = first.View.ViewZoom;
        int panes = first.Panes.Count;

        host.Bind(second, 640);
        host.Bind(first, 640);

        Assert.Equal(pan, first.View.ViewPan);
        Assert.Equal(zoom, first.View.ViewZoom);
        Assert.Equal(panes, first.Panes.Count);
        Assert.Same(first, host.Session);
        Assert.Equal(panes, host.Binding!.Panes.Count);
    }

    [Fact]
    public void A_binding_made_of_an_earlier_series_cannot_spend_the_fit_a_later_series_is_owed()
    {
        AnalysisSession session = Session();

        var host = new ChartHostBinding();
        host.Bind(session, 640);

        // Made while the load's fit was still owed, and never applied.
        SessionBinding ofTheMinutes = host.Binding!;
        Assert.True(ofTheMinutes.Initial);

        session.View.PlotArea = new PixelRect(43f, 5f, 981f, 315f);
        session.View.DisplayLimit = new RectF(0f, 1.1f, 192f, 0.12f);
        session.SetPeriod(Interval.MIN5);
        float zoom = session.View.ViewZoom;

        // It holds the minutes. The fit now owed is the five-minute
        // series' own, and a frame painted with the minutes is not the
        // geometry to fit it against.
        Assert.False(session.ApplyFit(ofTheMinutes));
        Assert.Equal(zoom, session.View.ViewZoom);

        // The fit is still owed to the binding of the series it is for.
        Assert.True(session.ApplyFit(host.Binding!));
        Assert.Equal(981f / 192f, session.View.ViewZoom, 5);

        // A reload is the same: the binding of the bars it replaced
        // cannot spend the fit the new bars are owed.
        session.LoadBars(MinuteBars(60));
        SessionBinding ofTheFirstLoad = host.Binding!;
        Assert.True(ofTheFirstLoad.Initial);
        session.LoadBars(MinuteBars(90));

        Assert.False(session.ApplyFit(ofTheFirstLoad));
        Assert.True(session.ApplyFit(host.Binding!));
    }
}
