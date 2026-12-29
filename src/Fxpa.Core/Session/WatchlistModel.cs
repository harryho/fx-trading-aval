using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Trading;

namespace Fxpa.Core.Session;

/// <summary>
/// The watchlist's rows: one per session symbol, the display name first.
/// There is no live feed, so a price is a session's own: the close of
/// its history's newest bar, or its replay's last tick. A session that
/// holds no bars has no price, and none is invented for it.
/// </summary>
public sealed class WatchlistModel
{
    /// <summary>
    /// The headers the trader reads. The source declared a fourth header
    /// but commented it out, so three are live and three are carried. Its
    /// second reads "Bit", a misspelling of the bid price the column is
    /// for, and is spelt out here.
    /// </summary>
    public static IReadOnlyList<string> Headers { get; } =
        new List<string> { "Symbol", "Bid", "Ask" };

    public IReadOnlyList<PanelRow> Rows(IReadOnlyList<Symbol> symbols)
    {
        var rows = new List<PanelRow>();
        foreach (Symbol symbol in symbols)
        {
            rows.Add(new PanelRow(
                new List<string> { symbol.ToString(), "", "", "" },
                -1,
                false));
        }

        return rows;
    }

    /// <summary>
    /// The rows with each session's bid and ask in the message line's
    /// number format. The glyph is the watchlist's own, which runs the
    /// other way round from the panels': nought for a bid that last
    /// rose, one for a bid that last fell, none before it has moved.
    /// </summary>
    public IReadOnlyList<PanelRow> Rows(IReadOnlyList<AnalysisSession> sessions)
    {
        var rows = new List<PanelRow>();
        foreach (AnalysisSession session in sessions)
        {
            string bid = string.Empty;
            string ask = string.Empty;
            int glyph = -1;
            if (session.Quote is { } quote)
            {
                string format = AppConst.MessageFormatFor(session.Symbol);
                bid = quote.Bid.ToString(format, CultureInfo.InvariantCulture);
                ask = quote.Ask.ToString(format, CultureInfo.InvariantCulture);
                int move = session.Replay.LastMove;
                glyph = move > 0 ? 0 : move < 0 ? 1 : -1;
            }

            rows.Add(new PanelRow(new List<string> { session.Symbol.ToString(), bid, ask, "" }, glyph, false));
        }

        return rows;
    }
}
