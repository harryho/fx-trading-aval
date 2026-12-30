using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The reading panels' own wiring: the headers they declare, the rows
/// they draw, the colour a result is written in, and the rows that are kept
/// from one writing to the next. Every fact runs on the headless
/// platform's own thread, on bare controls.
/// </summary>
public class ReadingPanelAdapterTests
{
    /// <summary>The tones of a three-cell row whose last cell is its result.</summary>
    private static FigureTone[] Result(FigureTone tone) => new[] { FigureTone.Plain, FigureTone.Plain, tone };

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
    public void A_result_is_written_in_its_tones_colour_and_no_cell_is_filled()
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
                        "GBPUSD", "1.2345", "Up", "01/02/2026 11:00:00", "01/02/2026 11:30:00", "5.5", "+25",
                    },
                    1,
                    false)
                {
                    Tones = new[]
                    {
                        FigureTone.Plain, FigureTone.Loss, FigureTone.Plain, FigureTone.Plain, FigureTone.Plain,
                        FigureTone.Plain, FigureTone.Gain,
                    },
                },
            });

            // A row that is a loss and names no tone is written as any other.
            Assert.All(Enumerable.Range(0, 7), cell => Assert.Null(panel.CellInk(0, cell)));

            Assert.Equal(Color.Parse(DirectionColours.Down.Solid), ((ISolidColorBrush)panel.CellInk(1, 1)!).Color);
            Assert.Equal(Color.Parse(DirectionColours.Up.Solid), ((ISolidColorBrush)panel.CellInk(1, 6)!).Color);
            Assert.All(new[] { 0, 2, 3, 4, 5 }, cell => Assert.Null(panel.CellInk(1, cell)));

            Assert.DoesNotContain(panel.GetLogicalDescendants().OfType<Border>(), box => box.Background is not null);

            // A result that turns is written in its new tone, and one
            // that comes to nought in no colour of its own.
            panel.SetRows(new List<PanelRow>
            {
                new(new List<string> { "GBPUSD", "1.2345", "Up", "", "", "", "0" }, 1, false)
                {
                    Tones = new[] { FigureTone.Plain, FigureTone.Gain },
                },
            });
            Assert.Equal(Color.Parse(DirectionColours.Up.Solid), ((ISolidColorBrush)panel.CellInk(0, 1)!).Color);
            Assert.Null(panel.CellInk(0, 6));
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

    [Fact]
    public void A_keyed_row_is_rewritten_where_it_stands_and_keeps_what_is_typed_in_its_box()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var closed = new List<(int Ticket, string Volume)>();
            var panel = new ReadingPanel("Orders");
            panel.SetColumns(new[] { new PanelColumn("Order", 3), new PanelColumn("Lots", 3), new PanelColumn("Profit", 5) });
            panel.EnableClosing(1, (ticket, volume) => closed.Add((ticket, volume)));
            panel.SetRows(new List<PanelRow>
            {
                new(new List<string> { "#2", "0.20", "+1.00" }, 0, false) { Key = 2, Tip = "Opened then", Tones = Result(FigureTone.Gain) },
                new(new List<string> { "#1", "0.10", "-1.00" }, 1, false) { Key = 1, Tones = Result(FigureTone.Loss) },
            });

            Assert.Equal(new[] { "Order", "Lots", "Profit" }, panel.Headers);
            Button button = panel.CloseButton(0)!;
            TextBox box = panel.CloseBox(0)!;
            Assert.Equal("0.20", box.Text);
            Assert.Equal("0.10", panel.CloseBox(1)!.Text);
            Assert.Equal("Opened then", panel.RowTip(0));
            Assert.Equal(string.Empty, panel.RowTip(1));

            // A tick moves the result: the row is the same row, and the
            // lots the trader is typing are left alone.
            box.Text = "0.05";
            panel.SetRows(new List<PanelRow>
            {
                new(new List<string> { "#2", "0.20", "-3.00" }, 0, false) { Key = 2, Tones = Result(FigureTone.Loss) },
                new(new List<string> { "#1", "0.10", "+2.00" }, 1, false) { Key = 1, Tones = Result(FigureTone.Gain) },
            });
            Assert.Same(button, panel.CloseButton(0));
            Assert.Equal("0.05", panel.CloseBox(0)!.Text);
            Assert.Equal("-3.00", panel.RowCells(0)[2]);

            // The row that was kept wears its result's new tone.
            Assert.Equal(Color.Parse(DirectionColours.Down.Solid), ((ISolidColorBrush)panel.CellInk(0, 2)!).Color);
            Assert.Equal(Color.Parse(DirectionColours.Up.Solid), ((ISolidColorBrush)panel.CellInk(1, 2)!).Color);
            Assert.Null(panel.CellInk(0, 0));
            Assert.Equal(string.Empty, panel.RowTip(0));

            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(new[] { (2, "0.05") }, closed);

            // A part closed changes the lots open, and the box follows it.
            panel.SetRows(new List<PanelRow>
            {
                new(new List<string> { "#2", "0.15", "-2.25" }, 0, false) { Key = 2, Tones = Result(FigureTone.Loss) },
                new(new List<string> { "#1", "0.10", "+2.00" }, 1, false) { Key = 1 },
            });
            Assert.Same(button, panel.CloseButton(0));
            Assert.Equal("0.15", panel.CloseBox(0)!.Text);

            // A tick closes the order above: the row under it moves up
            // as the row it was, with the lots being typed into it.
            Button lower = panel.CloseButton(1)!;
            panel.CloseBox(1)!.Text = "0.07";
            panel.SetRows(new List<PanelRow> { new(new List<string> { "#1", "0.10", "+2.00" }, 1, false) { Key = 1 } });
            Assert.Equal(1, panel.RowCount);
            Assert.Same(lower, panel.CloseButton(0));
            Assert.Equal("0.07", panel.CloseBox(0)!.Text);

            // A new order goes in above it, and it is still that row.
            panel.SetRows(new List<PanelRow>
            {
                new(new List<string> { "#3", "0.30", "-6.00" }, 0, true) { Key = 3 },
                new(new List<string> { "#1", "0.10", "+2.50" }, 1, false) { Key = 1 },
            });
            Assert.Equal(new[] { "#3", "0.30", "-6.00" }, panel.RowCells(0));
            Assert.Equal("0.30", panel.CloseBox(0)!.Text);
            Assert.Same(lower, panel.CloseButton(1));
            Assert.Equal("0.07", panel.CloseBox(1)!.Text);
            Assert.Equal("+2.50", panel.RowCells(1)[2]);
            lower.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((1, "0.07"), closed[1]);

            // A row that is only read has no box and no button.
            var read = new ReadingPanel("Statistics");
            read.SetHeaders(new[] { "Order" });
            read.SetRows(new List<PanelRow> { new(new List<string> { "#1" }, 1, false) { Key = 1 } });
            Assert.Null(read.CloseButton(0));
            Assert.Null(read.CloseBox(0));
        });
    }

    [Fact]
    public void The_workspace_shows_the_tabs_under_the_sources_captions_and_empty_until_an_order_is_placed()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var control = new WorkspaceControl();
            control.Open(Symbol.GBPUSD);

            Assert.Equal("Orders", control.OrdersPanel.Caption);
            Assert.Equal("Statistics", control.StatisticsPanel.Caption);
            Assert.Equal("Orders", control.OrdersTabCaption);
            Assert.Equal("Statistics", control.StatisticsTabCaption);
            Assert.Equal(0, control.OrdersPanel.RowCount);
            Assert.Equal(0, control.StatisticsPanel.RowCount);
            Assert.Equal(OrderTables.NoOpenOrders, control.OrdersPanel.EmptyNote);
            Assert.Equal(OrderTables.NoClosedOrders, control.StatisticsPanel.EmptyNote);
            Assert.Equal(OrderTables.OpenColumns.Select(column => column.Header), control.OrdersPanel.Headers);
            Assert.Equal(OrderTables.ClosedColumns.Select(column => column.Header), control.StatisticsPanel.Headers);
            Assert.Equal(12, control.Watchlist.RowCount);
            Assert.Contains("No live feed", control.Watchlist.EmptyReason);
        });
    }

    [Fact]
    public void Figures_stand_against_their_columns_right_edge_and_a_header_says_what_it_was_given_to_say()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var panel = new ReadingPanel("Statistics");
            panel.SetColumns(new[]
            {
                new PanelColumn("Order", 3),
                new PanelColumn("Profit", 5, Figures: true),
                new PanelColumn("Points", 4, Figures: true, Tip: "Profit/Loss (Point)"),
            });
            panel.SetRows(new List<PanelRow> { new(new List<string> { "#1", "-1.00", "-10" }, 1, true) { Key = 1 } });

            var right = Avalonia.Media.TextAlignment.Right;
            var left = Avalonia.Media.TextAlignment.Left;
            Assert.Equal(new[] { left, right, right }, Enumerable.Range(0, 3).Select(i => panel.HeaderText(i)!.TextAlignment));
            Assert.Equal(
                new[] { left, right, right },
                Enumerable.Range(0, 3).Select(i => ((TextBlock)panel.CellBox(0, i)!.Child!).TextAlignment));

            Assert.Equal("Profit/Loss (Point)", ToolTip.GetTip((Control)panel.HeaderText(2)!.Parent!));
            Assert.Null(ToolTip.GetTip((Control)panel.HeaderText(1)!.Parent!));

            // A figure too long for its column ends in an ellipsis: it is
            // never cut at its sign.
            Assert.All(
                Enumerable.Range(0, 3),
                i => Assert.Equal(TextTrimming.CharacterEllipsis, ((TextBlock)panel.CellBox(0, i)!.Child!).TextTrimming));

            // A cell stops short of its column's edges, so two figures
            // side by side are two.
            Border box = panel.CellBox(0, 1)!;
            Assert.True(box.Margin.Left > 0 && box.Margin.Right > 0 && box.Margin.Top > 0, $"the cell's margin is {box.Margin}");
            Assert.Null(box.Background);
            Assert.Null(panel.CellBox(0, 3));

            // A panel as high as three rows is its headers and three rows.
            Assert.Equal(ReadingPanel.HeightFor(3) - ReadingPanel.HeightFor(2), ReadingPanel.HeightFor(2) - ReadingPanel.HeightFor(1));
            Assert.Equal(26, ReadingPanel.HeightFor(3) - ReadingPanel.HeightFor(2));
        });
    }
}
