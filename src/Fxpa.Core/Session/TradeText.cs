using System;
using System.Globalization;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// How the trading surface writes its figures: the same on every
/// machine, a result always under its sign, a price as the watchlist
/// writes it and a time as the chart does.
/// </summary>
public static class TradeText
{
    public static string Lots(double volume) => volume.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Money(double amount)
        => amount.ToString("+#,##0.00;-#,##0.00;0.00", CultureInfo.InvariantCulture);

    public static string Pips(double pips) => pips.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);

    public static string Points(double points) => points.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    public static string Price(Symbol symbol, double price)
        => price.ToString(AppConst.MessageFormatFor(symbol), CultureInfo.InvariantCulture).Trim();

    public static string Time(DateTime time) => AxisLayout.FormatShortDateTime(time);
}
