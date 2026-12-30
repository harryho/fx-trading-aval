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

    /// <summary>
    /// The tone of a result as it is written: under a plus a gain,
    /// under a minus a loss, and neither where it is written as nought,
    /// whatever it was before it was rounded.
    /// </summary>
    public static FigureTone Tone(string figure)
        => figure.StartsWith('+') ? FigureTone.Gain : figure.StartsWith('-') ? FigureTone.Loss : FigureTone.Plain;

    public static string Price(Symbol symbol, double price)
        => price.ToString(AppConst.MessageFormatFor(symbol), CultureInfo.InvariantCulture).Trim();

    public static string Time(DateTime time) => AxisLayout.FormatShortDateTime(time);
}
