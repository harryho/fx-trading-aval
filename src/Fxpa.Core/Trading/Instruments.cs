namespace Fxpa.Core.Trading;

/// <summary>
/// What a price move is worth on a symbol. The lot is the source's; the
/// pip, the point and the spread are the simulator's own, since the
/// source gives every symbol two "point digits" and a spread of nothing.
/// Only a symbol with a bundled history is ever traded, and one is
/// bundled.
/// </summary>
public static class Instruments
{
    /// <summary>The units of the base currency in one lot.</summary>
    public const double LotSize = 100000d;

    /// <summary>How far the ask stands above the bid, in pips.</summary>
    public const double SpreadPips = 2d;

    public static double PipSize(Symbol symbol) => AppConst.IsJpyGold(symbol) ? 0.01d : 0.0001d;

    /// <summary>A tenth of a pip: the last decimal a price is quoted to.</summary>
    public static double PointSize(Symbol symbol) => PipSize(symbol) / 10d;

    public static double Spread(Symbol symbol) => SpreadPips * PipSize(symbol);

    /// <summary>The decimals a price of the symbol is written to, wherever one is shown.</summary>
    public static int PriceDigits(Symbol symbol) => AppConst.IsJpyGold(symbol) ? 5 : 4;

    /// <summary>
    /// The currency a result on the symbol is counted in: the second of
    /// a pair's two, and the dollar for a metal.
    /// </summary>
    public static string QuoteCurrency(Symbol symbol)
    {
        string name = symbol.ToString();
        return name.Length == 6 && symbol != Symbol.SILVER ? name.Substring(3) : "USD";
    }
}
