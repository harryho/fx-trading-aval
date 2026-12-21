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
}
