using System;
using System.Collections.Generic;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The reading panels' own wiring: the headers they declare, the rows
/// they draw, the loss colour they paint, and the workspace's re-filter
/// when the bound session changes. Every fact runs on the headless
/// platform's own thread, on bare controls.
/// </summary>
public class ReadingPanelAdapterTests
{
    private static SignalRecord Record(
        Symbol symbol,
        DateTime actTime,
        double profitPrice = 0d,
        int arrow = 1)
    {
        return new SignalRecord(
            symbol,
            1.2345,
            actTime,
            arrow,
            1.2,
            0.9876,
            actTime.AddMinutes(30),
            profitPrice,
            profitPrice > 0 ? 25 : 0);
    }

    private static SignalBoard Board()
    {
        SignalBoard board = new();
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 10, 0, 0)));
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 11, 0, 0), profitPrice: -3d));
        board.Record(Record(Symbol.EURUSD, new DateTime(2026, 1, 2, 12, 0, 0)));
        return board;
    }

    [Fact]
    public void The_headers_hold_the_cells_positionally()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var panel = new ReadingPanel("Orders");
            panel.SetHeaders(new[]
            {
                "Symbol", "Open Price", "Open Time", "Buy/Sell", "Close Time", "Close Price", "Profit",
            });
            panel.SetRows(new List<PanelRow>
            {
                new(
                    new List<string> { "GBPUSD", "1.2345", "Dn", "01/02/2026 10:00:00", "1.2", "" },
                    0,
                    false),
            });

            // The six cells sit at their own indices under the seven
            // headers: the text under "Open Time", the time under
            // "Buy/Sell", "Profit" always empty - the source's way.
            Assert.Equal(7, panel.Headers.Count);
            Assert.Equal("Open Time", panel.Headers[2]);
            Assert.Equal("Buy/Sell", panel.Headers[3]);
            IReadOnlyList<string> cells = panel.RowCells(0);
            Assert.Equal(6, cells.Count);
            Assert.Equal("Dn", cells[2]);
            Assert.Equal("01/02/2026 10:00:00", cells[3]);
        });
    }

    [Fact]
    public void The_loss_colour_covers_the_rows_cells_on_the_control()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var panel = new ReadingPanel("Statistics");
            panel.SetHeaders(new[]
            {
                "Symbol", "Open Price", "Buy/Sell", "Open Time", "Close Time", "Close Price",
                "Profit/Loss (Point)", "",
            });
            panel.SetRows(new List<PanelRow>
            {
                new(
                    new List<string> { "GBPUSD", "1.2345", "Up", "01/02/2026 10:00:00", "", "", "" },
                    1,
                    true),
                new(
                    new List<string>
                    {
                        "GBPUSD", "1.2345", "Up", "01/02/2026 11:00:00", "01/02/2026 11:30:00", "5.5", "25",
                    },
                    1,
                    false),
            });

            Assert.True(panel.CellIsColoured(0, 1));
            Assert.True(panel.CellIsColoured(0, 6));
            Assert.True(panel.CellIsColoured(0, 0));
            Assert.False(panel.CellIsColoured(1, 1));
            Assert.False(panel.CellIsColoured(1, 6));
        });
    }

    [Fact]
    public void The_glyph_draws_down_for_index_zero_and_up_for_one()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var panel = new ReadingPanel("Orders");
            panel.SetHeaders(new[] { "Symbol", "Open Price", "Open Time", "Buy/Sell" });
            panel.SetRows(new List<PanelRow>
            {
                new(new List<string> { "GBPUSD", "1.2", "Dn", "x" }, 0, false),
                new(new List<string> { "GBPUSD", "1.2", "Up", "x" }, 1, false),
                new(new List<string> { "GBPUSD", "1.2", "", "x" }, -1, false),
            });

            Assert.Equal("\u25BC", panel.RowGlyph(0));
            Assert.Equal("\u25B2", panel.RowGlyph(1));
            Assert.Equal("", panel.RowGlyph(2));
        });
    }

    [Fact]
    public void The_watchlist_declares_the_three_live_headers()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var panel = new WatchlistPanel();
            panel.SetHeaders(WatchlistModel.Headers);

            Assert.Equal(3, panel.Headers.Count);
            Assert.Equal(new List<string> { "Symbol", "Bit", "Ask" }, panel.Headers);
        });
    }

    [Fact]
    public void The_watchlist_rows_carry_the_display_name_and_empty_price_cells()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var panel = new WatchlistPanel();
            panel.SetHeaders(WatchlistModel.Headers);
            panel.SetRows(new WatchlistModel().Rows(
                new List<Symbol> { Symbol.GBPUSD, Symbol.EURJPY }));

            Assert.Equal(2, panel.RowCount);
            Assert.Equal(new List<string> { "GBPUSD", "", "", "" }, panel.RowCells(0));
            Assert.Equal(new List<string> { "EURJPY", "", "", "" }, panel.RowCells(1));
        });
    }

    [Fact]
    public void The_watchlist_shows_the_visible_reason_the_columns_are_empty()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var panel = new WatchlistPanel();
            panel.SetHeaders(WatchlistModel.Headers);
            panel.SetRows(new WatchlistModel().Rows(SessionCatalogue.DataBearingSymbols));
            panel.SetEmptyReason(
                "No live feed - these columns fill only from a live server, "
                + "and this app runs on offline history.");

            Assert.Equal(12, panel.RowCount);
            Assert.Contains("No live feed", panel.EmptyReason);
            Assert.Contains("offline history", panel.EmptyReason);
        });
    }

    private static string Tail(string text) => text.Length <= 8 ? text : text[^8..];
}
