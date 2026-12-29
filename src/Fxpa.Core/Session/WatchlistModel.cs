using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// The watchlist's rows: one per session symbol, the display name first
/// and the price columns empty. The columns are never filled - the fill
/// path belonged to a live feed the project does not have, and no price
/// is invented.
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
}
