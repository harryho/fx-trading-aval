using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The watchlist's rows: the three live headers, one row per session
/// symbol, the display name first and the price cells empty - no price
/// is invented, and no glyph rides a watchlist row.
/// </summary>
public class WatchlistModelTests
{
    [Fact]
    public void The_watchlist_declares_the_three_live_headers()
    {
        Assert.Equal(
            new List<string> { "Symbol", "Bid", "Ask" },
            WatchlistModel.Headers);
        Assert.Equal(3, WatchlistModel.Headers.Count);
    }

    [Fact]
    public void The_watchlist_holds_one_row_per_session_symbol()
    {
        IReadOnlyList<Symbol> symbols = SessionCatalogue.DataBearingSymbols;
        IReadOnlyList<PanelRow> rows = new WatchlistModel().Rows(symbols);

        Assert.Equal(symbols.Count, rows.Count);
        Assert.Equal(12, rows.Count);
    }

    [Fact]
    public void The_first_cell_is_the_display_name_and_the_price_cells_are_empty()
    {
        IReadOnlyList<PanelRow> rows = new WatchlistModel().Rows(
            new List<Symbol> { Symbol.GBPUSD, Symbol.EURJPY });

        Assert.Equal(new List<string> { "GBPUSD", "", "", "" }, rows[0].Cells);
        Assert.Equal(new List<string> { "EURJPY", "", "", "" }, rows[1].Cells);
    }

    [Fact]
    public void No_watchlist_row_carries_a_glyph_or_a_loss_colour()
    {
        IReadOnlyList<PanelRow> rows = new WatchlistModel().Rows(
            SessionCatalogue.DataBearingSymbols);

        Assert.All(rows, row => Assert.True(row.Glyph < 0));
        Assert.All(rows, row => Assert.False(row.Loss));
    }
}
