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
/// Contracts carried from the previous milestone's review: the first drawn
/// bar reads its "previous bar" from the whole series, the two spacing
/// constants and the left margin's wiring are pinned by numbers as well as
/// by the image goldens, and an overlay series' colour comes from its own
/// identity rather than its position.
/// </summary>
public class CarryForwardTests
{
    private const float ItemWidth = 6f;
    private const float ItemMargin = 2f;
    private const float Pitch = ItemWidth + ItemMargin;

    private static List<Bar> Bars(int count, Func<int, Bar> make)
    {
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            bars.Add(make(i));
        }

        return bars;
    }

    private static Bar Bar(int i, double open, double high, double low, double close)
        => new(DateTime.Today.AddDays(i), open, high, low, close, 0d);

    private static ChartSurface Build(IReadOnlyList<Bar> bars, int firstBar, int barCount)
    {
        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));
        chart.MainPane.ItemWidth = ItemWidth;
        chart.MainPane.ItemMargin = ItemMargin;

        var request = new ChartSurfaceRequest
        {
            Bars = bars,
            FirstBar = firstBar,
            BarCount = barCount,
            OriginIndex = firstBar,
            PixelWidth = 640,
            PixelHeight = 480,
            MeasuredSampleWidth = 38,
        };

        return new ChartSurfaceBuilder(chart).Build(request);
    }

    [Fact]
    public void The_first_drawn_bar_reads_its_previous_bar_from_the_whole_series()
    {
        // Bar 5 is a doji. Drawn from the whole series its "previous bar" is
        // bar 4; drawn as a slice's first bar the old read saw no previous
        // bar at all and classified it as falling.
        List<Bar> gapUp = Bars(12, i => i == 5
            ? Bar(i, 1.1100, 1.1150, 1.1050, 1.1100)
            : Bar(i, 1.1000, 1.1050, 1.0950, 1.1000));
        CandleShape rising = Build(gapUp, 5, 7).Panes[0].Candles[0];
        Assert.Equal(BarDirection.Rising, rising.Direction);
        Assert.Equal(0f, rising.BodyHeight, 5);

        List<Bar> gapDown = Bars(12, i => i == 5
            ? Bar(i, 1.0900, 1.0950, 1.0850, 1.0900)
            : Bar(i, 1.1000, 1.1050, 1.0950, 1.1000));
        CandleShape falling = Build(gapDown, 5, 7).Panes[0].Candles[0];
        Assert.Equal(BarDirection.Falling, falling.Direction);
        Assert.Equal(0f, falling.BodyHeight, 5);
    }

    [Fact]
    public void The_production_spacing_constants_are_the_pinned_ones()
    {
        // The constants are read from production, not passed in as literals.
        Assert.Equal(20f, AxisLayout.XAxisLabelSpacingInItems);
        Assert.Equal(10f, AxisLayout.GridVerticalSpacingInItems);
    }

    [Fact]
    public void The_built_surfaces_ticks_and_grid_lines_use_those_constants()
    {
        List<Bar> bars = Bars(120, i => Bar(i, 1.1000, 1.1050, 1.0950, 1.1000));
        PaneSurface pane = Build(bars, 0, 120).Panes[0];

        // The X ticks sit twenty items apart, read off the built surface.
        Assert.True(pane.XTicks.Count >= 2, $"only {pane.XTicks.Count} x ticks");
        Assert.Equal(20f * Pitch, pane.XTicks[1].PixelX - pane.XTicks[0].PixelX, 3);

        // The vertical grid lines sit ten items apart; the vertical lines
        // come first in the surface's list.
        IReadOnlyList<GridLine> verticals = pane.GridLines
            .TakeWhile(l => l.X1 == l.X2)
            .ToList();
        Assert.True(verticals.Count >= 2, $"only {verticals.Count} vertical grid lines");
        Assert.Equal(10f * Pitch, verticals[1].X1 - verticals[0].X1, 3);
    }

    [Fact]
    public void The_built_surfaces_plot_area_starts_at_the_computed_left_margin()
    {
        List<Bar> bars = Bars(60, i => Bar(i, 1.1000, 1.1050, 1.0950, 1.1000));
        PaneSurface pane = Build(bars, 0, 60).Panes[0];

        int margin = AxisLayout.ComputeLeftMargin(38);
        Assert.Equal(43, margin);
        Assert.Equal(margin, pane.PlotArea.X);
        Assert.True(pane.PlotArea.X > 0, "the plot area starts at zero - the margin's wiring is gone");
    }

    [Fact]
    public void Overlay_colours_come_from_the_series_name_not_its_position()
    {
        // Six sets: under the old index-derived palette the fifth and first
        // shared a colour. Six distinct names give six distinct colours, and
        // the same name always gives the same colour.
        string[] names = { "ema", "rsi", "macd", "mfi", "sto", "atr" };
        var colours = new HashSet<SKColor>(names.Select(HeadlessChartRenderer.OverlayColour));
        Assert.Equal(names.Length, colours.Count);

        Assert.Equal(HeadlessChartRenderer.OverlayColour("ema"), HeadlessChartRenderer.OverlayColour("ema"));
    }
}
