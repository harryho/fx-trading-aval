using Fxpa.Core.Trading;

namespace Fxpa.Core.Session;

/// <summary>
/// The session's simulated orders. They fill at the replay's price and
/// at no other, so the book lives as long as its replay: a start and a
/// restart empty it, and a stop closes what is open.
/// </summary>
public sealed partial class AnalysisSession
{
    public const string NoReplayRefusal = "no replay is under way: an order fills at a replay's price";

    private OrderBook? _orders;

    /// <summary>The session's orders, open and closed, of the replay under way or the last one stopped.</summary>
    public OrderBook Orders => _orders ??= new OrderBook(Symbol);

    /// <summary>
    /// Opens a market order at the replay's price now. The answer is
    /// the order, or none with the book's refusal set.
    /// </summary>
    public SimulatedOrder? PlaceOrder(OrderSide side, double volume, double? stopLoss = null, double? takeProfit = null)
    {
        if (!Replay.IsActive || Quote is not { } quote)
        {
            Orders.Refuse(NoReplayRefusal);
            return null;
        }

        return Orders.Open(side, volume, quote, stopLoss, takeProfit);
    }

    /// <summary>
    /// Closes part of an open order at the session's price now. The
    /// answer is whether it did; where not, the book's refusal is set.
    /// </summary>
    public bool DecreaseOrder(int ticket, double volume)
        => Quote is { } quote ? Orders.Decrease(ticket, volume, quote) : Orders.Refuse(NoReplayRefusal);

    /// <summary>Closes an open order at the session's price now, answering as a decrease does.</summary>
    public bool CloseOrder(int ticket)
        => Quote is { } quote ? Orders.Close(ticket, quote) : Orders.Refuse(NoReplayRefusal);
}
