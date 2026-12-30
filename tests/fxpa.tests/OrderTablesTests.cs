using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The two tabs' rows with no window, on the bundled history: the open
/// orders with their result at the price now, the closed ones with how
/// they ended, and the run's figures in a line.
/// </summary>
public class OrderTablesTests
{
    private const FigureTone P = FigureTone.Plain;
    private const FigureTone G = FigureTone.Gain;
    private const FigureTone L = FigureTone.Loss;

    /// <summary>A session whose replay stands at the close of 30 December: 1.5435 bid, 1.5437 ask.</summary>
    private static AnalysisSession Replaying()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        session.Replay.Play();
        return session;
    }

    [Fact]
    public void The_headers_are_the_sources_words_where_the_source_has_the_column()
    {
        Assert.Equal(
            new[] { "Order", "Buy/Sell", "Lots", "Open Price", "S/L", "T/P", "Price", "Profit", "Pips" },
            OrderTables.OpenColumns.Select(column => column.Header));
        Assert.Equal(
            new[]
            {
                "Order", "Buy/Sell", "Lots", "Profit", "Pips", "Closed by", "Open Time", "Open Price",
                "Close Time", "Close Price", "Points",
            },
            OrderTables.ClosedColumns.Select(column => column.Header));
        Assert.Equal("Lots", OrderTables.OpenColumns[OrderTables.OpenLotsColumn].Header);

        // The source's words for the result in points are kept where a
        // pointer finds them; the header itself is one word.
        Assert.StartsWith("Profit/Loss (Point)", OrderTables.ClosedColumns[10].Tip);
        Assert.All(OrderTables.OpenColumns, column => Assert.Equal(string.Empty, column.Tip));

        // The open orders, with the box and the button at each row's
        // end, fit across the smallest window at the chrome's letter,
        // and the closed ones across the restored window, each beside
        // a scroll bar.
        Assert.True(OrderTables.OpenColumns.Sum(column => column.Ems) <= 41.5);
        Assert.True(OrderTables.ClosedColumns.Sum(column => column.Ems) <= 64.6);
    }

    [Fact]
    public void A_column_of_figures_is_marked_as_one_and_a_column_of_words_is_not()
    {
        Assert.Equal(
            new[] { "Lots", "Open Price", "S/L", "T/P", "Price", "Profit", "Pips" },
            OrderTables.OpenColumns.Where(column => column.Figures).Select(column => column.Header));
        Assert.Equal(
            new[] { "Lots", "Profit", "Pips", "Open Price", "Close Price", "Points" },
            OrderTables.ClosedColumns.Where(column => column.Figures).Select(column => column.Header));
    }

    [Fact]
    public void A_run_with_no_orders_has_no_rows_and_a_summary_of_noughts()
    {
        AnalysisSession session = Replaying();

        Assert.Empty(OrderTables.Open(session));
        Assert.Empty(OrderTables.Closed(session));
        Assert.Equal(
            "Net 0.00 USD · Trades 0 · Wins 0 · Losses 0 · Gross profit 0.00 · Gross loss 0.00",
            OrderTables.Summary(session));
        Assert.Equal(string.Empty, OrderTables.OpenTotal(session));
        Assert.Equal("Orders", OrderTables.OpenCaption(session));
        Assert.Equal("Statistics", OrderTables.ClosedCaption(session));
        Assert.Equal("Orders", OrderTables.OpenCaption(null));
    }

    [Fact]
    public void An_open_order_reads_its_result_at_the_price_it_would_close_at_newest_first()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        session.PlaceOrder(OrderSide.Sell, "0.20", "1.5600", "1.5300");

        // The last day opens at 1.5495 bid, 1.5497 ask.
        session.Replay.Pulse();
        IReadOnlyList<PanelRow> rows = OrderTables.Open(session);

        Assert.Equal(2, rows.Count);
        Assert.Equal(
            new[] { "#2", "Sell", "0.20", "1.5435", "1.5600", "1.5300", "1.5497", "-124.00", "-62.0" }, rows[0].Cells);
        Assert.Equal(2, rows[0].Key);
        Assert.Equal(0, rows[0].Glyph);

        // A result is toned by its sign, in money and in pips, and no
        // other cell is: not the order, and not the row.
        Assert.Equal(new[] { P, P, P, P, P, P, P, L, L }, rows[0].Tones);
        Assert.False(rows[0].Loss);
        Assert.Equal("Profit", OrderTables.OpenColumns[OrderTables.OpenProfitColumn].Header);
        Assert.Equal("Pips", OrderTables.OpenColumns[OrderTables.OpenProfitColumn + 1].Header);
        Assert.Equal("Opened 30/12/2010 23:59", rows[0].Tip);

        Assert.Equal(new[] { "#1", "Buy", "0.10", "1.5437", "", "", "1.5495", "+58.00", "+58.0" }, rows[1].Cells);
        Assert.Equal(1, rows[1].Key);
        Assert.Equal(1, rows[1].Glyph);
        Assert.Equal(new[] { P, P, P, P, P, P, P, G, G }, rows[1].Tones);

        // The total is toned as its own figure reads, whatever the rows'.
        Assert.Equal("Floating -66.00 USD", OrderTables.OpenTotal(session));
        Assert.Equal("-66.00 USD", OrderTables.OpenTotalFigure(session));
        Assert.Equal(L, TradeText.Tone(OrderTables.OpenTotalFigure(session)));
        Assert.Equal("Orders (2)", OrderTables.OpenCaption(session));
        Assert.Equal("Statistics", OrderTables.ClosedCaption(session));
    }

    [Fact]
    public void A_part_closed_leaves_the_row_the_lots_still_open_and_puts_what_it_realised_in_the_net()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        session.Replay.Pulse();
        session.CloseOrder(1, "0.04");

        PanelRow row = OrderTables.Open(session).Single();
        Assert.Equal(new[] { "#1", "Buy", "0.06", "1.5437", "", "", "1.5495", "+34.80", "+58.0" }, row.Cells);
        Assert.Equal("Opened 30/12/2010 23:59 with 0.10 lots; 0.04 closed for +23.20 USD", row.Tip);

        // The floating figure is of the lots still open; what the part
        // made stands beside it, so the two are the order's whole result.
        Assert.Equal("Floating +34.80 USD · Realised +23.20 USD", OrderTables.OpenTotal(session));
        Assert.Equal("+34.80 USD", OrderTables.OpenTotalFigure(session));
        Assert.Equal("+23.20 USD", OrderTables.OpenRealisedFigure(session));
        Assert.Equal(G, TradeText.Tone(OrderTables.OpenTotalFigure(session)));
        Assert.Equal(G, TradeText.Tone(OrderTables.OpenRealisedFigure(session)));
        Assert.Empty(OrderTables.Closed(session));
        Assert.Equal(
            "Net +23.20 USD · Trades 0 · Wins 0 · Losses 0 · Gross profit +23.20 · Gross loss 0.00",
            OrderTables.Summary(session));

        // An order with no part closed adds nothing to it, and once the
        // part-closed order is closed the figure goes with it.
        session.PlaceOrder(OrderSide.Sell, "0.10", "", "");
        Assert.Equal("+23.20 USD", OrderTables.OpenRealisedFigure(session));
        session.CloseOrder(1, "0.06");
        Assert.Equal(string.Empty, OrderTables.OpenRealisedFigure(session));
        Assert.Equal("Floating -2.00 USD", OrderTables.OpenTotal(session));
        session.CloseOrder(2, "0.10");
        Assert.Equal(string.Empty, OrderTables.OpenTotal(session));
        Assert.Equal(string.Empty, OrderTables.OpenRealisedFigure(session));
        Assert.Equal(
            "Net +56.00 USD · Trades 2 · Wins 1 · Losses 1 · Gross profit +58.00 · Gross loss -2.00",
            OrderTables.Summary(session));
    }

    [Theory]
    [InlineData(64.55, "")]
    [InlineData(64.5, "Points")]
    [InlineData(60.6, "Points")]
    [InlineData(60.5, "Points,Open Time")]
    [InlineData(51.05, "Points,Open Time")]
    [InlineData(51, "Points,Open Time,Open Price")]
    [InlineData(45.1, "Points,Open Time,Open Price")]
    [InlineData(20, "Points,Open Time,Open Price")]
    public void A_narrow_room_leaves_out_the_points_then_the_opening_and_never_the_result(double room, string left)
    {
        IReadOnlyList<bool> shown = OrderTables.ClosedShown(room);

        Assert.Equal(OrderTables.ClosedColumns.Count, shown.Count);
        Assert.Equal(
            left.Split(',', StringSplitOptions.RemoveEmptyEntries),
            OrderTables.ClosedColumns.Where((_, column) => !shown[column]).Select(column => column.Header)
                .OrderBy(header => Array.IndexOf(new[] { "Points", "Open Time", "Open Price" }, header)));
    }

    [Fact]
    public void A_closed_order_is_listed_with_how_it_ended_the_last_closed_first()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        session.PlaceOrder(OrderSide.Sell, "0.20", "", "");
        session.PlaceOrder(OrderSide.Sell, "0.10", "1.5490", "");
        session.PlaceOrder(OrderSide.Buy, "0.30", "", "");

        // The first tick stops the third order out; the trader closes
        // the first in two parts and the second in one, and the replay's
        // stop closes the fourth a bar later.
        session.Replay.Pulse();
        session.CloseOrder(1, "0.04");
        session.CloseOrder(1, "0.06");
        session.CloseOrder(2, "0.20");
        session.Replay.StepBar();
        session.Replay.StepBar();
        session.Replay.Stop();

        Assert.Empty(OrderTables.Open(session));
        IReadOnlyList<PanelRow> rows = OrderTables.Closed(session);
        Assert.Equal(new[] { 4, 3, 2, 1 }, rows.Select(row => row.Key));
        Assert.Equal(
            new[]
            {
                "#4", "Buy", "0.30", "+177.00", "+59.0", "replay stop", "30/12/2010 23:59", "1.5437",
                "31/12/2010 10:01", "1.5496", "+590",
            },
            rows[0].Cells);

        Assert.Equal(
            new[]
            {
                "#3", "Sell", "0.10", "-62.00", "-62.0", "stop loss", "30/12/2010 23:59", "1.5435",
                "31/12/2010 10:00", "1.5497", "-620",
            },
            rows[1].Cells);

        // A closed loss tones its money, its pips and its points, and
        // leaves the rest of its row as any other's.
        Assert.Equal(new[] { P, P, P, L, L, P, P, P, P, P, L }, rows[1].Tones);
        Assert.False(rows[1].Loss);
        Assert.Equal("Profit", OrderTables.ClosedColumns[OrderTables.ClosedProfitColumn].Header);
        Assert.Equal("Pips", OrderTables.ClosedColumns[OrderTables.ClosedProfitColumn + 1].Header);
        Assert.Equal("Points", OrderTables.ClosedColumns[OrderTables.ClosedPointsColumn].Header);
        Assert.Equal(0, rows[1].Glyph);

        // Pointed at, a row says the whole of its order: a narrow
        // window leaves columns out, and never what they held.
        Assert.Equal("Opened 30/12/2010 23:59 at 1.5435, closed 31/12/2010 10:00 at 1.5497: -620 points.", rows[1].Tip);

        Assert.Equal(
            new[]
            {
                "#2", "Sell", "0.20", "-124.00", "-62.0", "trader", "30/12/2010 23:59", "1.5435",
                "31/12/2010 10:00", "1.5497", "-620",
            },
            rows[2].Cells);

        Assert.Equal(
            new[]
            {
                "#1", "Buy", "0.10", "+58.00", "+58.0", "trader", "30/12/2010 23:59", "1.5437",
                "31/12/2010 10:00", "1.5495", "+580",
            },
            rows[3].Cells);
        Assert.Equal(new[] { P, P, P, G, G, P, P, P, P, P, G }, rows[3].Tones);
        Assert.Equal(1, rows[3].Glyph);
        Assert.Equal(
            "Opened 30/12/2010 23:59 at 1.5437, closed 31/12/2010 10:00 at 1.5495: +580 points."
            + " Closed in 2 parts: 0.04 at 1.5495 (trader), 0.06 at 1.5495 (trader).",
            rows[3].Tip);

        Assert.Equal("Orders", OrderTables.OpenCaption(session));
        Assert.Equal("Statistics (4)", OrderTables.ClosedCaption(session));
        Assert.Equal(
            "Net +49.00 USD · Trades 4 · Wins 2 · Losses 2 · Gross profit +235.00 · Gross loss -186.00",
            OrderTables.Summary(session));
    }

    [Fact]
    public void The_closed_orders_run_by_when_they_closed_and_not_by_their_tickets()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        session.PlaceOrder(OrderSide.Sell, "0.10", "", "");

        // The second order is closed at 10:00 and the first a bar later.
        session.Replay.Pulse();
        session.CloseOrder(2, "0.10");
        session.Replay.StepBar();
        session.Replay.StepBar();
        session.CloseOrder(1, "0.10");

        IReadOnlyList<PanelRow> rows = OrderTables.Closed(session);
        Assert.Equal(new[] { 1, 2 }, rows.Select(row => row.Key));
        Assert.Equal(new[] { "31/12/2010 10:01", "31/12/2010 10:00" }, rows.Select(row => row.Cells[8]));
    }

    [Fact]
    public void An_order_closed_in_parts_says_how_the_last_of_them_closed()
    {
        AnalysisSession session = Replaying();

        // The trader closes a part at the start, and the first tick
        // stops the rest out.
        session.PlaceOrder(OrderSide.Sell, "0.10", "1.5490", "");
        session.CloseOrder(1, "0.04");
        session.Replay.Pulse();

        PanelRow row = OrderTables.Closed(session).Single();
        Assert.Equal("stop loss", row.Cells[5]);
        Assert.Equal("-38.00", row.Cells[3]);
        Assert.Equal(
            "Opened 30/12/2010 23:59 at 1.5435, closed 31/12/2010 10:00 at 1.5497: -380 points."
            + " Closed in 2 parts: 0.04 at 1.5437 (trader), 0.06 at 1.5497 (stop loss).",
            row.Tip);
        Assert.Equal("Order #1 stopped out at 1.5497: -38.00 USD, -38.0 pips.", session.TradeNote.Text);
    }

    [Fact]
    public void A_result_of_nought_is_neither_a_gain_nor_a_loss_open_or_closed()
    {
        AnalysisSession session = Replaying();
        session.Replay.Pulse();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");

        // Bought at 1.5497; fourteen ticks on, the bid stands there.
        for (int tick = 0; tick < 14; tick++)
        {
            session.Replay.Pulse();
        }

        Assert.Equal(1.5497, session.Quote!.Value.Bid);
        PanelRow open = OrderTables.Open(session).Single();
        Assert.Equal(new[] { "0.00", "0.0" }, open.Cells.Skip(7));
        Assert.All(open.Tones, tone => Assert.Equal(P, tone));
        Assert.Equal(P, TradeText.Tone(OrderTables.OpenTotalFigure(session)));

        session.CloseOrder(1, "0.10");
        PanelRow closed = OrderTables.Closed(session).Single();
        Assert.Equal(new[] { "0.00", "0.0" }, closed.Cells.Skip(3).Take(2));
        Assert.Equal("0", closed.Cells[10]);
        Assert.All(closed.Tones, tone => Assert.Equal(P, tone));
        Assert.Equal(
            "Net 0.00 USD · Trades 1 · Wins 0 · Losses 0 · Gross profit 0.00 · Gross loss 0.00",
            OrderTables.Summary(session));
    }

    [Fact]
    public void A_take_profit_row_says_take_profit_and_a_figure_is_written_the_same_on_every_machine()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Buy, "100", "", "1.5490");
        session.Replay.Pulse();

        PanelRow row = OrderTables.Closed(session).Single();
        Assert.Equal("take profit", row.Cells[5]);
        Assert.Equal("+58,000.00", row.Cells[3]);
        Assert.Equal("+58.0", row.Cells[4]);
        Assert.Equal("+580", row.Cells[10]);

        Assert.Equal("0.00", TradeText.Money(0d));
        Assert.Equal("-0.50", TradeText.Money(-0.5));
        Assert.Equal("0.0", TradeText.Pips(0d));
        Assert.Equal("0", TradeText.Points(0d));
        Assert.Equal("1.5000", TradeText.Price(Symbol.GBPUSD, 1.5));
        Assert.Equal("85.12000", TradeText.Price(Symbol.USDJPY, 85.12));
    }
}
