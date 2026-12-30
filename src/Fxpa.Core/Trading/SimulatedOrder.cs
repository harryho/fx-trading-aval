using System;
using System.Collections.Generic;

namespace Fxpa.Core.Trading;

public enum OrderSide
{
    Buy,
    Sell,
}

/// <summary>
/// The measures of an order's result. Raw is the price move times the
/// volume in lots; the currency is that for a whole lot's units, in the
/// symbol's quote currency; pips and points are the move alone, whatever
/// the volume.
/// </summary>
public enum ResultMode
{
    Currency,
    Raw,
    Pips,
    Points,
}

/// <summary>Why a part of an order was closed.</summary>
public enum FillReason
{
    Trader,
    StopLoss,
    TakeProfit,
    ReplayStopped,
}

/// <summary>One closing of an order, in part or whole: when, how much, and at what price.</summary>
public readonly record struct OrderFill(DateTime Time, double Volume, double Price, FillReason Reason);

/// <summary>
/// A simulated market order: opened at once at the price quoted, and
/// closed in one piece or several. Nothing here reaches a broker.
/// </summary>
public sealed class SimulatedOrder
{
    private readonly List<OrderFill> _fills = new();
    private double _realised;

    internal SimulatedOrder(
        int ticket, Symbol symbol, OrderSide side, double volume, Quote quote, double? stopLoss, double? takeProfit)
    {
        Ticket = ticket;
        Symbol = symbol;
        Side = side;
        InitialVolume = Hundredths(volume);
        CurrentVolume = InitialVolume;
        OpenPrice = side == OrderSide.Buy ? quote.Ask : quote.Bid;
        OpenTime = quote.Time;
        StopLoss = stopLoss;
        TakeProfit = takeProfit;
    }

    public int Ticket { get; }

    public Symbol Symbol { get; }

    public OrderSide Side { get; }

    /// <summary>The volume the order was opened with, in lots.</summary>
    public double InitialVolume { get; }

    /// <summary>The volume still open; nothing once the order is closed.</summary>
    public double CurrentVolume { get; private set; }

    public double OpenPrice { get; }

    public DateTime OpenTime { get; }

    /// <summary>The price that closes the order at a loss, or none.</summary>
    public double? StopLoss { get; }

    /// <summary>The price that closes the order at a profit, or none.</summary>
    public double? TakeProfit { get; }

    public bool IsOpen => CurrentVolume > 0d;

    /// <summary>The price of the fill that closed the last of the order.</summary>
    public double? ClosePrice { get; private set; }

    public DateTime? CloseTime { get; private set; }

    public IReadOnlyList<OrderFill> Fills => _fills;

    /// <summary>
    /// The order's result: what its fills have realised, and for the
    /// volume still open what closing it at the quote would add - a buy
    /// would be sold at the bid, a sell bought back at the ask. With no
    /// quote, the open volume counts for nothing. Pips and points
    /// divide by the volume the order was opened with, so a move reads
    /// the same on a small order and a large one.
    /// </summary>
    public double Result(ResultMode mode, Quote? quote = null)
    {
        double raw = _realised;
        if (IsOpen && quote is { } now)
        {
            raw += CurrentVolume * Move(ClosingPrice(now));
        }

        raw = Math.Round(raw, 10);
        return mode switch
        {
            ResultMode.Raw => raw,
            ResultMode.Currency => Math.Round(raw * Instruments.LotSize, 2),
            ResultMode.Pips => Math.Round(raw / InitialVolume / Instruments.PipSize(Symbol), 1),
            _ => Math.Round(raw / InitialVolume / Instruments.PointSize(Symbol), 0),
        };
    }

    /// <summary>Closes that much of the order at the quote; the last of it closes the order.</summary>
    internal void Fill(double volume, Quote quote, FillReason reason)
    {
        volume = Hundredths(volume);
        double price = ClosingPrice(quote);
        // Eight places hold the smallest order's gain on the smallest
        // move of a five-decimal price; six would round it away.
        _realised += Math.Round(volume * Move(price), 8);
        CurrentVolume = Hundredths(CurrentVolume - volume);
        _fills.Add(new OrderFill(quote.Time, volume, price, reason));
        if (CurrentVolume <= 0d)
        {
            CurrentVolume = 0d;
            ClosePrice = price;
            CloseTime = quote.Time;
        }
    }

    /// <summary>
    /// A volume as it is kept: in hundredths of a lot. A sum or a
    /// difference of two such volumes is not always one to the last bit.
    /// </summary>
    private static double Hundredths(double volume) => Math.Round(volume, 2);

    private double ClosingPrice(Quote quote) => Side == OrderSide.Buy ? quote.Bid : quote.Ask;

    private double Move(double closingPrice)
        => Side == OrderSide.Buy ? closingPrice - OpenPrice : OpenPrice - closingPrice;
}
