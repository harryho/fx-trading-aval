using System;
using System.Collections.Generic;
using System.Globalization;

namespace Fxpa.Core.Trading;

/// <summary>
/// A book's orders in a line of figures. The counts are of closed
/// orders: how many, and how many of them won and lost - one closed
/// where it opened is neither. The money is what the fills have
/// realised, in the symbol's quote currency, so a part closed out of an
/// order still open is counted from that fill on: with the gains while
/// the order has realised a gain, and with the losses while a loss.
/// </summary>
public readonly record struct TradeSummary(
    int Trades, int Wins, int Losses, double GrossProfit, double GrossLoss, double Net, string Currency);

/// <summary>
/// A symbol's simulated orders, open and closed: the list is the
/// history as well, and an order leaves it only when the book is
/// emptied. The book holds no price and no clock; every request comes
/// with the quote it fills at. A request it cannot meet changes nothing
/// and leaves the reason to be read.
/// </summary>
public sealed class OrderBook
{
    public const double MinVolume = 0.01d;
    public const double MaxVolume = 100d;

    private const string VolumeRefusal = "the volume must be between 0.01 and 100 lots, in steps of 0.01";

    private readonly Symbol _symbol;
    private readonly List<SimulatedOrder> _orders = new();
    private readonly List<SimulatedOrder> _swept = new();
    private int _nextTicket = 1;

    public OrderBook(Symbol symbol)
    {
        _symbol = symbol;
    }

    /// <summary>Every order since the book was last emptied, in the order they were opened.</summary>
    public IReadOnlyList<SimulatedOrder> Orders => _orders;

    public int OpenCount
    {
        get
        {
            int open = 0;
            foreach (SimulatedOrder order in _orders)
            {
                open += order.IsOpen ? 1 : 0;
            }

            return open;
        }
    }

    public int ClosedCount => _orders.Count - OpenCount;

    /// <summary>Why the last request was refused, or none when it was met.</summary>
    public string? Refusal { get; private set; }

    /// <summary>The orders the last sweep closed on a stop or a target.</summary>
    public IReadOnlyList<SimulatedOrder> Swept => _swept;

    /// <summary>
    /// Opens a market order at the quote: a buy at the ask, a sell at
    /// the bid, with a stop loss, a take profit, both or neither. A
    /// level is taken to the decimals a price is written to before it
    /// is held against the quote, so the level an order's row shows is
    /// the one that was checked and the one a tick is held against.
    /// The answer is the order, or none with the refusal set.
    /// </summary>
    public SimulatedOrder? Open(
        OrderSide side, double volume, Quote quote, double? stopLoss = null, double? takeProfit = null)
    {
        stopLoss = AsWritten(stopLoss);
        takeProfit = AsWritten(takeProfit);
        string? refusal = VolumeRefusalFor(volume) ?? StopsRefusal(side, quote, stopLoss, takeProfit);
        if (refusal is not null)
        {
            Refusal = refusal;
            return null;
        }

        var order = new SimulatedOrder(_nextTicket++, _symbol, side, volume, quote, stopLoss, takeProfit);
        _orders.Add(order);
        Refusal = null;
        return order;
    }

    /// <summary>
    /// Closes part of an open order at the quote, a buy at the bid and
    /// a sell at the ask; a decrease by all that is open closes it.
    /// </summary>
    public bool Decrease(int ticket, double volume, Quote quote)
    {
        if (Find(ticket) is not { } order)
        {
            return false;
        }

        if (!Tradable(volume, order.CurrentVolume))
        {
            return Refuse(
                "the volume to close must be between 0.01 and the order's "
                + order.CurrentVolume.ToString("0.00", CultureInfo.InvariantCulture) + " lots, in steps of 0.01");
        }

        order.Fill(volume, quote, FillReason.Trader);
        Refusal = null;
        return true;
    }

    /// <summary>Closes all that is open of an order at the quote.</summary>
    public bool Close(int ticket, Quote quote)
        => Find(ticket) is { } order && Decrease(ticket, order.CurrentVolume, quote);

    /// <summary>
    /// Checks the open orders against the quote: a buy is closed when
    /// the bid is at or under its stop, or at or over its target, and a
    /// sell when the ask is at or over its stop, or at or under its
    /// target. The order closes at the quote, not at the level, so a
    /// price that jumps past a level fills where it lands. The answer
    /// is how many orders were closed.
    /// </summary>
    public int Sweep(Quote quote)
    {
        int closed = 0;
        _swept.Clear();
        foreach (SimulatedOrder order in _orders)
        {
            if (!order.IsOpen)
            {
                continue;
            }

            bool buy = order.Side == OrderSide.Buy;
            bool stopped = order.StopLoss is not null
                           && (buy ? quote.Bid <= order.StopLoss : quote.Ask >= order.StopLoss);
            bool taken = order.TakeProfit is not null
                         && (buy ? quote.Bid >= order.TakeProfit : quote.Ask <= order.TakeProfit);
            if (stopped || taken)
            {
                order.Fill(order.CurrentVolume, quote, stopped ? FillReason.StopLoss : FillReason.TakeProfit);
                _swept.Add(order);
                closed++;
            }
        }

        return closed;
    }

    /// <summary>Closes every open order at the quote; the answer is how many.</summary>
    public int CloseAll(Quote quote, FillReason reason)
    {
        int closed = 0;
        foreach (SimulatedOrder order in _orders)
        {
            if (order.IsOpen)
            {
                order.Fill(order.CurrentVolume, quote, reason);
                closed++;
            }
        }

        return closed;
    }

    /// <summary>Empties the book: the next order is its first again.</summary>
    public void Clear()
    {
        _orders.Clear();
        _swept.Clear();
        _nextTicket = 1;
        Refusal = null;
    }

    /// <summary>
    /// What closing the volume still open at the quote would add, in the
    /// quote currency. What a partial close has realised is not in it:
    /// that is in the summary's net, and the two together are the whole
    /// result of every order.
    /// </summary>
    public double Floating(Quote quote)
    {
        double floating = 0d;
        foreach (SimulatedOrder order in _orders)
        {
            if (order.IsOpen)
            {
                floating += order.Result(ResultMode.Raw, quote) - order.Result(ResultMode.Raw);
            }
        }

        return Math.Round(floating * Instruments.LotSize, 2);
    }

    public TradeSummary Summary()
    {
        int trades = 0;
        int wins = 0;
        int losses = 0;
        double profit = 0d;
        double loss = 0d;
        foreach (SimulatedOrder order in _orders)
        {
            int closed = order.IsOpen ? 0 : 1;
            double realised = order.Result(ResultMode.Currency);
            trades += closed;
            if (realised > 0d)
            {
                wins += closed;
                profit += realised;
            }
            else if (realised < 0d)
            {
                losses += closed;
                loss += realised;
            }
        }

        return new TradeSummary(
            trades, wins, losses, Math.Round(profit, 2), Math.Round(loss, 2), Math.Round(profit + loss, 2),
            Instruments.QuoteCurrency(_symbol));
    }

    /// <summary>The book in a line for the diagnostics, and "none" while it is empty.</summary>
    public string Describe()
    {
        if (_orders.Count == 0)
        {
            return "none";
        }

        TradeSummary summary = Summary();
        return OpenCount + " open, " + summary.Trades + " closed, net "
               + summary.Net.ToString("0.00", CultureInfo.InvariantCulture) + " " + summary.Currency;
    }

    /// <summary>Records why a request was not met; the answer is always no.</summary>
    internal bool Refuse(string reason)
    {
        Refusal = reason;
        return false;
    }

    /// <summary>
    /// Whether a level a request names is a price. No level at all is
    /// said by naming none: nought is not read as none, so a level
    /// typed as nought or under it is refused and not silently dropped.
    /// </summary>
    private static bool IsAPrice(double level) => level > 0d && double.IsFinite(level);

    private double? AsWritten(double? level)
        => level is { } price && double.IsFinite(price)
            ? Math.Round(price, Instruments.PriceDigits(_symbol), MidpointRounding.AwayFromZero)
            : level;

    public static string? VolumeRefusalFor(double volume) => Tradable(volume, MaxVolume) ? null : VolumeRefusal;

    /// <summary>Whether a volume is a whole number of hundredths of a lot, from one of them up to the most allowed.</summary>
    private static bool Tradable(double volume, double most)
    {
        double hundredths = volume * 100d;
        return volume >= MinVolume && volume <= most + 1e-9
               && Math.Abs(hundredths - Math.Round(hundredths)) < 1e-6;
    }

    private string? StopsRefusal(OrderSide side, Quote quote, double? stopLoss, double? takeProfit)
    {
        if (stopLoss is { } stop && !IsAPrice(stop))
        {
            return "a stop loss must be a price above zero";
        }

        if (takeProfit is { } target && !IsAPrice(target))
        {
            return "a take profit must be a price above zero";
        }

        // A level that is not named compares as false with any price.
        // A stop is held against the price the order would close at,
        // and a target against the price it opens at: one inside the
        // spread would close the order at a loss and call it a profit.
        if (side == OrderSide.Buy)
        {
            if (stopLoss >= quote.Bid)
            {
                return WrongSide("a buy's stop loss", stopLoss.Value, "below the bid", quote.Bid);
            }

            return takeProfit <= quote.Ask
                ? WrongSide("a buy's take profit", takeProfit.Value, "above the ask", quote.Ask)
                : null;
        }

        if (stopLoss <= quote.Ask)
        {
            return WrongSide("a sell's stop loss", stopLoss.Value, "above the ask", quote.Ask);
        }

        return takeProfit >= quote.Bid
            ? WrongSide("a sell's take profit", takeProfit.Value, "below the bid", quote.Bid)
            : null;
    }

    // Both figures are in the refusal, the level as it was read and the
    // price it was held against, so the trader need look up neither.
    private string WrongSide(string level, double read, string side, double price)
        => level + " (" + Written(read) + ") must be " + side + " (" + Written(price) + ")";

    private string Written(double price)
        => price.ToString(AppConst.MessageFormatFor(_symbol), CultureInfo.InvariantCulture).Trim();

    private SimulatedOrder? Find(int ticket)
    {
        foreach (SimulatedOrder order in _orders)
        {
            if (order.Ticket != ticket)
            {
                continue;
            }

            if (!order.IsOpen)
            {
                Refuse("order #" + ticket + " is already closed");
                return null;
            }

            return order;
        }

        Refuse("there is no order #" + ticket);
        return null;
    }
}
