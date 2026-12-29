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
/// The session's pane set: an indicator without a chosen pane gets one of
/// its own, the pane shares the main pane's horizontal axis only, it is a
/// quarter of the host's height while the panes together fit in half of
/// it, its right-drag is a horizontal zoom, an emptied pane goes away, and
/// the panes keep the order and the identity the source gives them.
/// </summary>
public class SessionPaneTests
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

    [Fact]
    public void An_indicator_without_a_chosen_pane_gets_its_own()
    {
        AnalysisSession session = Session();

        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        Assert.Single(session.Panes);
        Assert.Equal("Exponential Moving Average", session.Panes[0].Name);
        Assert.Single(session.Panes[0].Indicators);
    }

    [Fact]
    public void The_pane_shares_the_main_panes_horizontal_axis_only()
    {
        AnalysisSession session = Session();
        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        IReadOnlyList<PaneLayout> layouts = session.PaneLayouts(640);
        Assert.Single(layouts);

        ChartSurface surface = new ChartSurfaceBuilder(new ChartModel(new ChartPaneModel("main", isMain: true)))
            .Build(new ChartSurfaceRequest
            {
                Bars = session.Bars,
                BarCount = session.Bars.Count,
                PixelWidth = 1024,
                PixelHeight = 640,
                MeasuredSampleWidth = 40,
                Panes = layouts,
                Overlays = new[]
                {
                    new OverlaySeries(session.Series[0].Identity, session.Series[0].Values, layouts[0].Key),
                },
            });

        float[] main = surface.Panes[0].Transform.DrawingSpaceTransform.Elements;
        float[] sub = surface.Panes[1].Transform.DrawingSpaceTransform.Elements;

        // The horizontal scale and translation are the main pane's.
        Assert.Equal(main[0], sub[0]);
        Assert.Equal(main[4], sub[4]);

        // The vertical scale and translation are the pane's own.
        Assert.NotEqual(main[3], sub[3]);
        Assert.NotEqual(main[5], sub[5]);
    }

    [Fact]
    public void A_pane_is_a_quarter_of_the_hosts_height()
    {
        AnalysisSession session = Session();
        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        IReadOnlyList<PaneLayout> layouts = session.PaneLayouts(640);

        Assert.Single(layouts);
        Assert.Equal(160, layouts[0].Height);
        Assert.Equal(4, session.Panes[0].HeightDivisor);
    }

    [Fact]
    public void The_indicator_panes_share_half_the_host_and_the_price_plot_keeps_the_rest()
    {
        // The chart's own height in the smallest window the workspace is
        // held to, and in the window the trader's is restored to.
        var paneHeights = new Dictionary<int, int[]>
        {
            [379] = new[] { 0, 94, 94, 63, 47, 37, 31, 27, 23, 21, 18, 17, 15 },
            [539] = new[] { 0, 134, 134, 89, 67, 53, 44, 38, 33, 29, 26, 24, 22 },
        };

        foreach ((int host, int[] expected) in paneHeights)
        {
            for (int count = 0; count < expected.Length; count++)
            {
                AnalysisSession session = Session();
                for (int i = 0; i < count; i++)
                {
                    session.AddIndicator(EnhancedIndicators.Create("EMA"));
                }

                SessionBinding binding = session.Bind(host);
                Assert.Equal(count, binding.Panes.Count);

                // One pane or two take the source's quarter each; from
                // the third on they split half the host between them.
                int together = 0;
                foreach (PaneLayout layout in binding.Panes)
                {
                    Assert.Equal(expected[count], layout.Height);
                    together += layout.Height;
                }

                Assert.True(together <= host / 2, $"{count} panes take {together} of a host of {host}");

                ChartSurface surface = new ChartSurfaceBuilder(new ChartModel(new ChartPaneModel("main", isMain: true)))
                    .Build(new ChartSurfaceRequest
                    {
                        Bars = binding.Bars,
                        FirstBar = 0,
                        BarCount = binding.Bars.Count,
                        PixelWidth = 720,
                        PixelHeight = host,
                        MeasuredSampleWidth = 40,
                        Overlays = binding.Overlays,
                        Panes = binding.Panes,
                    });

                // The price pane keeps the other half; its plot is that
                // less the 25 rows its top margin and its time axis take.
                float plot = surface.Panes[0].PlotArea.Height;
                Assert.True(
                    plot >= host - host / 2 - 25,
                    $"with {count} indicators in a host of {host} the price plot is {plot} rows tall");
            }
        }

        // Where the share comes to less than a row for each pane, each
        // still has one: the surface builder refuses a pane with no
        // height.
        AnalysisSession crowded = Session();
        for (int i = 0; i < 12; i++)
        {
            crowded.AddIndicator(EnhancedIndicators.Create("EMA"));
        }

        foreach (PaneLayout layout in crowded.PaneLayouts(8))
        {
            Assert.Equal(1, layout.Height);
        }
    }

    [Fact]
    public void The_right_drag_is_horizontal_zoom()
    {
        AnalysisSession session = Session();
        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        Assert.Equal(PaneRightDragMode.HorizontalZoom, session.Panes[0].RightDragMode);
        Assert.Equal(PaneRightDragMode.HorizontalZoom, session.PaneLayouts(640)[0].RightDragMode);
    }

    [Fact]
    public void An_emptied_pane_goes_away()
    {
        AnalysisSession session = Session();

        SessionIndicator ema = session.AddIndicator(EnhancedIndicators.Create("EMA"));
        SessionIndicator atr = session.AddIndicator(EnhancedIndicators.Create("ATR"));
        Assert.Equal(2, session.Panes.Count);

        Assert.True(session.RemoveIndicator(ema));
        Assert.Single(session.Panes);

        Assert.True(session.RemoveIndicator(atr));
        Assert.Empty(session.Panes);
    }

    [Fact]
    public void The_pane_order_and_identity_are_the_add_order()
    {
        AnalysisSession session = Session();

        session.AddIndicator(EnhancedIndicators.Create("ATR"));
        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        Assert.Equal(2, session.Panes.Count);
        Assert.Equal("Average True Range", session.Panes[0].Name);
        Assert.Equal("Exponential Moving Average", session.Panes[1].Name);
    }

    [Fact]
    public void The_next_indicator_after_a_removal_still_gets_a_pane_of_its_own()
    {
        AnalysisSession session = Session();

        SessionIndicator atr = session.AddIndicator(EnhancedIndicators.Create("ATR"));
        session.AddIndicator(EnhancedIndicators.Create("EMA"));
        Assert.Equal(2, session.Panes.Count);

        Assert.True(session.RemoveIndicator(atr));
        Assert.Single(session.Panes);

        session.AddIndicator(EnhancedIndicators.Create("STO"));

        Assert.Equal(2, session.Panes.Count);

        // The two panes carry their own keys, so the painter draws them as
        // two panes and not as one. A pane keyed by its position would hand
        // the key "1" to the second pane and merge the two.
        IReadOnlyList<PaneLayout> layouts = session.PaneLayouts(640);
        Assert.Equal(2, layouts.Count);
        Assert.NotEqual(layouts[0].Key, layouts[1].Key);
        Assert.Equal("Exponential Moving Average", layouts[0].Name);
        Assert.Equal("Stochastic", layouts[1].Name);
    }
}
