using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The marks the chart draws for the acts on an order, with no window:
/// where the session puts them, the arrow's geometry against the bar it
/// stands at, and the pixels the one painter draws.
/// </summary>
public class OrderMarkTests
{
    private const int First = 1000;
    private const int Count = 100;
    private const float BarWidth = 6f;
    private const float Margin = 2f;

    private static readonly List<Bar> History = DrawingFixture.BundledBars();

    private static RenderOptions Options(float zoom, params OrderMark[] marks) => new()
    {
        Width = 1024,
        Height = 640,
        FirstBar = First,
        BarCount = Count,
        BarWidth = BarWidth,
        ItemMargin = Margin,
        ViewZoom = zoom,
        OrderMarks = marks,
    };

    private static PaneSurface Pane(float zoom, params OrderMark[] marks)
    {
        using var bitmap = new SKBitmap(1024, 640);
        using var canvas = new SKCanvas(bitmap);
        return HeadlessChartRenderer.Render(canvas, History, Options(zoom, marks)).Panes[0];
    }

    /// <summary>Where a bar's low or high is drawn: the middle of the bar across, the price down.</summary>
    private static Pt Edge(PaneSurface pane, int bar, bool low)
    {
        Bar at = History[bar];
        float centre = (bar - First) * (BarWidth + Margin) + BarWidth / 2f;
        return DrawingSpace.ToPixels(pane.Transform, new Pt(centre, (float)(low ? at.Low : at.High)));
    }

    /// <summary>A bar of the slice with room for three marks under its low and over its high.</summary>
    private static int RoomyBar(float zoom)
    {
        PaneSurface pane = Pane(zoom);
        return Enumerable.Range(First, 60).First(bar =>
            Edge(pane, bar, low: true).Y + 160 < pane.PlotArea.Bottom
            && Edge(pane, bar, low: false).Y - 160 > pane.PlotArea.Y);
    }

    private static float Top(OrderMarkShape shape) => shape.Outline.Min(point => point.Y);

    private static float Bottom(OrderMarkShape shape) => shape.Outline.Max(point => point.Y);

    private static float Left(OrderMarkShape shape) => shape.Outline.Min(point => point.X);

    private static float Right(OrderMarkShape shape) => shape.Outline.Max(point => point.X);

    [Fact]
    public void A_buy_is_an_arrow_up_under_the_bars_low_and_a_sell_an_arrow_down_over_its_high()
    {
        // A bar six pixels wide at a zoom of one and a half is nine across.
        int bar = RoomyBar(1.5f);
        PaneSurface pane = Pane(1.5f, new OrderMark(bar, Up: true, Opening: true), new OrderMark(bar, Up: false, Opening: true));
        Pt low = Edge(pane, bar, low: true);
        Pt high = Edge(pane, bar, low: false);

        OrderMarkShape buy = pane.OrderMarks[0];
        Assert.True(buy.Up && buy.Opening);
        Assert.Equal(7, buy.Outline.Count);

        // As wide as the bar and about its middle, one width clear of the low, four widths tall.
        Assert.Equal(low.X - 4.5f, Left(buy), 2);
        Assert.Equal(low.X + 4.5f, Right(buy), 2);
        Assert.Equal(low.Y + 9f, Top(buy), 2);
        Assert.Equal(low.Y + 9f + 36f, Bottom(buy), 2);

        // The point is at the top, the head is the first half and the shaft half the width.
        Assert.Equal(new Pt(low.X, low.Y + 9f), buy.Outline[0]);
        Assert.Equal(low.Y + 9f + 18f, buy.Outline[1].Y, 2);
        Assert.Equal(4.5f, buy.Outline[3].X - buy.Outline[4].X, 2);
        Assert.Equal(Bottom(buy), buy.Outline[3].Y, 2);

        OrderMarkShape sell = pane.OrderMarks[1];
        Assert.True(!sell.Up && sell.Opening);
        Assert.Equal(high.Y - 9f, Bottom(sell), 2);
        Assert.Equal(high.Y - 9f - 36f, Top(sell), 2);
        Assert.Equal(new Pt(high.X, high.Y - 9f), sell.Outline[0]);
        Assert.Equal(Top(sell), sell.Outline[3].Y, 2);
    }

    [Fact]
    public void A_close_is_half_as_tall_and_marks_on_one_side_of_a_bar_step_away_from_it()
    {
        int bar = RoomyBar(1.5f);
        PaneSurface pane = Pane(
            1.5f,
            new OrderMark(bar, Up: true, Opening: true),
            new OrderMark(bar, Up: true, Opening: false),
            new OrderMark(bar, Up: true, Opening: true),
            new OrderMark(bar, Up: false, Opening: false),
            new OrderMark(bar, Up: false, Opening: true),
            new OrderMark(bar + 1, Up: true, Opening: false));
        Pt low = Edge(pane, bar, low: true);
        Pt high = Edge(pane, bar, low: false);

        Assert.Equal(low.Y + 9f, Top(pane.OrderMarks[0]), 2);

        // The second starts eleven tenths of the first's height on, and is two widths tall.
        Assert.Equal(low.Y + 9f + 39.6f, Top(pane.OrderMarks[1]), 2);
        Assert.Equal(18f, Bottom(pane.OrderMarks[1]) - Top(pane.OrderMarks[1]), 2);
        Assert.False(pane.OrderMarks[1].Opening);

        // The third steps on by the second's own height.
        Assert.Equal(low.Y + 9f + 39.6f + 19.8f, Top(pane.OrderMarks[2]), 2);

        // The other side of the bar keeps its own count, upwards.
        Assert.Equal(high.Y - 9f, Bottom(pane.OrderMarks[3]), 2);
        Assert.Equal(high.Y - 9f - 19.8f, Bottom(pane.OrderMarks[4]), 2);

        // And so does every other bar.
        Assert.Equal(Edge(pane, bar + 1, low: true).Y + 9f, Top(pane.OrderMarks[5]), 2);
    }

    [Theory]
    [InlineData(0.25f, 7f)]
    [InlineData(1f, 7f)]
    [InlineData(1.5f, 9f)]
    [InlineData(2f, 12f)]
    [InlineData(8f, 13f)]
    public void A_mark_is_as_wide_as_its_bar_between_a_least_and_a_most(float zoom, float width)
    {
        // The first bars of the slice are in the plot at every zoom.
        PaneSurface pane = Pane(zoom, new OrderMark(First + 2, Up: false, Opening: true));
        OrderMarkShape mark = Assert.Single(pane.OrderMarks);

        Assert.Equal(width, Right(mark) - Left(mark), 2);
        Assert.Equal(width * 4f, Bottom(mark) - Top(mark), 2);
        Assert.Equal(Edge(pane, First + 2, low: false).X, (Left(mark) + Right(mark)) / 2f, 2);
    }

    [Fact]
    public void A_mark_that_would_leave_the_plot_is_drawn_at_its_edge_and_one_off_the_bars_shown_is_not_drawn()
    {
        // Twelve marks on each side of one bar: the last of them would
        // stand below the plot's bottom edge, and above its top.
        int bar = RoomyBar(1f);
        var marks = new List<OrderMark>();
        for (int i = 0; i < 12; i++)
        {
            marks.Add(new OrderMark(bar, Up: true, Opening: true));
            marks.Add(new OrderMark(bar, Up: false, Opening: true));
        }

        marks.Add(new OrderMark(First - 1, Up: true, Opening: true));
        marks.Add(new OrderMark(First + Count, Up: true, Opening: true));
        PaneSurface pane = Pane(1f, marks.ToArray());

        Assert.Equal(24, pane.OrderMarks.Count);
        Assert.True(Edge(pane, bar, low: true).Y + 7f + 11 * 30.8f + 28f > pane.PlotArea.Bottom, "the stack ends inside the plot, and proves nothing");
        Assert.Equal(pane.PlotArea.Bottom, Bottom(pane.OrderMarks[22]), 2);
        Assert.Equal(28f, Bottom(pane.OrderMarks[22]) - Top(pane.OrderMarks[22]), 2);
        Assert.Equal(pane.PlotArea.Y, Top(pane.OrderMarks[23]), 2);
        Assert.Equal(28f, Bottom(pane.OrderMarks[23]) - Top(pane.OrderMarks[23]), 2);

        // Panned so the first bars are left of the plot, their marks are not built.
        using var bitmap = new SKBitmap(1024, 640);
        using var canvas = new SKCanvas(bitmap);
        RenderOptions panned = Options(1f, new OrderMark(First, Up: true, Opening: true)) with { ViewPan = -200f };
        Assert.Empty(HeadlessChartRenderer.Render(canvas, History, panned).Panes[0].OrderMarks);
        Assert.Single(Pane(1f, new OrderMark(First, Up: true, Opening: true)).OrderMarks);
        Assert.Empty(Pane(1f).OrderMarks);
    }

    [Fact]
    public void The_painter_fills_an_opening_and_outlines_a_close_in_the_arrows_own_colours()
    {
        int bar = RoomyBar(2f);
        using SKBitmap bare = HeadlessChartRenderer.Render(History, Options(2f));
        Assert.Equal(0, DrawingFixture.Count(bare, OrderMarkGeometry.UpColour, 0, 0, 1024, 640));
        Assert.Equal(0, DrawingFixture.Count(bare, OrderMarkGeometry.DownColour, 0, 0, 1024, 640));

        OrderMark[] marks =
        {
            new(bar, Up: true, Opening: true),
            new(bar, Up: false, Opening: true),
            new(bar + 4, Up: true, Opening: false),
            new(bar + 4, Up: false, Opening: false),
        };
        PaneSurface pane = Pane(2f, marks);
        using SKBitmap marked = HeadlessChartRenderer.Render(History, Options(2f, marks));

        // A solid arrow: the middle of its shaft is its colour.
        OrderMarkShape buy = pane.OrderMarks[0];
        OrderMarkShape sell = pane.OrderMarks[1];
        Assert.Equal(
            OrderMarkGeometry.UpColour,
            DrawingFixture.Hex(marked.GetPixel((int)((Left(buy) + Right(buy)) / 2f), (int)(Bottom(buy) - 6f))));
        Assert.Equal(
            OrderMarkGeometry.DownColour,
            DrawingFixture.Hex(marked.GetPixel((int)((Left(sell) + Right(sell)) / 2f), (int)(Top(sell) + 6f))));

        // An outline: its colour is on the frame, and the middle of its shaft is the chart's.
        OrderMarkShape closedSell = pane.OrderMarks[2];
        OrderMarkShape closedBuy = pane.OrderMarks[3];
        int x = (int)((Left(closedSell) + Right(closedSell)) / 2f);
        Assert.True(DrawingFixture.Count(
            marked, OrderMarkGeometry.UpColour, Left(closedSell) - 1, Top(closedSell) - 1, Right(closedSell) + 1, Bottom(closedSell) + 1) > 20);
        Assert.Equal(
            DrawingFixture.Hex(bare.GetPixel(x, (int)(Bottom(closedSell) - 5f))),
            DrawingFixture.Hex(marked.GetPixel(x, (int)(Bottom(closedSell) - 5f))));
        Assert.True(DrawingFixture.Count(
            marked, OrderMarkGeometry.DownColour, Left(closedBuy) - 1, Top(closedBuy) - 1, Right(closedBuy) + 1, Bottom(closedBuy) + 1) > 20);

        // Nothing of a mark is drawn outside the plot.
        Assert.Equal(0, DrawingFixture.Count(marked, OrderMarkGeometry.UpColour, 0, 0, pane.PlotArea.X, 640));
        Assert.Equal(0, DrawingFixture.Count(marked, OrderMarkGeometry.UpColour, 0, pane.PlotArea.Bottom + 1, 1024, 640));
    }

    private static AnalysisSession Replaying()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        session.Replay.Play();
        return session;
    }

    [Fact]
    public void The_session_marks_an_opening_and_every_fill_at_the_bar_it_happened_in()
    {
        AnalysisSession session = Replaying();
        Assert.Empty(session.OrderMarks());

        // Bought on the last bar shown, the 2,640th; the next tick opens the bar after it.
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        Assert.Equal(new[] { new OrderMark(2639, Up: true, Opening: true) }, session.OrderMarks());

        session.Replay.Pulse();
        session.PlaceOrder(OrderSide.Sell, "0.10", "", "");
        session.CloseOrder(1, "0.04");
        session.Replay.StepBar();
        session.Replay.StepBar();
        session.CloseOrder(1, "0.06");
        Assert.Equal(
            new[]
            {
                new OrderMark(2639, Up: true, Opening: true),
                new OrderMark(2640, Up: false, Opening: false),
                new OrderMark(2641, Up: false, Opening: false),
                new OrderMark(2640, Up: false, Opening: true),
            },
            session.OrderMarks());

        // On the hour's bars the marks stand at the bars those minutes
        // fall in: the hour from 23:40 for the order opened at 23:59,
        // and the hour from 9:40 for what was done after 10:00.
        session.SetPeriod(Interval.MIN60);
        IReadOnlyList<OrderMark> hourly = session.OrderMarks();
        int newest = session.Bars.Count - 1;
        Assert.Equal(new DateTime(2010, 12, 31, 9, 40, 0), session.Bars[newest].Time);
        Assert.Equal(new DateTime(2010, 12, 30, 23, 40, 0), session.Bars[newest - 1].Time);
        Assert.Equal(new[] { newest - 1, newest, newest, newest }, hourly.Select(mark => mark.Bar));
        session.SetPeriod(Interval.MIN1);

        // A stop closes the sell, and the marks stay on the whole history for the run to be read.
        session.Replay.Stop();
        Assert.Equal(3300, session.Bars.Count);
        Assert.Equal(5, session.OrderMarks().Count);
        Assert.Equal(new OrderMark(2641, Up: true, Opening: false), session.OrderMarks()[4]);

        // The next run starts with none.
        session.Replay.Play();
        Assert.Empty(session.OrderMarks());
    }

    [Fact]
    public void The_chart_paints_the_sessions_marks()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        DrawingFixture.Paint(session, out _).Dispose();
        session.Replay.Play();
        DrawingFixture.Paint(session, out _).Dispose();
        DrawingFixture.Paint(session, out ChartSurface before).Dispose();
        Assert.Empty(before.Panes[0].OrderMarks);

        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        using SKBitmap painted = DrawingFixture.Paint(session, out ChartSurface surface);

        OrderMarkShape mark = Assert.Single(surface.Panes[0].OrderMarks);
        Assert.True(mark.Up && mark.Opening);
        Assert.True(DrawingFixture.Count(painted, OrderMarkGeometry.UpColour, Left(mark), Top(mark), Right(mark) + 1, Bottom(mark) + 1) > 40);
    }
}
