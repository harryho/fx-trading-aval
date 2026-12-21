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

    private static readonly object SettingsLock = new();
    private static bool _settingsInitialised;

    /// <summary>
    /// Fills the interval table. The call is idempotent and thread-safe:
    /// the first caller fills the table and every later caller finds it
    /// filled, so a host that starts several sessions at once cannot fill
    /// it twice.
    /// </summary>
    public static void InitAppSettings()
    {
        lock (SettingsLock)
        {
            if (_settingsInitialised)
            {
                return;
            }

            AppTimeSpans.TryAdd(Interval.MIN1, TimeSpan.FromMinutes(1));
            AppTimeSpans.TryAdd(Interval.MIN3, TimeSpan.FromMinutes(3));
            AppTimeSpans.TryAdd(Interval.MIN5, TimeSpan.FromMinutes(5));
            AppTimeSpans.TryAdd(Interval.MIN15, TimeSpan.FromMinutes(15));
            AppTimeSpans.TryAdd(Interval.MIN30, TimeSpan.FromMinutes(30));
            AppTimeSpans.TryAdd(Interval.MIN60, TimeSpan.FromMinutes(60));
            AppTimeSpans.TryAdd(Interval.MIN120, TimeSpan.FromMinutes(120));
            AppTimeSpans.TryAdd(Interval.DAY1, TimeSpan.FromDays(1));
            _settingsInitialised = true;
        }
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
