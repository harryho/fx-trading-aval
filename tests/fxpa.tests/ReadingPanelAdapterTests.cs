using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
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
            Assert.Equal(new List<string> { "Symbol", "Bid", "Ask" }, panel.Headers);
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

    private static List<Bar> MinuteBars(int count)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + i * 0.0010d;
            bars.Add(new Bar(start.AddMinutes(i), open, open + 0.0005d, open - 0.0005d, open + 0.0002d, 0d));
        }

        return bars;
    }

    private static WorkspaceControl Workspace(SignalBoard board)
    {
        AppConst.InitAppSettings();
        var control = new WorkspaceControl(board);
        AnalysisSession session = control.Open(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(120));
        return control;
    }

    [Fact]
    public void A_populated_store_reaches_both_bound_panels()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(Board());

            Assert.Equal(2, control.OrdersPanel.RowCount);
            Assert.Equal(2, control.StatisticsPanel.RowCount);
            Assert.Equal("GBPUSD", control.OrdersPanel.RowCells(0)[0]);
            Assert.Equal("11:00:00", Tail(control.OrdersPanel.RowCells(0)[3]));
            Assert.Equal("Up", control.OrdersPanel.RowCells(0)[2]);
        });
    }

    [Fact]
    public void Changing_the_bound_session_re_filters_both_panels()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(Board());

            Assert.Equal(2, control.OrdersPanel.RowCount);
            control.Open(Symbol.EURUSD);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, control.OrdersPanel.RowCount);
            Assert.Equal("EURUSD", control.OrdersPanel.RowCells(0)[0]);
            Assert.Equal(1, control.StatisticsPanel.RowCount);
            Assert.Equal("EURUSD", control.StatisticsPanel.RowCells(0)[0]);
        });
    }

    [Fact]
    public void The_workspace_shows_the_panels_in_the_sources_arrangement()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(new SignalBoard());

            Assert.Equal("Orders", control.OrdersPanel.Caption);
            Assert.Equal("Statistics", control.StatisticsPanel.Caption);
            Assert.Equal(0, control.OrdersPanel.RowCount);
            Assert.Equal(0, control.StatisticsPanel.RowCount);
            Assert.Equal(12, control.Watchlist.RowCount);
            Assert.Contains("No live feed", control.Watchlist.EmptyReason);
        });
    }

    private static string Tail(string text) => text.Length <= 8 ? text : text[^8..];
}
