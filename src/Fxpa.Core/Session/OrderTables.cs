using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Trading;

namespace Fxpa.Core.Session;

/// <summary>
/// A column of a panel: its header, its width in letters' heights,
/// whether it holds figures, which stand against its right edge so that
/// they line up under each other, and what its header says when pointed
/// at.
/// </summary>
public sealed record PanelColumn(string Header, double Ems, bool Figures = false, string Tip = "");

/// <summary>
/// The session's orders as the two tabs under the chart read them: the
/// open ones under "Orders", each with its result at the price now, and
/// the closed ones under "Statistics", each with how it ended, under a
/// line of the run's figures. A result is toned by its sign, in money,
/// in pips and in points: the source's lists paint a losing row's
/// background instead. The headers are the source's words where
/// the source has the column, but for the result in points, whose
/// header is cut to a word so that the closed orders fit the restored
/// window; the rows are orders, where the source's were signals a store
/// that nothing wrote. Both lists run newest first, as the source's do.
/// </summary>
public static class OrderTables
{
    public const string NoOpenOrders = "No open orders.";

    public const string NoClosedOrders = "No closed orders yet: an order is listed here, with its result, once it is closed.";

    /// <summary>The column of the open orders that holds the volume still open.</summary>
    public const int OpenLotsColumn = 2;

    /// <summary>The column of the open orders that holds the result in money; the pips stand after it.</summary>
    public const int OpenProfitColumn = 7;

    /// <summary>The columns of the closed orders that hold the result: in money, in pips after it, and in points.</summary>
    public const int ClosedProfitColumn = 3;

    public const int ClosedPointsColumn = 10;

    /// <summary>The word before the open orders' total.</summary>
    public const string OpenTotalLabel = "Floating";

    public const string OpenRealisedLabel = "Realised";

    public const int ClosedOpenTimeColumn = 6;

    public const int ClosedOpenPriceColumn = 7;

    // The closed orders' columns a narrow window does without, the
    // first given up first: the points are the pips times ten, and an
    // order's opening is the older half of its story. Every figure of
    // a row is in what the row says when pointed at.
    private static readonly int[] ClosedGivenUp = { ClosedPointsColumn, ClosedOpenTimeColumn, ClosedOpenPriceColumn };

    /// <summary>The source's header over an order's result in points.</summary>
    public const string PointsInTheSourcesWords = "Profit/Loss (Point)";

    // A column is as wide as its header or its widest figure needs and
    // no wider, so that the open orders fit the smallest window and the
    // closed ones the restored window: a hundred lots, a result short
    // of a million, a thousand pips. A price takes six characters under
    // S/L, T/P and Price.
    public static IReadOnlyList<PanelColumn> OpenColumns { get; } = new[]
    {
        new PanelColumn("Order", 3.4),
        new PanelColumn("Buy/Sell", 4.55),
        new PanelColumn("Lots", 4.05, Figures: true),
        new PanelColumn("Open Price", 5.95, Figures: true),
        new PanelColumn("S/L", 4.05, Figures: true),
        new PanelColumn("T/P", 4.05, Figures: true),
        new PanelColumn("Price", 4.05, Figures: true),
        new PanelColumn("Profit", 7.15, Figures: true),
        new PanelColumn("Pips", 4.25, Figures: true),
    };

    public static IReadOnlyList<PanelColumn> ClosedColumns { get; } = new[]
    {
        new PanelColumn("Order", 3.4),
        new PanelColumn("Buy/Sell", 4.55),
        new PanelColumn("Lots", 4.05, Figures: true),
        new PanelColumn("Profit", 7.15, Figures: true),
        new PanelColumn("Pips", 4.25, Figures: true),
        new PanelColumn("Closed by", 6.15),
        new PanelColumn("Open Time", 9.55),
        new PanelColumn("Open Price", 5.95, Figures: true),
        new PanelColumn("Close Time", 9.55),
        new PanelColumn("Close Price", 6, Figures: true),
        new PanelColumn("Points", 3.95, Figures: true, Tip: PointsInTheSourcesWords + ": the result in points, ten to a pip."),
    };

    /// <summary>
    /// Which of the closed orders' columns are shown in a room so many
    /// letters' heights wide: all where they fit, and otherwise all but
    /// the ones a narrow window gives up, in their order, until the
    /// rest fit. The result and how the order closed are never given up.
    /// </summary>
    public static IReadOnlyList<bool> ClosedShown(double roomEms)
    {
        var shown = new bool[ClosedColumns.Count];
        double needed = 0d;
        for (int i = 0; i < shown.Length; i++)
        {
            shown[i] = true;
            needed += ClosedColumns[i].Ems;
        }

        foreach (int column in ClosedGivenUp)
        {
            if (needed <= roomEms)
            {
                break;
            }

            shown[column] = false;
            needed -= ClosedColumns[column].Ems;
        }

        return shown;
    }

    /// <summary>
    /// The open orders, the newest first. An order's result here is of
    /// the volume still open, at the price it would close at; what a
    /// part closed out of it has realised is in the run's net.
    /// </summary>
    public static IReadOnlyList<PanelRow> Open(AnalysisSession session)
    {
        var rows = new List<PanelRow>();
        Quote? quote = session.Quote;
        IReadOnlyList<SimulatedOrder> orders = session.Orders.Orders;
        for (int i = orders.Count - 1; i >= 0; i--)
        {
            SimulatedOrder order = orders[i];
            if (!order.IsOpen)
            {
                continue;
            }

            bool buy = order.Side == OrderSide.Buy;
            double now = quote is { } at ? (buy ? at.Bid : at.Ask) : order.OpenPrice;
            double move = buy ? now - order.OpenPrice : order.OpenPrice - now;
            double floating = Math.Round(order.CurrentVolume * move * Instruments.LotSize, 2);
            double pips = Math.Round(move / Instruments.PipSize(order.Symbol), 1);
            string tip = "Opened " + TradeText.Time(order.OpenTime);
            if (order.Fills.Count > 0)
            {
                tip += " with " + TradeText.Lots(order.InitialVolume) + " lots; "
                       + TradeText.Lots(order.InitialVolume - order.CurrentVolume) + " closed for "
                       + TradeText.Money(order.Result(ResultMode.Currency)) + " " + Instruments.QuoteCurrency(order.Symbol);
            }

            var cells = new List<string>
            {
                "#" + order.Ticket.ToString(CultureInfo.InvariantCulture),
                buy ? "Buy" : "Sell",
                TradeText.Lots(order.CurrentVolume),
                TradeText.Price(order.Symbol, order.OpenPrice),
                order.StopLoss is { } stop ? TradeText.Price(order.Symbol, stop) : string.Empty,
                order.TakeProfit is { } target ? TradeText.Price(order.Symbol, target) : string.Empty,
                TradeText.Price(order.Symbol, now),
                TradeText.Money(floating),
                TradeText.Pips(pips),
            };
            rows.Add(new PanelRow(cells, buy ? 1 : 0, loss: false)
            {
                Key = order.Ticket,
                Tip = tip,
                Tones = Toned(cells, OpenProfitColumn, OpenProfitColumn + 1),
            });
        }

        return rows;
    }

    /// <summary>The closed orders, the last closed first, each with its whole result.</summary>
    public static IReadOnlyList<PanelRow> Closed(AnalysisSession session)
    {
        var closed = new List<SimulatedOrder>();
        foreach (SimulatedOrder order in session.Orders.Orders)
        {
            if (!order.IsOpen)
            {
                closed.Add(order);
            }
        }

        closed.Sort((left, right) =>
        {
            int byTime = Nullable.Compare(right.CloseTime, left.CloseTime);
            return byTime != 0 ? byTime : right.Ticket.CompareTo(left.Ticket);
        });

        var rows = new List<PanelRow>();
        foreach (SimulatedOrder order in closed)
        {
            bool buy = order.Side == OrderSide.Buy;
            double money = order.Result(ResultMode.Currency);
            string tip = "Opened " + TradeText.Time(order.OpenTime) + " at " + TradeText.Price(order.Symbol, order.OpenPrice)
                         + ", closed " + TradeText.Time(order.CloseTime ?? order.OpenTime) + " at "
                         + TradeText.Price(order.Symbol, order.ClosePrice ?? order.OpenPrice) + ": "
                         + TradeText.Points(order.Result(ResultMode.Points)) + " points.";
            if (order.Fills.Count > 1)
            {
                var parts = new List<string>();
                foreach (OrderFill fill in order.Fills)
                {
                    parts.Add(TradeText.Lots(fill.Volume) + " at " + TradeText.Price(order.Symbol, fill.Price)
                              + " (" + ClosedBy(fill.Reason) + ")");
                }

                tip += " Closed in " + order.Fills.Count + " parts: " + string.Join(", ", parts) + ".";
            }

            var cells = new List<string>
            {
                "#" + order.Ticket.ToString(CultureInfo.InvariantCulture),
                buy ? "Buy" : "Sell",
                TradeText.Lots(order.InitialVolume),
                TradeText.Money(money),
                TradeText.Pips(order.Result(ResultMode.Pips)),
                ClosedBy(order.Fills[order.Fills.Count - 1].Reason),
                TradeText.Time(order.OpenTime),
                TradeText.Price(order.Symbol, order.OpenPrice),
                TradeText.Time(order.CloseTime ?? order.OpenTime),
                TradeText.Price(order.Symbol, order.ClosePrice ?? order.OpenPrice),
                TradeText.Points(order.Result(ResultMode.Points)),
            };
            rows.Add(new PanelRow(cells, buy ? 1 : 0, loss: false)
            {
                Key = order.Ticket,
                Tip = tip,
                Tones = Toned(cells, ClosedProfitColumn, ClosedProfitColumn + 1, ClosedPointsColumn),
            });
        }

        return rows;
    }

    /// <summary>The run in a line: the net first, then the counts of closed orders and the two gross figures.</summary>
    public static string Summary(AnalysisSession session)
    {
        TradeSummary summary = session.Orders.Summary();
        return "Net " + TradeText.Money(summary.Net) + " " + summary.Currency
               + " · Trades " + summary.Trades.ToString(CultureInfo.InvariantCulture)
               + " · Wins " + summary.Wins.ToString(CultureInfo.InvariantCulture)
               + " · Losses " + summary.Losses.ToString(CultureInfo.InvariantCulture)
               + " · Gross profit " + TradeText.Money(summary.GrossProfit)
               + " · Gross loss " + TradeText.Money(summary.GrossLoss);
    }

    /// <summary>What closing every open order now would add to the run. Nothing while none is open.</summary>
    public static string OpenTotal(AnalysisSession session)
    {
        string figure = OpenTotalFigure(session);
        string realised = OpenRealisedFigure(session);
        return figure.Length == 0
            ? string.Empty
            : OpenTotalLabel + " " + figure + (realised.Length == 0 ? string.Empty : " · " + OpenRealisedLabel + " " + realised);
    }

    /// <summary>That total's figure and its currency, without the word before them.</summary>
    public static string OpenTotalFigure(AnalysisSession session)
    {
        if (session.Orders.OpenCount == 0 || session.Quote is not { } quote)
        {
            return string.Empty;
        }

        return TradeText.Money(session.Orders.Floating(quote)) + " " + Instruments.QuoteCurrency(session.Symbol);
    }

    /// <summary>
    /// What the parts closed out of the orders still open have made,
    /// with its currency. Nothing while no open order has closed a
    /// part: the floating figure is then the whole of what is open.
    /// </summary>
    public static string OpenRealisedFigure(AnalysisSession session)
    {
        double realised = 0d;
        bool any = false;
        foreach (SimulatedOrder order in session.Orders.Orders)
        {
            if (order.IsOpen && order.Fills.Count > 0)
            {
                any = true;
                realised += order.Result(ResultMode.Currency);
            }
        }

        return any && OpenTotalFigure(session).Length > 0
            ? TradeText.Money(Math.Round(realised, 2)) + " " + Instruments.QuoteCurrency(session.Symbol)
            : string.Empty;
    }

    /// <summary>The first tab's caption: the source's word, with how many orders are open.</summary>
    public static string OpenCaption(AnalysisSession? session) => Counted("Orders", session?.Orders.OpenCount ?? 0);

    /// <summary>The second tab's caption: the source's word, with how many orders are closed.</summary>
    public static string ClosedCaption(AnalysisSession? session) => Counted("Statistics", session?.Orders.ClosedCount ?? 0);

    /// <summary>A row's tones: each of the named cells by the sign it is written under, the others plain.</summary>
    private static IReadOnlyList<FigureTone> Toned(IReadOnlyList<string> cells, params int[] results)
    {
        var tones = new FigureTone[cells.Count];
        foreach (int cell in results)
        {
            tones[cell] = TradeText.Tone(cells[cell]);
        }

        return tones;
    }

    private static string Counted(string caption, int count)
        => count == 0 ? caption : caption + " (" + count.ToString(CultureInfo.InvariantCulture) + ")";

    private static string ClosedBy(FillReason reason) => reason switch
    {
        FillReason.StopLoss => "stop loss",
        FillReason.TakeProfit => "take profit",
        FillReason.ReplayStopped => "replay stop",
        _ => "trader",
    };
}
