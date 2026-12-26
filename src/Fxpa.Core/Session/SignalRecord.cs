using System;

namespace Fxpa.Core.Session;

/// <summary>
/// One signal the reading panels show: the fields the source's two list
/// fills read off their Signal. A record is immutable once made; the
/// store's Record call is the only way one comes into being.
/// </summary>
public sealed class SignalRecord
{
    public SignalRecord(
        Symbol symbol,
        double actPrice,
        DateTime actTime,
        int arrow,
        double stopLossPrice,
        double stopGainPrice,
        DateTime profitTime,
        double profitPrice,
        int profit)
    {
        Symbol = symbol;
        ActPrice = actPrice;
        ActTime = actTime;
        Arrow = arrow;
        StopLossPrice = stopLossPrice;
        StopGainPrice = stopGainPrice;
        ProfitTime = profitTime;
        ProfitPrice = profitPrice;
        Profit = profit;
    }

    public Symbol Symbol { get; }

    public double ActPrice { get; }

    public DateTime ActTime { get; }

    public int Arrow { get; }

    public double StopLossPrice { get; }

    public double StopGainPrice { get; }

    public DateTime ProfitTime { get; }

    public double ProfitPrice { get; }

    public int Profit { get; }
}
