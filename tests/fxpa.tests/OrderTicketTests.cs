using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The order ticket with no window, on the bundled history: what a
/// trader types is read as figures, and every act on an order - the
/// trader's, a stop's, a target's and the replay's own stop - leaves
/// one line saying what was done, or why it was not.
/// </summary>
public class OrderTicketTests
{
    private const string IdleHint = "Start a replay to trade (Play, F5): an order fills at the replay's price.";
    private const string ReplayHint = "Buy opens at the ask and Sell at the bid. A stop loss and a take profit are optional.";

    private static AnalysisSession Loaded()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        return session;
    }

    /// <summary>A session whose replay stands at the close of 30 December: 1.5435 bid, 1.5437 ask.</summary>
    private static AnalysisSession Replaying()
    {
        AnalysisSession session = Loaded();
        session.Replay.Play();
        return session;
    }

    [Fact]
    public void Before_any_act_the_note_says_what_a_trader_can_do_next()
    {
        AppConst.InitAppSettings();
        var empty = new AnalysisSession(Symbol.USDJPY);
        Assert.Equal(
            new TradeNote("No history is loaded for USDJPY: there is no price to trade at.", TradeNoteKind.Hint),
            empty.TradeNote);

        AnalysisSession session = Loaded();
        Assert.Equal(new TradeNote(IdleHint, TradeNoteKind.Hint), session.TradeNote);

        session.Replay.Play();
        Assert.Equal(new TradeNote(ReplayHint, TradeNoteKind.Hint), session.TradeNote);
        Assert.Contains(new KeyValuePair<string, string>("last order act", "none"), session.Snapshot().Describe());
    }

    [Fact]
    public void A_ticket_is_placed_as_it_was_typed_and_the_note_says_what_was_done()
    {
        AnalysisSession session = Loaded();

        Assert.Null(session.PlaceOrder(OrderSide.Buy, "0.10", "", ""));
        Assert.Equal(
            new TradeNote("Not placed: no replay is under way: an order fills at a replay's price.", TradeNoteKind.Refused),
            session.TradeNote);

        // A new replay starts with an empty book and nothing said of the last.
        session.Replay.Play();
        Assert.Equal(TradeNoteKind.Hint, session.TradeNote.Kind);

        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, "0.10", "", null)!;
        Assert.Equal(1.5437, buy.OpenPrice);
        Assert.Null(buy.StopLoss);
        Assert.Null(buy.TakeProfit);
        Assert.Equal(new TradeNote("Order #1: bought 0.10 at 1.5437.", TradeNoteKind.Done), session.TradeNote);

        // A comma is the decimal mark as a point is, and blanks around a figure are nothing.
        SimulatedOrder sell = session.PlaceOrder(OrderSide.Sell, " 0,2 ", "1.5600", " 1,5300")!;
        Assert.Equal(0.20, sell.InitialVolume);
        Assert.Equal(1.5600, sell.StopLoss);
        Assert.Equal(1.5300, sell.TakeProfit);
        Assert.Equal(
            new TradeNote("Order #2: sold 0.20 at 1.5435, stop loss 1.5600, take profit 1.5300.", TradeNoteKind.Done),
            session.TradeNote);
    }

    [Theory]
    [InlineData(OrderSide.Buy, "", "", "", "enter a volume in lots, from 0.01 to 100")]
    [InlineData(OrderSide.Buy, "  ", "", "", "enter a volume in lots, from 0.01 to 100")]
    [InlineData(OrderSide.Buy, "abc", "", "", "the volume is not a number: abc")]
    [InlineData(OrderSide.Buy, "1e2", "", "", "the volume is not a number: 1e2")]
    [InlineData(OrderSide.Buy, "0.10", "x", "", "the stop loss is not a number: x")]
    [InlineData(OrderSide.Sell, "0.10", "", "1.55.5", "the take profit is not a number: 1.55.5")]
    [InlineData(OrderSide.Buy, "0", "", "", "the volume must be between 0.01 and 100 lots, in steps of 0.01")]
    [InlineData(OrderSide.Buy, "0.105", "", "", "the volume must be between 0.01 and 100 lots, in steps of 0.01")]
    [InlineData(OrderSide.Buy, "0.10", "0", "", "a stop loss must be a price above zero")]
    [InlineData(OrderSide.Sell, "0.10", "", "-1", "a take profit must be a price above zero")]
    [InlineData(OrderSide.Buy, "0.10", "1.5435", "", "a buy's stop loss (1.5435) must be below the bid (1.5435)")]
    [InlineData(OrderSide.Buy, "0.10", "", "1.5437", "a buy's take profit (1.5437) must be above the ask (1.5437)")]
    [InlineData(OrderSide.Sell, "0.10", "1.5437", "", "a sell's stop loss (1.5437) must be above the ask (1.5437)")]
    [InlineData(OrderSide.Sell, "0.10", "", "1.5435", "a sell's take profit (1.5435) must be below the bid (1.5435)")]
    [InlineData(OrderSide.Buy, "NaN", "", "", "the volume is not a number: NaN")]
    [InlineData(OrderSide.Buy, "Infinity", "", "", "the volume is not a number: Infinity")]
    [InlineData(OrderSide.Buy, "0.10", "Infinity", "", "the stop loss is not a number: Infinity")]
    [InlineData(OrderSide.Sell, "0.10", "", "-Infinity", "the take profit is not a number: -Infinity")]
    [InlineData(OrderSide.Sell, "0.10", "nan", "", "the stop loss is not a number: nan")]
    [InlineData(OrderSide.Buy, "0.10", "1.54349999", "", "a buy's stop loss (1.5435) must be below the bid (1.5435)")]
    [InlineData(OrderSide.Buy, "0.10", "", "1.54371", "a buy's take profit (1.5437) must be above the ask (1.5437)")]
    [InlineData(OrderSide.Sell, "0.10", "1.54374", "", "a sell's stop loss (1.5437) must be above the ask (1.5437)")]
    [InlineData(OrderSide.Sell, "0.10", "", "1.54353", "a sell's take profit (1.5435) must be below the bid (1.5435)")]
    [InlineData(OrderSide.Buy, "0.10", "0.00004", "", "a stop loss must be a price above zero")]
    [InlineData(OrderSide.Buy, "0.10", "1.5500", "", "a buy's stop loss (1.5500) must be below the bid (1.5435)")]
    [InlineData(OrderSide.Sell, "0.10", "", "1,56", "a sell's take profit (1.5600) must be below the bid (1.5435)")]
    [InlineData(OrderSide.Buy, "0.10", "1,545", "", "a buy's stop loss (1.5450) must be below the bid (1.5435)")]
    [InlineData(OrderSide.Buy, "0.10", "1,5,4", "", "the stop loss is not a number: 1,5,4")]
    public void A_ticket_that_cannot_be_placed_changes_nothing_and_the_note_says_why(
        OrderSide side, string volume, string stopLoss, string takeProfit, string reason)
    {
        AnalysisSession session = Replaying();

        Assert.Null(session.PlaceOrder(side, volume, stopLoss, takeProfit));

        Assert.Equal(new TradeNote("Not placed: " + reason + ".", TradeNoteKind.Refused), session.TradeNote);
        Assert.Equal(reason, session.Orders.Refusal);
        Assert.Empty(session.Orders.Orders);

        // A trader who reports that an order did not go through has the reason in the diagnostics.
        Assert.Contains(
            new KeyValuePair<string, string>("last order act", "Not placed: " + reason + "."), session.Snapshot().Describe());
    }

    [Theory]
    [InlineData("1,385", 1380d, 1385d)]
    [InlineData("1,385", 1.5435d, 1.385d)]
    [InlineData("1,545", 1.5435d, 1.545d)]
    [InlineData("108,255", 108.2d, 108.255d)]
    [InlineData("108,255", 108000d, 108255d)]
    [InlineData(" 1,385 ", 1380d, 1385d)]
    [InlineData("1,5300", 1380d, 1.53d)]
    [InlineData("12,34", 1380d, 12.34d)]
    [InlineData("1234,385", 1380d, 1234.385d)]
    [InlineData("1,385.50", 1.5435d, 1385.5d)]
    [InlineData("1.385,50", 1.5435d, 1385.5d)]
    [InlineData("1.385", 1380d, 1.385d)]
    [InlineData("1385", 1.5435d, 1385d)]
    public void A_level_typed_with_a_comma_is_read_the_way_that_lands_nearer_the_price(string typed, double price, double read)
    {
        Assert.True(OrderTicket.TryLevel(typed, "stop loss", price, out double? level, out string? refusal));
        Assert.Null(refusal);
        Assert.Equal(read, level!.Value, 9);
    }

    [Fact]
    public void With_no_price_beside_it_a_comma_is_the_decimal_mark_and_two_marks_still_say_which_is_which()
    {
        Assert.True(OrderTicket.TryLevel("1,385", "stop loss", out double? level, out _));
        Assert.Equal(1.385, level);
        Assert.True(OrderTicket.TryLevel("1,385", "stop loss", null, out level, out _));
        Assert.Equal(1.385, level);
        Assert.True(OrderTicket.TryLevel("1,385.5", "stop loss", null, out level, out _));
        Assert.Equal(1385.5, level);

        // Two marks that are not three digits apart, or two of one kind, are no figure.
        foreach (string typed in new[] { "1,38.5", "1,385,5", "1.385.5", "1,3855.5", "1234,385.5", ",385.5" })
        {
            Assert.False(OrderTicket.TryLevel(typed, "take profit", 1380d, out level, out string? refusal));
            Assert.Null(level);
            Assert.Equal("the take profit is not a number: " + typed, refusal);
        }

        // A volume is never thousands of lots: its comma is the decimal mark.
        Assert.True(OrderTicket.TryVolume("0,125", out double lots, out _));
        Assert.Equal(0.125, lots);
    }

    [Fact]
    public void A_placed_order_says_the_levels_as_they_were_read()
    {
        AnalysisSession session = Replaying();

        // Beside a price of 1.5435 a comma before three digits is the decimal mark.
        SimulatedOrder sell = session.PlaceOrder(OrderSide.Sell, "0,10", "1,545", "1,54")!;
        Assert.Equal(1.545, sell.StopLoss);
        Assert.Equal(1.54, sell.TakeProfit);
        Assert.Equal("Order #1: sold 0.10 at 1.5435, stop loss 1.5450, take profit 1.5400.", session.TradeNote.Text);
    }

    [Fact]
    public void A_level_typed_finer_than_a_price_is_held_as_the_row_writes_it()
    {
        AnalysisSession session = Replaying();

        // A level is checked, held and met as the four decimals it is
        // read back in, whichever way the fifth rounds it.
        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, "0.10", "1.54344", "1.54376")!;
        Assert.Equal(1.5434, buy.StopLoss);
        Assert.Equal(1.5438, buy.TakeProfit);
        Assert.Equal("Order #1: bought 0.10 at 1.5437, stop loss 1.5434, take profit 1.5438.", session.TradeNote.Text);
        Assert.Equal(new[] { "1.5434", "1.5438" }, OrderTables.Open(session)[0].Cells.Skip(4).Take(2));

        // The decimals are the ones a price of the symbol is written with.
        foreach (Symbol symbol in new[] { Symbol.GBPUSD, Symbol.USDJPY })
        {
            string written = TradeText.Price(symbol, 1.23456789);
            Assert.Equal(Instruments.PriceDigits(symbol), written.Length - written.IndexOf('.') - 1);
        }
    }

    [Fact]
    public void A_second_part_closed_at_another_price_is_noted_with_its_own_money()
    {
        AnalysisSession session = Replaying();
        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, "0.10", "", "")!;
        session.Replay.Pulse();
        Assert.True(session.CloseOrder(buy.Ticket, "0.04"));
        Assert.Equal("Order #1: closed 0.04 at 1.5495 for +23.20 USD, 0.06 still open.", session.TradeNote.Text);

        // Two ticks on the bid is a pip higher: this part's money is
        // its own, and not what the order has realised so far.
        Assert.Equal(2, session.Replay.Pulse() + session.Replay.Pulse());
        Assert.Equal(1.5496, session.Quote!.Value.Bid);
        Assert.True(session.CloseOrder(buy.Ticket, "0.03"));
        Assert.Equal("Order #1: closed 0.03 at 1.5496 for +17.70 USD, 0.03 still open.", session.TradeNote.Text);

        // The close of the rest gives the order's whole result.
        Assert.True(session.CloseOrder(buy.Ticket, "0.03"));
        Assert.Equal("Order #1 closed at 1.5496: +58.60 USD, +58.6 pips.", session.TradeNote.Text);
    }

    [Fact]
    public void An_order_is_closed_in_part_or_whole_by_the_lots_typed_and_the_note_gives_the_result()
    {
        AnalysisSession session = Replaying();
        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, "0.10", "", "")!;

        // The last day opens at 1.5495: fifty-eight pips above the buy.
        Assert.Equal(1, session.Replay.Pulse());

        Assert.True(session.CloseOrder(buy.Ticket, "0.04"));
        Assert.Equal(0.06, buy.CurrentVolume);
        Assert.Equal(
            new TradeNote("Order #1: closed 0.04 at 1.5495 for +23.20 USD, 0.06 still open.", TradeNoteKind.Done),
            session.TradeNote);

        Assert.False(session.CloseOrder(buy.Ticket, "0.07"));
        Assert.Equal(
            new TradeNote(
                "Not closed: the volume to close must be between 0.01 and the order's 0.06 lots, in steps of 0.01.",
                TradeNoteKind.Refused),
            session.TradeNote);
        Assert.False(session.CloseOrder(buy.Ticket, "half"));
        Assert.Equal("Not closed: the volume is not a number: half.", session.TradeNote.Text);

        // An empty box is told the most this order can close, which is not a ticket's hundred.
        Assert.False(session.CloseOrder(buy.Ticket, ""));
        Assert.Equal("Not closed: enter the volume to close, from 0.01 to the order's 0.06 lots.", session.TradeNote.Text);
        Assert.False(session.CloseOrder(buy.Ticket, "  "));
        Assert.Equal("Not closed: enter the volume to close, from 0.01 to the order's 0.06 lots.", session.TradeNote.Text);
        Assert.False(session.CloseOrder(buy.Ticket, "Infinity"));
        Assert.Equal("Not closed: the volume is not a number: Infinity.", session.TradeNote.Text);
        Assert.Equal(0.06, buy.CurrentVolume);

        // All that is open, typed, is the close.
        Assert.True(session.CloseOrder(buy.Ticket, "0,06"));
        Assert.False(buy.IsOpen);
        Assert.Equal(
            new TradeNote("Order #1 closed at 1.5495: +58.00 USD, +58.0 pips.", TradeNoteKind.Done),
            session.TradeNote);

        Assert.False(session.CloseOrder(buy.Ticket, "0.06"));
        Assert.Equal("Not closed: order #1 is already closed.", session.TradeNote.Text);
        Assert.False(session.CloseOrder(7, "0.01"));
        Assert.Equal("Not closed: there is no order #7.", session.TradeNote.Text);
    }

    [Fact]
    public void A_stop_and_a_target_met_by_a_tick_say_so_in_the_note()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Sell, "0.10", "1.5490", "");
        session.Replay.Pulse();
        Assert.Equal(
            new TradeNote("Order #1 stopped out at 1.5497: -62.00 USD, -62.0 pips.", TradeNoteKind.Done),
            session.TradeNote);

        session.Replay.Restart();
        Assert.Equal(TradeNoteKind.Hint, session.TradeNote.Kind);
        session.Replay.Play();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "1.5490");
        session.Replay.Pulse();
        Assert.Equal(
            new TradeNote("Order #1 took its profit at 1.5495: +58.00 USD, +58.0 pips.", TradeNoteKind.Done),
            session.TradeNote);

        // One tick that closes two orders names both, each with how
        // it closed and what it made.
        session.Replay.Restart();
        session.Replay.Play();
        session.PlaceOrder(OrderSide.Sell, "0.10", "1.5490", "");
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "1.5490");
        session.Replay.Pulse();
        Assert.Equal(
            new TradeNote("2 orders closed: #1 stop loss -62.00, #2 take profit +58.00 USD.", TradeNoteKind.Done),
            session.TradeNote);
        Assert.Equal(new[] { 1, 2 }, session.Orders.Swept.Select(order => order.Ticket));

        // A tick that closes nothing leaves the note as it was.
        session.Replay.Pulse();
        Assert.Equal("2 orders closed: #1 stop loss -62.00, #2 take profit +58.00 USD.", session.TradeNote.Text);
    }

    [Fact]
    public void A_pulse_whose_ticks_close_orders_one_after_another_names_every_one_of_them()
    {
        AnalysisSession session = Replaying();
        session.Replay.SetSpeed(60);

        // Sixty ticks to the pulse: the first, at 10:00, stops the sell
        // out, and the fiftieth, at 10:12, meets the buy's target.
        SimulatedOrder sell = session.PlaceOrder(OrderSide.Sell, "0.10", "1.5490", "")!;
        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, "0.10", "", "1.5500")!;
        SimulatedOrder kept = session.PlaceOrder(OrderSide.Buy, "0.30", "1.5300", "")!;
        Assert.Equal(60, session.Replay.Pulse());

        Assert.Equal(new DateTime(2010, 12, 31, 10, 0, 0), sell.CloseTime);
        Assert.Equal(new DateTime(2010, 12, 31, 10, 12, 0), buy.CloseTime);
        Assert.True(kept.IsOpen);
        Assert.Equal(
            new TradeNote("2 orders closed: #1 stop loss -62.00, #2 take profit +63.00 USD.", TradeNoteKind.Done),
            session.TradeNote);
    }

    [Fact]
    public void A_stop_met_a_pulse_after_another_is_noted_alone()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Sell, "0.10", "1.5490", "");
        session.Replay.Pulse();
        Assert.Equal("Order #1 stopped out at 1.5497: -62.00 USD, -62.0 pips.", session.TradeNote.Text);

        // Sold at 1.5495 and stopped a pip above the ask: the tick
        // after next reaches it, and the note is of this order alone.
        session.PlaceOrder(OrderSide.Sell, "0.10", "1.5498", "");
        session.Replay.Pulse();
        Assert.Equal("Order #2: sold 0.10 at 1.5495, stop loss 1.5498.", session.TradeNote.Text);
        session.Replay.Pulse();
        Assert.Equal("Order #2 stopped out at 1.5498: -3.00 USD, -3.0 pips.", session.TradeNote.Text);
        Assert.Equal(new[] { 2 }, session.Orders.Swept.Select(order => order.Ticket));
    }

    [Fact]
    public void A_replay_that_stops_says_how_many_orders_it_closed_and_the_next_one_starts_clean()
    {
        AnalysisSession session = Replaying();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        session.PlaceOrder(OrderSide.Sell, "0.10", "", "");
        session.Replay.Pulse();

        session.Replay.Stop();
        Assert.Equal(
            new TradeNote("Replay stopped: 2 open orders closed at the last price.", TradeNoteKind.Done),
            session.TradeNote);
        Assert.Equal(2, session.Orders.ClosedCount);

        session.Replay.Play();
        Assert.Equal(new TradeNote(ReplayHint, TradeNoteKind.Hint), session.TradeNote);
        Assert.Empty(session.Orders.Orders);

        // With nothing open, a stop has nothing to say of orders.
        session.Replay.Stop();
        Assert.Equal(new TradeNote(IdleHint, TradeNoteKind.Hint), session.TradeNote);

        session.Replay.Play();
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "");
        session.Replay.Stop();
        Assert.Equal("Replay stopped: 1 open order closed at the last price.", session.TradeNote.Text);
    }

    [Fact]
    public void The_editor_passes_a_ticket_to_the_session_it_holds_and_announces_each_answer()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        int announced = 0;
        editor.OrdersChanged += _ => announced++;

        Assert.False(editor.PlaceOrder(OrderSide.Buy, "0.10", "", ""));
        Assert.False(editor.CloseOrder(1, "0.10"));
        Assert.Equal(2, announced);

        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        Assert.False(editor.PlaceOrder(OrderSide.Buy, "0.10", "", ""));
        Assert.Equal(TradeNoteKind.Refused, session.TradeNote.Kind);

        editor.ToggleReplay();
        Assert.True(editor.PlaceOrder(OrderSide.Buy, "0.10", "", ""));
        Assert.True(editor.CloseOrder(1, "0.05"));
        Assert.False(editor.CloseOrder(1, "9"));
        Assert.True(editor.CloseOrder(1, "0.05"));
        Assert.Equal(7, announced);
        Assert.Equal(1, session.Orders.ClosedCount);
    }
}
