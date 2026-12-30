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
    [InlineData(OrderSide.Buy, "0.10", "1.5435", "", "a buy's stop loss must be below the bid")]
    [InlineData(OrderSide.Buy, "0.10", "", "1.5437", "a buy's take profit must be above the ask")]
    [InlineData(OrderSide.Sell, "0.10", "1.5437", "", "a sell's stop loss must be above the ask")]
    [InlineData(OrderSide.Sell, "0.10", "", "1.5435", "a sell's take profit must be below the bid")]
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
        Assert.False(session.CloseOrder(buy.Ticket, ""));
        Assert.Equal("Not closed: enter a volume in lots, from 0.01 to 100.", session.TradeNote.Text);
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

        session.Replay.Restart();
        session.Replay.Play();
        session.PlaceOrder(OrderSide.Sell, "0.10", "1.5490", "");
        session.PlaceOrder(OrderSide.Buy, "0.10", "", "1.5490");
        session.Replay.Pulse();
        Assert.Equal(
            new TradeNote("2 orders closed on their stops and targets.", TradeNoteKind.Done),
            session.TradeNote);
        Assert.Equal(new[] { 1, 2 }, session.Orders.Swept.Select(order => order.Ticket));

        // A tick that closes nothing leaves the note as it was.
        session.Replay.Pulse();
        Assert.Equal("2 orders closed on their stops and targets.", session.TradeNote.Text);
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
