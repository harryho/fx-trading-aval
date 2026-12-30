using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Trading;

namespace Fxpa.Core.Session;

/// <summary>What a trade note is: guidance, an act done, or an act refused.</summary>
public enum TradeNoteKind
{
    Hint,
    Done,
    Refused,
}

/// <summary>The one line the trading surface says to the trader.</summary>
public readonly record struct TradeNote(string Text, TradeNoteKind Kind);

/// <summary>
/// The session's simulated orders. They fill at the replay's price and
/// at no other, so the book lives as long as its replay: a start and a
/// restart empty it, and a stop closes what is open. Every act on an
/// order, the trader's or a stop's, leaves a note of what happened, or
/// of why it did not.
/// </summary>
public sealed partial class AnalysisSession
{
    public const string NoReplayRefusal = "no replay is under way: an order fills at a replay's price";

    private readonly List<SimulatedOrder> _closedByTicks = new();
    private OrderBook? _orders;
    private TradeNote? _note;

    /// <summary>The session's orders, open and closed, of the replay under way or the last one stopped.</summary>
    public OrderBook Orders => _orders ??= new OrderBook(Symbol);

    /// <summary>
    /// What the trading surface says now: the last act on an order and
    /// its outcome, and before any act what a trader can do next.
    /// </summary>
    public TradeNote TradeNote
    {
        get
        {
            if (_note is { } note)
            {
                return note;
            }

            if (_sourceBars.Count == 0)
            {
                return new TradeNote(
                    "No history is loaded for " + Symbol + ": there is no price to trade at.", TradeNoteKind.Hint);
            }

            return new TradeNote(
                Replay.IsActive
                    ? "Buy opens at the ask and Sell at the bid. A stop loss and a take profit are optional."
                    : "Start a replay to trade (Play, F5): an order fills at the replay's price.",
                TradeNoteKind.Hint);
        }
    }

    /// <summary>
    /// Every act on the session's orders as the chart marks it, in the
    /// order of the book: an order's opening, then each of its fills,
    /// each at the bar of the session's period it happened in.
    /// </summary>
    public IReadOnlyList<OrderMark> OrderMarks()
    {
        if (_orders is null || _orders.Orders.Count == 0 || _bars.Count == 0)
        {
            return Array.Empty<OrderMark>();
        }

        var marks = new List<OrderMark>();
        foreach (SimulatedOrder order in _orders.Orders)
        {
            bool buy = order.Side == OrderSide.Buy;
            marks.Add(new OrderMark(BarAt(order.OpenTime), buy, Opening: true));
            foreach (OrderFill fill in order.Fills)
            {
                marks.Add(new OrderMark(BarAt(fill.Time), !buy, Opening: false));
            }
        }

        return marks;
    }

    /// <summary>
    /// Opens a market order at the replay's price now. The answer is
    /// the order, or none with the book's refusal set.
    /// </summary>
    public SimulatedOrder? PlaceOrder(OrderSide side, double volume, double? stopLoss = null, double? takeProfit = null)
    {
        SimulatedOrder? order = null;
        if (!Replay.IsActive || Quote is not { } quote)
        {
            Orders.Refuse(NoReplayRefusal);
        }
        else
        {
            order = Orders.Open(side, volume, quote, stopLoss, takeProfit);
        }

        if (order is null)
        {
            Refused("Not placed");
            return null;
        }

        string levels = (order.StopLoss is { } stop ? ", stop loss " + TradeText.Price(Symbol, stop) : string.Empty)
                        + (order.TakeProfit is { } target ? ", take profit " + TradeText.Price(Symbol, target) : string.Empty);
        Done("Order #" + order.Ticket + ": " + (side == OrderSide.Buy ? "bought " : "sold ")
             + TradeText.Lots(order.InitialVolume) + " at " + TradeText.Price(Symbol, order.OpenPrice) + levels + ".");
        return order;
    }

    /// <summary>
    /// Opens a market order from a ticket as it was typed: the volume,
    /// and a stop loss and a take profit that may each be left empty.
    /// A level is read beside the replay's price.
    /// </summary>
    public SimulatedOrder? PlaceOrder(OrderSide side, string? volume, string? stopLoss, string? takeProfit)
    {
        double? stop = null;
        double? target = null;
        double? price = Replay.IsActive ? Quote?.Bid : null;
        if (!OrderTicket.TryVolume(volume, out double lots, out string? refusal)
            || !OrderTicket.TryLevel(stopLoss, "stop loss", price, out stop, out refusal)
            || !OrderTicket.TryLevel(takeProfit, "take profit", price, out target, out refusal))
        {
            Orders.Refuse(refusal!);
            Refused("Not placed");
            return null;
        }

        return PlaceOrder(side, lots, stop, target);
    }

    /// <summary>
    /// Closes part of an open order at the session's price now. The
    /// answer is whether it did; where not, the book's refusal is set.
    /// </summary>
    public bool DecreaseOrder(int ticket, double volume)
    {
        if (Quote is not { } quote)
        {
            Orders.Refuse(NoReplayRefusal);
            return Refused("Not closed");
        }

        double before = Realised(ticket);
        if (!Orders.Decrease(ticket, volume, quote))
        {
            return Refused("Not closed");
        }

        SimulatedOrder order = Find(ticket)!;
        OrderFill fill = order.Fills[order.Fills.Count - 1];
        Done(order.IsOpen
            ? "Order #" + ticket + ": closed " + TradeText.Lots(fill.Volume) + " at "
              + TradeText.Price(Symbol, fill.Price) + " for " + Money(order.Result(ResultMode.Currency) - before)
              + ", " + TradeText.Lots(order.CurrentVolume) + " still open."
            : Closed(order, "closed"));
        return true;
    }

    /// <summary>Closes an open order at the session's price now, answering as a decrease does.</summary>
    public bool CloseOrder(int ticket)
        => DecreaseOrder(ticket, Find(ticket) is { IsOpen: true } order ? order.CurrentVolume : OrderBook.MinVolume);

    /// <summary>
    /// Closes as much of an open order as was typed, which is all of it
    /// where the figure is all that is open. Nothing typed is refused
    /// with the most that order can close, which is not a ticket's.
    /// </summary>
    public bool CloseOrder(int ticket, string? volume)
    {
        if (!OrderTicket.TryVolume(volume, out double lots, out string? refusal))
        {
            Orders.Refuse(string.IsNullOrWhiteSpace(volume) && Find(ticket) is { IsOpen: true } order
                ? "enter the volume to close, from 0.01 to the order's " + TradeText.Lots(order.CurrentVolume) + " lots"
                : refusal!);
            return Refused("Not closed");
        }

        return DecreaseOrder(ticket, lots);
    }

    /// <summary>
    /// Holds the open orders against a tick of the replay, and keeps
    /// any it closed for the note of the pulse the tick is played in.
    /// </summary>
    internal void SweepOrders(Quote quote)
    {
        if (_orders is not null && _orders.Sweep(quote) > 0)
        {
            _closedByTicks.AddRange(_orders.Swept);
        }
    }

    /// <summary>
    /// Notes every order the ticks played since the last note closed on
    /// a stop or a target: one order in a sentence of its own, and more
    /// as a list in the order they closed, each with how it closed and
    /// what it made. A pulse plays many ticks, and a note of the last
    /// of them alone would pass over the orders the others closed.
    /// </summary>
    internal void NoteOrdersClosedByTicks()
    {
        if (_closedByTicks.Count == 1)
        {
            Done(Closed(_closedByTicks[0], Stopped(_closedByTicks[0]) ? "stopped out" : "took its profit"));
        }
        else if (_closedByTicks.Count > 1)
        {
            var each = new List<string>();
            foreach (SimulatedOrder order in _closedByTicks)
            {
                each.Add("#" + order.Ticket + (Stopped(order) ? " stop loss " : " take profit ")
                         + TradeText.Money(order.Result(ResultMode.Currency)));
            }

            Done(_closedByTicks.Count + " orders closed: " + string.Join(", ", each) + " "
                 + Instruments.QuoteCurrency(Symbol) + ".");
        }

        _closedByTicks.Clear();
    }

    /// <summary>Closes what is open at the price a stopped replay leaves, and notes how many.</summary>
    internal void CloseOrdersAtTheStop(Quote quote)
    {
        int closed = Orders.CloseAll(quote, FillReason.ReplayStopped);
        _note = closed == 0
            ? null
            : new TradeNote(
                "Replay stopped: " + closed + (closed == 1 ? " open order" : " open orders") + " closed at the last price.",
                TradeNoteKind.Done);
    }

    /// <summary>Empties the book for a replay that starts, restarts or is abandoned.</summary>
    internal void ClearOrders()
    {
        Orders.Clear();
        _note = null;
    }

    private static bool Stopped(SimulatedOrder order) => order.Fills[order.Fills.Count - 1].Reason == FillReason.StopLoss;

    private string Closed(SimulatedOrder order, string how)
        => "Order #" + order.Ticket + " " + how + " at " + TradeText.Price(Symbol, order.ClosePrice ?? 0d) + ": "
           + Money(order.Result(ResultMode.Currency)) + ", " + TradeText.Pips(order.Result(ResultMode.Pips)) + " pips.";

    private string Money(double amount) => TradeText.Money(amount) + " " + Instruments.QuoteCurrency(Symbol);

    private double Realised(int ticket) => Find(ticket)?.Result(ResultMode.Currency) ?? 0d;

    private SimulatedOrder? Find(int ticket)
    {
        foreach (SimulatedOrder order in Orders.Orders)
        {
            if (order.Ticket == ticket)
            {
                return order;
            }
        }

        return null;
    }

    /// <summary>The session's bar a moment falls in: the last that starts at or before it.</summary>
    private int BarAt(DateTime time)
    {
        double slot = TimeAxis.SlotAt(_bars, AppConst.AppTimeSpans[Period], time);
        return (int)Math.Clamp(Math.Floor(slot), 0d, _bars.Count - 1);
    }

    private void Done(string text) => _note = new TradeNote(text, TradeNoteKind.Done);

    /// <summary>Notes the book's refusal as a sentence; the answer is always no.</summary>
    private bool Refused(string what)
    {
        string reason = Orders.Refusal ?? string.Empty;
        _note = new TradeNote(what + ": " + reason + ".", TradeNoteKind.Refused);
        return false;
    }
}
