using System;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Trading;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The order book's arithmetic, on quotes handed to it and with no
/// session and no clock: where an order opens and closes, what a move is
/// worth in the four measures, what a decrease realises, which requests
/// are refused and why, and when a stop or a target closes an order.
/// </summary>
public class OrderEngineTests
{
    private static readonly DateTime T0 = new(2010, 12, 31, 10, 0, 0);

    /// <summary>A sterling quote two pips wide.</summary>
    private static Quote Q(double bid, int minute = 0)
        => new(T0.AddMinutes(minute), bid, Math.Round(bid + 0.0002, 10));

    private static OrderBook Book() => new(Symbol.GBPUSD);

    [Fact]
    public void A_buy_opens_at_the_ask_and_a_sell_at_the_bid()
    {
        OrderBook book = Book();

        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.25, Q(1.5000, minute: 1))!;

        Assert.Equal(1.5002, buy.OpenPrice);
        Assert.Equal(T0, buy.OpenTime);
        Assert.Equal(1, buy.Ticket);
        Assert.Equal(0.10, buy.InitialVolume);
        Assert.Equal(0.10, buy.CurrentVolume);
        Assert.True(buy.IsOpen);
        Assert.Null(buy.ClosePrice);
        Assert.Null(buy.CloseTime);
        Assert.Empty(buy.Fills);

        Assert.Equal(1.5000, sell.OpenPrice);
        Assert.Equal(T0.AddMinutes(1), sell.OpenTime);
        Assert.Equal(2, sell.Ticket);
        Assert.Equal(OrderSide.Sell, sell.Side);
        Assert.Equal(new[] { buy, sell }, book.Orders);
        Assert.Equal(2, book.OpenCount);
        Assert.Null(book.Refusal);
    }

    [Fact]
    public void A_buy_closes_at_the_bid_and_a_sell_at_the_ask_and_the_result_is_the_volume_times_the_move()
    {
        OrderBook book = Book();
        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.10, Q(1.5000))!;

        // Bought at 1.5002 and sold at 1.5014: twelve pips on a tenth of a lot.
        Assert.True(book.Close(buy.Ticket, Q(1.5014, minute: 5)));

        Assert.False(buy.IsOpen);
        Assert.Equal(0d, buy.CurrentVolume);
        Assert.Equal(1.5014, buy.ClosePrice);
        Assert.Equal(T0.AddMinutes(5), buy.CloseTime);
        Assert.Equal(0.00012, buy.Result(ResultMode.Raw), 10);
        Assert.Equal(12.00, buy.Result(ResultMode.Currency));
        Assert.Equal(12.0, buy.Result(ResultMode.Pips));
        Assert.Equal(120d, buy.Result(ResultMode.Points));
        Assert.Equal(new[] { new OrderFill(T0.AddMinutes(5), 0.10, 1.5014, FillReason.Trader) }, buy.Fills);

        // Sold at 1.5000 and bought back at the ask of 1.4990: ten pips.
        Assert.True(book.Close(sell.Ticket, Q(1.4988, minute: 6)));

        Assert.Equal(1.4990, sell.ClosePrice);
        Assert.Equal(10.00, sell.Result(ResultMode.Currency));
        Assert.Equal(10.0, sell.Result(ResultMode.Pips));
        Assert.Equal(100d, sell.Result(ResultMode.Points));

        // A closed order's result is its own, whatever the price is now.
        Assert.Equal(12.00, buy.Result(ResultMode.Currency, Q(1.6000)));
        Assert.Equal(0, book.OpenCount);
        Assert.Equal(2, book.ClosedCount);
    }

    [Fact]
    public void An_open_order_floats_at_the_price_it_would_close_at()
    {
        OrderBook book = Book();
        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.50, Q(1.5000))!;

        // At the quote it opened on, an order is down the spread.
        Assert.Equal(-2.0, buy.Result(ResultMode.Pips, Q(1.5000)));
        Assert.Equal(-2.00, buy.Result(ResultMode.Currency, Q(1.5000)));
        Assert.Equal(-2.0, sell.Result(ResultMode.Pips, Q(1.5000)));
        Assert.Equal(-10.00, sell.Result(ResultMode.Currency, Q(1.5000)));

        Assert.Equal(18.0, buy.Result(ResultMode.Pips, Q(1.5020)));
        Assert.Equal(18.00, buy.Result(ResultMode.Currency, Q(1.5020)));
        Assert.Equal(180d, buy.Result(ResultMode.Points, Q(1.5020)));
        Assert.Equal(-22.0, sell.Result(ResultMode.Pips, Q(1.5020)));
        Assert.Equal(-110.00, sell.Result(ResultMode.Currency, Q(1.5020)));

        // The pips of a move do not depend on the volume; the money
        // does, and the book's floating result is the open orders' sum.
        Assert.Equal(-92.00, book.Floating(Q(1.5020)));

        // With no price to hand, an open order has realised nothing yet.
        Assert.Equal(0d, buy.Result(ResultMode.Currency));
    }

    [Fact]
    public void A_decrease_realises_its_share_and_the_rest_stays_open()
    {
        OrderBook book = Book();
        SimulatedOrder order = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;

        // Three hundredths sold ten pips up.
        Assert.True(book.Decrease(order.Ticket, 0.03, Q(1.5012, minute: 1)));

        Assert.True(order.IsOpen);
        Assert.Equal(0.07, order.CurrentVolume);
        Assert.Equal(0.10, order.InitialVolume);
        Assert.Null(order.ClosePrice);
        Assert.Equal(3.00, order.Result(ResultMode.Currency));
        Assert.Equal(10.00, order.Result(ResultMode.Currency, Q(1.5012)));
        Assert.Equal(10.0, order.Result(ResultMode.Pips, Q(1.5012)));

        // The other seven hundredths twenty pips up: a decrease by all
        // that is left is the close.
        Assert.True(book.Decrease(order.Ticket, 0.07, Q(1.5022, minute: 2)));

        Assert.False(order.IsOpen);
        Assert.Equal(0d, order.CurrentVolume);
        Assert.Equal(1.5022, order.ClosePrice);
        Assert.Equal(T0.AddMinutes(2), order.CloseTime);
        Assert.Equal(0.00017, order.Result(ResultMode.Raw), 10);
        Assert.Equal(17.00, order.Result(ResultMode.Currency));
        Assert.Equal(17.0, order.Result(ResultMode.Pips));
        Assert.Equal(170d, order.Result(ResultMode.Points));
        Assert.Equal(
            new[]
            {
                new OrderFill(T0.AddMinutes(1), 0.03, 1.5012, FillReason.Trader),
                new OrderFill(T0.AddMinutes(2), 0.07, 1.5022, FillReason.Trader),
            },
            order.Fills);
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-0.10)]
    [InlineData(0.015)]
    [InlineData(0.001)]
    [InlineData(100.01)]
    [InlineData(double.NaN)]
    public void A_volume_that_is_no_number_of_hundredths_of_a_lot_is_refused(double volume)
    {
        OrderBook book = Book();

        Assert.Null(book.Open(OrderSide.Buy, volume, Q(1.5000)));

        Assert.Empty(book.Orders);
        Assert.Equal("the volume must be between 0.01 and 100 lots, in steps of 0.01", book.Refusal);

        // The next order that is taken is the book's first, and the
        // refusal is gone.
        Assert.Equal(1, book.Open(OrderSide.Buy, 0.01, Q(1.5000))!.Ticket);
        Assert.Null(book.Refusal);
        Assert.NotNull(book.Open(OrderSide.Sell, 100d, Q(1.5000)));
    }

    [Fact]
    public void A_stop_or_a_target_on_the_wrong_side_of_the_price_is_refused()
    {
        OrderBook book = Book();
        Quote now = Q(1.5000);

        Assert.Null(book.Open(OrderSide.Buy, 0.10, now, stopLoss: 1.5000));
        Assert.Equal("a buy's stop loss (1.5000) must be below the bid (1.5000)", book.Refusal);
        Assert.Null(book.Open(OrderSide.Sell, 0.10, now, stopLoss: 1.5002));
        Assert.Equal("a sell's stop loss (1.5002) must be above the ask (1.5002)", book.Refusal);

        // A target stands beyond the price the order opens at: a buy
        // opens at the ask and a sell at the bid, and a target at that
        // price or inside the spread is refused.
        foreach (double inside in new[] { 1.5000, 1.5001, 1.5002 })
        {
            Assert.Null(book.Open(OrderSide.Buy, 0.10, now, takeProfit: inside));
            Assert.Equal($"a buy's take profit ({inside:0.0000}) must be above the ask (1.5002)", book.Refusal);
            Assert.Null(book.Open(OrderSide.Sell, 0.10, now, takeProfit: inside));
            Assert.Equal($"a sell's take profit ({inside:0.0000}) must be below the bid (1.5000)", book.Refusal);
        }

        Assert.Empty(book.Orders);

        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.10, now, stopLoss: 1.4999, takeProfit: 1.5003)!;
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.10, now, stopLoss: 1.5003, takeProfit: 1.4999)!;
        Assert.Equal(1.4999, buy.StopLoss);
        Assert.Equal(1.5003, buy.TakeProfit);
        Assert.Equal(1.5003, sell.StopLoss);
        Assert.Equal(1.4999, sell.TakeProfit);
    }

    [Fact]
    public void A_take_profit_closes_an_order_at_a_gain_however_near_it_stands()
    {
        OrderBook book = Book();
        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.10, Q(1.5000), takeProfit: 1.5003)!;
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.10, Q(1.5000), takeProfit: 1.4999)!;

        // The nearest targets the book takes, each met exactly.
        Assert.Equal(1, book.Sweep(Q(1.5003)));
        Assert.Equal(FillReason.TakeProfit, buy.Fills.Single().Reason);
        Assert.Equal(1.0, buy.Result(ResultMode.Pips));
        Assert.Equal(1, book.Sweep(Q(1.4997)));
        Assert.Equal(FillReason.TakeProfit, sell.Fills.Single().Reason);
        Assert.Equal(1.0, sell.Result(ResultMode.Pips));

        TradeSummary summary = book.Summary();
        Assert.Equal(2, summary.Wins);
        Assert.Equal(0, summary.Losses);
    }

    [Fact]
    public void The_smallest_order_at_a_five_decimal_price_realises_what_it_floated()
    {
        OrderBook book = Book();
        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.01, Q(1.50000))!;
        Quote fourTenthsOfAPipUp = Q(1.50024);

        Assert.Equal(0.04, buy.Result(ResultMode.Currency, fourTenthsOfAPipUp));
        Assert.Equal(0.04, book.Floating(fourTenthsOfAPipUp));

        Assert.True(book.Close(buy.Ticket, fourTenthsOfAPipUp));
        Assert.Equal(0.04, buy.Result(ResultMode.Currency));
        Assert.Equal(0.4, buy.Result(ResultMode.Pips));
        Assert.Equal(0.04, book.Summary().Net);
    }

    [Fact]
    public void A_decrease_or_a_close_that_cannot_be_made_is_refused_and_changes_nothing()
    {
        OrderBook book = Book();
        SimulatedOrder order = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;

        Assert.False(book.Decrease(order.Ticket, 0.11, Q(1.5010)));
        Assert.Equal("the volume to close must be between 0.01 and the order's 0.10 lots, in steps of 0.01", book.Refusal);
        Assert.False(book.Decrease(order.Ticket, 0d, Q(1.5010)));
        Assert.False(book.Decrease(order.Ticket, 0.025, Q(1.5010)));
        Assert.Equal(0.10, order.CurrentVolume);
        Assert.Empty(order.Fills);

        Assert.False(book.Close(7, Q(1.5010)));
        Assert.Equal("there is no order #7", book.Refusal);
        Assert.False(book.Decrease(7, 0.01, Q(1.5010)));

        Assert.True(book.Close(order.Ticket, Q(1.5010)));
        Assert.Null(book.Refusal);
        Assert.False(book.Close(order.Ticket, Q(1.5020)));
        Assert.Equal("order #1 is already closed", book.Refusal);
        Assert.False(book.Decrease(order.Ticket, 0.01, Q(1.5020)));
        Assert.Equal(1.5010, order.ClosePrice);
        Assert.Single(order.Fills);
    }

    [Fact]
    public void A_buy_is_closed_when_the_bid_reaches_its_stop_or_its_target_at_the_price_then_quoted()
    {
        OrderBook book = Book();
        SimulatedOrder stopped = book.Open(OrderSide.Buy, 0.10, Q(1.5000), stopLoss: 1.4990, takeProfit: 1.5030)!;
        SimulatedOrder taken = book.Open(OrderSide.Buy, 0.10, Q(1.5000), stopLoss: 1.4950, takeProfit: 1.5030)!;

        Assert.Equal(0, book.Sweep(Q(1.4991, minute: 1)));
        Assert.True(stopped.IsOpen);

        // The bid at the stop itself closes it.
        Assert.Equal(1, book.Sweep(Q(1.4990, minute: 2)));
        Assert.False(stopped.IsOpen);
        Assert.Equal(1.4990, stopped.ClosePrice);
        Assert.Equal(-12.0, stopped.Result(ResultMode.Pips));
        Assert.Equal(new OrderFill(T0.AddMinutes(2), 0.10, 1.4990, FillReason.StopLoss), stopped.Fills.Single());
        Assert.True(taken.IsOpen);

        // A price that jumps past the target fills at the price, not at
        // the level.
        Assert.Equal(0, book.Sweep(Q(1.5029, minute: 3)));
        Assert.Equal(1, book.Sweep(Q(1.5041, minute: 4)));
        Assert.Equal(1.5041, taken.ClosePrice);
        Assert.Equal(39.0, taken.Result(ResultMode.Pips));
        Assert.Equal(FillReason.TakeProfit, taken.Fills.Single().Reason);

        // An order is closed once.
        Assert.Equal(0, book.Sweep(Q(1.4000, minute: 5)));
        Assert.Single(stopped.Fills);
        Assert.Single(taken.Fills);
    }

    [Fact]
    public void A_sell_is_closed_when_the_ask_reaches_its_stop_or_its_target()
    {
        OrderBook book = Book();
        SimulatedOrder stopped = book.Open(OrderSide.Sell, 0.10, Q(1.5000), stopLoss: 1.5010, takeProfit: 1.4980)!;
        SimulatedOrder taken = book.Open(OrderSide.Sell, 0.10, Q(1.5000), stopLoss: 1.5050, takeProfit: 1.4980)!;

        // The ask stands two pips above the bid: a bid of 1.5007 is an
        // ask of 1.5009, and one of 1.5008 an ask at the stop.
        Assert.Equal(0, book.Sweep(Q(1.5007)));
        Assert.Equal(1, book.Sweep(Q(1.5008)));
        Assert.Equal(1.5010, stopped.ClosePrice);
        Assert.Equal(-10.0, stopped.Result(ResultMode.Pips));
        Assert.Equal(FillReason.StopLoss, stopped.Fills.Single().Reason);

        Assert.Equal(0, book.Sweep(Q(1.4979)));
        Assert.Equal(1, book.Sweep(Q(1.4978)));
        Assert.Equal(1.4980, taken.ClosePrice);
        Assert.Equal(20.0, taken.Result(ResultMode.Pips));
        Assert.Equal(FillReason.TakeProfit, taken.Fills.Single().Reason);
    }

    [Fact]
    public void An_order_with_no_stop_and_no_target_is_closed_by_no_price()
    {
        OrderBook book = Book();
        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.10, Q(1.5000))!;

        Assert.Null(buy.StopLoss);
        Assert.Null(buy.TakeProfit);
        Assert.Null(sell.StopLoss);
        Assert.Null(sell.TakeProfit);
        Assert.Equal(0, book.Sweep(Q(0.0001)));
        Assert.Equal(0, book.Sweep(Q(9.0000)));
        Assert.True(buy.IsOpen);
        Assert.True(sell.IsOpen);
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-1d)]
    [InlineData(-0.0001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_stop_or_a_target_that_is_no_price_above_zero_is_refused(double level)
    {
        OrderBook book = Book();
        Quote now = Q(1.5000);

        foreach (OrderSide side in new[] { OrderSide.Buy, OrderSide.Sell })
        {
            Assert.Null(book.Open(side, 0.10, now, stopLoss: level));
            Assert.Equal("a stop loss must be a price above zero", book.Refusal);
            Assert.Null(book.Open(side, 0.10, now, takeProfit: level));
            Assert.Equal("a take profit must be a price above zero", book.Refusal);

            // A proper stop beside it does not carry it through.
            double stop = side == OrderSide.Buy ? 1.4990 : 1.5010;
            Assert.Null(book.Open(side, 0.10, now, stopLoss: stop, takeProfit: level));
            Assert.Equal("a take profit must be a price above zero", book.Refusal);
        }

        Assert.Empty(book.Orders);

        // Nothing was taken, so the next order is the book's first. The
        // smallest price there is, is a level like any other.
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.10, now, takeProfit: 0.0001)!;
        Assert.Equal(1, sell.Ticket);
        Assert.Equal(0.0001, sell.TakeProfit);
        Assert.Null(book.Refusal);
    }

    [Fact]
    public void A_volume_is_kept_in_hundredths_of_a_lot_where_it_is_opened_and_where_it_is_filled()
    {
        OrderBook book = Book();
        double threeTenths = 0.1 + 0.2;
        Assert.NotEqual(0.3, threeTenths);
        Assert.NotEqual(0.6, threeTenths + 0.3);

        SimulatedOrder order = book.Open(OrderSide.Buy, threeTenths + 0.3, Q(1.5000))!;
        Assert.Equal(0.6, order.InitialVolume);
        Assert.Equal(0.6, order.CurrentVolume);

        Assert.True(book.Decrease(order.Ticket, threeTenths, Q(1.5012, minute: 1)));
        Assert.Equal(0.3, order.Fills.Single().Volume);
        Assert.Equal(0.3, order.CurrentVolume);

        // The other three tenths, summed the same way, are all that is
        // left and close the order.
        Assert.True(book.Decrease(order.Ticket, threeTenths, Q(1.5012, minute: 2)));
        Assert.False(order.IsOpen);
        Assert.Equal(new[] { 0.3, 0.3 }, order.Fills.Select(fill => fill.Volume));
        Assert.Equal(60.00, order.Result(ResultMode.Currency));
        Assert.Equal(10.0, order.Result(ResultMode.Pips));
    }

    [Fact]
    public void The_summary_counts_the_closed_orders_and_the_open_ones_float()
    {
        OrderBook book = Book();
        Assert.Equal(new TradeSummary(0, 0, 0, 0d, 0d, 0d, "USD"), book.Summary());
        Assert.Equal("none", book.Describe());

        SimulatedOrder won = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        SimulatedOrder lost = book.Open(OrderSide.Sell, 0.05, Q(1.5000))!;
        SimulatedOrder flat = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        SimulatedOrder open = book.Open(OrderSide.Buy, 1.00, Q(1.5000))!;
        book.Close(won.Ticket, Q(1.5014));
        book.Close(lost.Ticket, Q(1.5008));
        book.Close(flat.Ticket, Q(1.5002));

        // Twelve dollars won, five lost on the sell bought back ten pips
        // up at half the volume, and one closed where it opened.
        Assert.Equal(12.00, won.Result(ResultMode.Currency));
        Assert.Equal(-5.00, lost.Result(ResultMode.Currency));
        Assert.Equal(0.00, flat.Result(ResultMode.Currency));
        Assert.Equal(new TradeSummary(3, 1, 1, 12.00, -5.00, 7.00, "USD"), book.Summary());
        Assert.Equal(1, book.OpenCount);
        Assert.Equal(3, book.ClosedCount);
        Assert.Equal(80.00, book.Floating(Q(1.5010)));
        Assert.True(open.IsOpen);
        Assert.Equal("1 open, 3 closed, net 7.00 USD", book.Describe());
    }

    [Fact]
    public void A_part_closed_out_of_an_open_order_is_realised_at_once_and_only_the_open_volume_floats()
    {
        OrderBook book = Book();
        SimulatedOrder order = book.Open(OrderSide.Buy, 1.00, Q(1.5000))!;

        // Six tenths of a lot bought at 1.5002 and sold ten pips up:
        // sixty dollars, in the net while the order is still open.
        Assert.True(book.Decrease(order.Ticket, 0.60, Q(1.5012)));
        Assert.True(order.IsOpen);
        Assert.Equal(60.00, order.Result(ResultMode.Currency));
        Assert.Equal(new TradeSummary(0, 0, 0, 60.00, 0d, 60.00, "USD"), book.Summary());
        Assert.Equal("1 open, 0 closed, net 60.00 USD", book.Describe());

        // Only the four tenths still open float: nothing at the price
        // they were bought at, and eighty dollars down twenty pips under.
        Assert.Equal(0.00, book.Floating(Q(1.5002)));
        Assert.Equal(-80.00, book.Floating(Q(1.4982)));

        // The net and the floating result are the order's whole result.
        Assert.Equal(-20.00, order.Result(ResultMode.Currency, Q(1.4982)));
        Assert.Equal(
            order.Result(ResultMode.Currency, Q(1.4982)), book.Summary().Net + book.Floating(Q(1.4982)), 2);

        // Closed there, the order is one losing trade of twenty dollars.
        Assert.True(book.Close(order.Ticket, Q(1.4982)));
        Assert.Equal(new TradeSummary(1, 0, 1, 0d, -20.00, -20.00, "USD"), book.Summary());
        Assert.Equal(0d, book.Floating(Q(1.4982)));
    }

    [Fact]
    public void Closing_all_closes_each_open_order_at_its_own_side_and_clearing_starts_the_tickets_again()
    {
        OrderBook book = Book();
        SimulatedOrder buy = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        SimulatedOrder sell = book.Open(OrderSide.Sell, 0.10, Q(1.5000))!;
        SimulatedOrder closed = book.Open(OrderSide.Buy, 0.10, Q(1.5000))!;
        book.Close(closed.Ticket, Q(1.5005));

        Assert.Equal(2, book.CloseAll(Q(1.5010, minute: 9), FillReason.ReplayStopped));

        Assert.Equal(1.5010, buy.ClosePrice);
        Assert.Equal(1.5012, sell.ClosePrice);
        Assert.Equal(FillReason.ReplayStopped, buy.Fills.Single().Reason);
        Assert.Equal(FillReason.ReplayStopped, sell.Fills.Single().Reason);
        Assert.Equal(FillReason.Trader, closed.Fills.Single().Reason);
        Assert.Equal(1.5005, closed.ClosePrice);
        Assert.Equal(0, book.CloseAll(Q(1.5020), FillReason.ReplayStopped));
        Assert.Equal(3, book.ClosedCount);

        book.Clear();

        Assert.Empty(book.Orders);
        Assert.Equal("none", book.Describe());
        Assert.Equal(1, book.Open(OrderSide.Buy, 0.10, Q(1.5000))!.Ticket);
    }

    [Fact]
    public void A_yen_pair_counts_a_pip_as_a_hundredth_and_its_money_in_yen()
    {
        var book = new OrderBook(Symbol.USDJPY);
        var open = new Quote(T0, 82.50, 82.52);
        var close = new Quote(T0.AddMinutes(1), 82.62, 82.64);

        SimulatedOrder order = book.Open(OrderSide.Buy, 0.10, open)!;
        book.Close(order.Ticket, close);

        // Bought at 82.52 and sold at 82.62: ten pips, a thousand yen on
        // a tenth of a lot. The money is not converted to dollars.
        Assert.Equal(10.0, order.Result(ResultMode.Pips));
        Assert.Equal(100d, order.Result(ResultMode.Points));
        Assert.Equal(1000.00, order.Result(ResultMode.Currency));
        Assert.Equal("JPY", book.Summary().Currency);
        Assert.Equal("0 open, 1 closed, net 1000.00 JPY", book.Describe());
    }
}
