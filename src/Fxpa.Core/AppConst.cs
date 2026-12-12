using System.Collections.Generic;

namespace Fxpa.Core;

public enum Symbol
{
    AUDUSD,
    EURUSD,
    GBPUSD,
    NZDUSD,
    USDCAD,
    USDCHF,
    USDJPY,
    GBPJPY,
    AUDJPY,
    EURJPY,
    GOLD,
    SILVER,
    UNKNOWN,
}

public class AppConst
{
    public static Dictionary<Interval, TimeSpan> AppTimeSpans = new Dictionary<Interval, TimeSpan>();

    private static readonly HashSet<Symbol> JpyGold = new HashSet<Symbol>
    {
        Symbol.AUDJPY,
        Symbol.USDJPY,
        Symbol.EURJPY,
        Symbol.GBPJPY,
        Symbol.GOLD,
    };

    public static void InitAppSettings()
    {
        AppTimeSpans.Add(Interval.MIN1, TimeSpan.FromMinutes(1));
        AppTimeSpans.Add(Interval.MIN3, TimeSpan.FromMinutes(3));
        AppTimeSpans.Add(Interval.MIN5, TimeSpan.FromMinutes(5));
        AppTimeSpans.Add(Interval.MIN15, TimeSpan.FromMinutes(15));
        AppTimeSpans.Add(Interval.MIN30, TimeSpan.FromMinutes(30));
        AppTimeSpans.Add(Interval.MIN60, TimeSpan.FromMinutes(60));
        AppTimeSpans.Add(Interval.MIN120, TimeSpan.FromMinutes(120));
        AppTimeSpans.Add(Interval.DAY1, TimeSpan.FromDays(1));
    }

    public static Symbol ParseSymbol(string value)
        => Enum.TryParse(value, out Symbol symbol) ? symbol : Symbol.UNKNOWN;

    public static bool IsJpyGold(Symbol symbol) => JpyGold.Contains(symbol);

    /// <summary>
    /// The price label's format for a symbol: five decimals outside the
    /// yen-and-gold set, two for gold, three for the euro and sterling yen
    /// crosses, four for the other yen pairs.
    /// </summary>
    public static string PriceFormatFor(Symbol symbol)
    {
        if (!IsJpyGold(symbol))
        {
            return "0.00000; -0.00000";
        }

        if (symbol == Symbol.GOLD)
        {
            return "0.00; -0.00";
        }

        if (symbol == Symbol.EURJPY || symbol == Symbol.GBPJPY)
        {
            return "0.000; -0.000";
        }

        return "0.0000; -0.0000";
    }

    /// <summary>
    /// The message line's number format for a symbol: four decimals outside
    /// the yen-and-gold set, five inside it.
    /// </summary>
    public static string MessageFormatFor(Symbol symbol)
        => IsJpyGold(symbol) ? "0.00000; -0.00000" : "0.0000; -0.0000";
}
