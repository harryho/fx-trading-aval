using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The session's orders, on the bundled history and with no window: an
/// order fills at the replay's price, every tick of a pulse is checked
/// against the stops, and the book lives as long as its replay does.
/// </summary>
public class SessionTradingTests
{
    private static AnalysisSession Loaded()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        return session;
    }

    [Fact]
    public void An_order_is_refused_until_a_replay_is_under_way_and_then_fills_at_its_price()
    {
        AnalysisSession session = Loaded();

        Assert.Null(session.PlaceOrder(OrderSide.Buy, 0.10));
        Assert.Equal(AnalysisSession.NoReplayRefusal, session.Orders.Refusal);
        Assert.Empty(session.Orders.Orders);

        // The replay starts on the close of 30 December, 1.5435.
        session.Replay.Play();
        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, 0.10)!;
        SimulatedOrder sell = session.PlaceOrder(OrderSide.Sell, 0.20, stopLoss: 1.5600, takeProfit: 1.5300)!;

        Assert.Equal(1.5437, buy.OpenPrice);
        Assert.Equal(new DateTime(2010, 12, 30, 23, 59, 0), buy.OpenTime);
        Assert.Equal(1.5435, sell.OpenPrice);
        Assert.Equal(1.5600, sell.StopLoss);
        Assert.Null(session.Orders.Refusal);

        // An order may be placed and closed while the replay is paused.
        session.Replay.Pause();
        Assert.True(session.DecreaseOrder(sell.Ticket, 0.05));
        Assert.Equal(0.15, sell.CurrentVolume);
        Assert.True(session.CloseOrder(buy.Ticket));
        Assert.Equal(1.5435, buy.ClosePrice);
        Assert.Equal(-2.0, buy.Result(ResultMode.Pips));
        Assert.NotNull(session.PlaceOrder(OrderSide.Buy, 0.01));

        // The book's own refusals come through as they are.
        Assert.Null(session.PlaceOrder(OrderSide.Buy, 0d));
        Assert.StartsWith("the volume must be", session.Orders.Refusal);
        Assert.False(session.CloseOrder(99));
        Assert.Equal("there is no order #99", session.Orders.Refusal);
        Assert.Null(session.PlaceOrder(OrderSide.Buy, 0.10, stopLoss: 0d));
        Assert.Equal("a stop loss must be a price above zero", session.Orders.Refusal);
        Assert.Null(session.PlaceOrder(OrderSide.Sell, 0.10, takeProfit: -1d));
        Assert.Equal("a take profit must be a price above zero", session.Orders.Refusal);
    }

    [Fact]
    public void A_session_with_no_price_refuses_a_decrease_and_a_close_and_says_why()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        Assert.Null(session.Quote);

        Assert.False(session.DecreaseOrder(1, 0.01));
        Assert.Equal(AnalysisSession.NoReplayRefusal, session.Orders.Refusal);

        session.Orders.Clear();
        Assert.Null(session.Orders.Refusal);
        Assert.False(session.CloseOrder(1));
        Assert.Equal(AnalysisSession.NoReplayRefusal, session.Orders.Refusal);

        session.Orders.Clear();
        Assert.Null(session.PlaceOrder(OrderSide.Buy, 0.01));
        Assert.Equal(AnalysisSession.NoReplayRefusal, session.Orders.Refusal);
        Assert.Empty(session.Orders.Orders);
    }

    [Fact]
    public void Every_tick_of_a_pulse_is_checked_so_a_level_touched_inside_it_closes_the_order()
    {
        AnalysisSession session = Loaded();
        session.Replay.Play();
        session.Replay.SetSpeed(60);

        // The sixty ticks the first pulse will play, from a feed of the
        // test's own: the highest ask among them, and where they end.
        var feed = new ReplayFeed(DrawingFixture.BundledBars(), Instruments.Spread(Symbol.GBPUSD));
        feed.Start(2640);
        var asks = new List<Quote>();
        for (int tick = 0; tick < 60 && feed.Step(); tick++)
        {
            asks.Add(feed.Current);
        }

        double highest = asks.Max(quote => quote.Ask);
        Quote first = asks.First(quote => quote.Ask == highest);
        Assert.True(asks[59].Ask < highest, "the pulse ends at its highest ask, and proves nothing");

        // A sell stopped at that ask: only the tick that touches it
        // closes the order.
        SimulatedOrder sell = session.PlaceOrder(OrderSide.Sell, 0.10, stopLoss: highest)!;
        Assert.Equal(60, session.Replay.Pulse());

        Assert.False(sell.IsOpen);
        Assert.Equal(highest, sell.ClosePrice);
        Assert.Equal(first.Time, sell.CloseTime);
        Assert.Equal(FillReason.StopLoss, sell.Fills.Single().Reason);
        Assert.Equal(asks[59], session.Quote);
    }

    [Fact]
    public void A_target_the_price_jumps_over_fills_at_the_price_the_jump_lands_on()
    {
        AnalysisSession session = Loaded();
        session.Replay.Play();

        // Bought at 1.5437 for 1.5490; the next day opens at 1.5495.
        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, 0.10, takeProfit: 1.5490)!;
        Assert.Equal(1, session.Replay.Pulse());

        Assert.False(buy.IsOpen);
        Assert.Equal(1.5495, buy.ClosePrice);
        Assert.Equal(new DateTime(2010, 12, 31, 10, 0, 0), buy.CloseTime);
        Assert.Equal(58.0, buy.Result(ResultMode.Pips));
        Assert.Equal(58.00, buy.Result(ResultMode.Currency));
        Assert.Equal(FillReason.TakeProfit, buy.Fills.Single().Reason);
    }

    [Fact]
    public void A_step_checks_its_ticks_as_a_pulse_does()
    {
        AnalysisSession session = Loaded();
        session.Replay.Play();
        SimulatedOrder buy = session.PlaceOrder(OrderSide.Buy, 0.10, takeProfit: 1.5490)!;

        Assert.True(session.Replay.StepBar());

        Assert.False(buy.IsOpen);
        Assert.Equal(1.5495, buy.ClosePrice);
    }

    [Fact]
    public void The_book_lives_as_long_as_its_replay_stop_closes_what_is_open_and_a_new_start_empties_it()
    {
        AnalysisSession session = Loaded();
        session.Replay.Play();
        SimulatedOrder kept = session.PlaceOrder(OrderSide.Buy, 0.10)!;
        SimulatedOrder closed = session.PlaceOrder(OrderSide.Sell, 0.10)!;
        session.Replay.Pulse();
        session.CloseOrder(closed.Ticket);
        session.Replay.SetSpeed(10);
        session.Replay.Pulse();
        Quote atStop = session.Quote!.Value;

        // Stop closes the open order at the price then quoted, and the
        // run's orders stay to be read.
        session.Replay.Stop();

        Assert.False(kept.IsOpen);
        Assert.Equal(atStop.Bid, kept.ClosePrice);
        Assert.Equal(atStop.Time, kept.CloseTime);
        Assert.Equal(FillReason.ReplayStopped, kept.Fills.Single().Reason);
        Assert.Equal(FillReason.Trader, closed.Fills.Single().Reason);
        Assert.Equal(2, session.Orders.ClosedCount);
        Assert.Equal(2, session.Orders.Summary().Trades);
        Assert.Null(session.PlaceOrder(OrderSide.Buy, 0.10));
        Assert.Equal(AnalysisSession.NoReplayRefusal, session.Orders.Refusal);

        // The next run starts with an empty book and its first ticket.
        session.Replay.Play();
        Assert.Empty(session.Orders.Orders);
        Assert.Equal(1, session.PlaceOrder(OrderSide.Buy, 0.10)!.Ticket);

        // A restart goes back before every fill, so it empties the book too.
        session.Replay.Restart();
        Assert.Empty(session.Orders.Orders);

        // And so does a history loaded over the one being replayed.
        session.PlaceOrder(OrderSide.Buy, 0.10);
        session.LoadBars(DrawingFixture.BundledBars());
        Assert.Empty(session.Orders.Orders);
    }

    [Fact]
    public void The_orders_outlive_a_pause_a_change_of_period_and_the_replays_end()
    {
        AnalysisSession session = Loaded();
        session.Replay.Play();
        SimulatedOrder order = session.PlaceOrder(OrderSide.Buy, 0.10)!;

        session.Replay.Pause();
        session.SetPeriod(Interval.MIN15);
        session.Replay.Play();
        session.Replay.SetSpeed(60);
        while (session.Replay.IsPlaying)
        {
            session.Replay.Pulse();
        }

        // The history ended at 1.5592 with the order still open: it can
        // be closed there, at the last price.
        Assert.True(session.Replay.AtEnd);
        Assert.True(order.IsOpen);
        Assert.Equal(155.0, order.Result(ResultMode.Pips, session.Quote));
        Assert.True(session.CloseOrder(order.Ticket));
        Assert.Equal(1.5592, order.ClosePrice);
        Assert.Equal(155.00, order.Result(ResultMode.Currency));
    }

    [Fact]
    public void The_diagnostics_count_the_orders_and_their_net_result()
    {
        AnalysisSession session = Loaded();
        Assert.Contains(new KeyValuePair<string, string>("orders", "none"), session.Snapshot().Describe());

        session.Replay.Play();
        SimulatedOrder order = session.PlaceOrder(OrderSide.Buy, 0.10)!;
        Assert.Contains(new KeyValuePair<string, string>("orders", "1 open, 0 closed, net 0.00 USD"), session.Snapshot().Describe());

        session.CloseOrder(order.Ticket);
        Assert.EndsWith(
            " · orders: 0 open, 1 closed, net -2.00 USD · last order act: Order #1 closed at 1.5435: -2.00 USD, -2.0 pips.",
            session.Snapshot().DescribeOnOneLine());
    }
}
