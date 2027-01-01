using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Fxpa.App;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The ticket's figures and the two tables in windows of several
/// widths, worked by clicks and typing on the shown window: a comma in
/// a level, a refusal that names both prices, what a part close made,
/// and the closed orders in a window too narrow for all their columns.
/// </summary>
public class TicketAndTablesWorkflowTests
{
    private static readonly Color Gain = Color.Parse(DirectionColours.Up.Solid);

    private static readonly string[] NarrowHeaders =
    {
        "Order", "Buy/Sell", "Lots", "Profit", "Pips", "Closed by", "Close Time", "Close Price",
    };

    [Fact]
    public void A_comma_typed_in_a_level_is_read_beside_the_price_and_the_note_says_the_level_as_read()
    {
        WindowStage.Run("comma", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);

            stage.Type(workspace.TicketLots, "0,2");
            stage.Type(workspace.TicketStopLoss, "1,545");
            stage.Type(workspace.TicketTakeProfit, "1,54");
            stage.Click(workspace.SellButton);

            Assert.Equal("Order #1: sold 0.20 at 1.5435, stop loss 1.5450, take profit 1.5400.", stage.Note);
            Assert.False(workspace.TradeNoteIsARefusal);
            Assert.Equal(new[] { "0.20", "1.5435", "1.5450", "1.5400" }, stage.Open.RowCells(0).Skip(2).Take(4));
            stage.Shot("comma-read");

            // On the wrong side, the refusal names the level as it was
            // read and the price it was held against.
            stage.Type(workspace.TicketStopLoss, "1,545");
            stage.Click(workspace.BuyButton);
            Assert.Equal("Not placed: a buy's stop loss (1.5450) must be below the bid (1.5435).", stage.Note);
            Assert.True(workspace.TradeNoteIsARefusal);
            Assert.Equal(stage.Note, stage.Written(stage.Drawn(stage.Note)));
            Assert.Equal("1,545", workspace.TicketStopLoss.Text);
            stage.Shot("refusal-with-both-prices");

            // Two marks are never guessed at.
            stage.Type(workspace.TicketStopLoss, "1,5,4");
            stage.Click(workspace.BuyButton);
            Assert.Equal("Not placed: the stop loss is not a number: 1,5,4.", stage.Note);
            Assert.Equal(1, stage.Open.RowCount);
        });
    }

    [Theory]
    [InlineData(800, 600, false)]
    [InlineData(1024, 640, true)]
    [InlineData(1280, 760, true)]
    public void A_part_closed_shows_what_it_made_beside_the_floating_figure(int width, int height, bool sideBySide)
    {
        WindowStage.Run($"realised-{width}x{height}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            stage.Click(workspace.BuyButton);
            stage.Pulse();
            Assert.Equal("Floating +58.00 USD", workspace.OpenTotalText);
            double chartHeight = workspace.Chart.Bounds.Height;
            Assert.Equal(
                "Floating +58.00 USD: what closing every open order now would add to the run.",
                ToolTip.GetTip(stage.Drawn(workspace.OpenTotalText)));

            stage.Type(stage.Open.CloseBox(0)!, "0.04");
            stage.Click(stage.Open.CloseButton(0)!);
            Assert.Equal("Order #1: closed 0.04 at 1.5495 for +23.20 USD, 0.06 still open.", stage.Note);

            // The row's result is of the lots still open; the part's
            // money has not left the tab.
            Assert.Equal("+34.80", stage.Open.RowCells(0)[7]);
            TextBlock total = stage.Drawn(workspace.OpenTotalText);
            Assert.True(stage.IsOnTheWindow(total), "the open orders' total is off the window");
            Assert.Equal(Gain, stage.TotalInk);
            Assert.Equal(Gain, (workspace.OpenRealisedInk as ISolidColorBrush)?.Color);

            // Both figures are whole in every window: side by side
            // where the strip has the room, and one above the other in
            // the smallest, where it has not. The strip is no higher
            // for the second line, and the chart no shorter.
            Assert.Equal(
                sideBySide
                    ? new[] { "Floating +34.80 USD \u00B7 Realised +23.20 USD" }
                    : new[] { "Floating +34.80 USD", "Realised +23.20 USD" },
                stage.WrittenLines(total));
            Assert.True(sideBySide || total.FontSize <= total.LineHeight, "the two lines are set closer than their letters are high");
            var strip = (Control)total.Parent!.Parent!;
            Assert.True(stage.Top(total) >= stage.Top(strip) && stage.Bottom(total) <= stage.Bottom(strip), "the figures leave their strip");
            Assert.Equal(chartHeight, workspace.Chart.Bounds.Height);
            Assert.Equal(
                "Floating +34.80 USD: what closing every open order now would add to the run."
                + " Realised +23.20 USD: what the parts already closed out of these orders have made; it is in the run's net.",
                ToolTip.GetTip(total));
            stage.Shot("part-closed");

            // With the order closed there is nothing floating and
            // nothing of an open order realised: the run's net has it.
            stage.Click(stage.Open.CloseButton(0)!);
            Assert.Equal(string.Empty, workspace.OpenTotalText);
            stage.Click(workspace.StatisticsTab);
            Assert.StartsWith("Net +58.00 USD", workspace.RunSummaryText);
        }, width, height);
    }

    [Fact]
    public void A_narrow_window_leaves_columns_of_the_closed_orders_out_and_a_wider_one_brings_them_back()
    {
        WindowStage.Run("closed-fit", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            for (int order = 0; order < 5; order++)
            {
                stage.Click(workspace.BuyButton);
            }

            stage.Pulse();
            stage.Click(workspace.ReplayStopButton);
            stage.Click(workspace.StatisticsTab);
            Assert.Equal("Statistics (5)", workspace.StatisticsTabCaption);

            // The smallest window: the result, how the order closed and
            // where, all whole, with the rows' scroll bar on the window.
            Assert.Equal(NarrowHeaders, stage.ShownHeaders(stage.Closed));
            Assert.False(stage.ScrollsSideways(stage.Closed));
            Assert.Equal((3, 0), stage.RowsShown(stage.Closed));
            Assert.All(
                Enumerable.Range(0, 3).SelectMany(row => stage.HeadersAndCells(stage.Closed, row)),
                text => Assert.Equal(text.Held, text.Drawn));
            ScrollBar bar = stage.RowsBar(stage.Closed)!;
            Assert.True(stage.IsOnTheWindow(bar), "the rows' scroll bar is off the smallest window");

            // What the columns left out held is said by the row.
            Assert.Equal(
                "Opened 30/12/2010 23:59 at 1.5437, closed 31/12/2010 10:00 at 1.5495: +580 points.",
                stage.Closed.RowTip(0));
            stage.Shot("800");

            // Made wider, the columns come back in the order they
            // matter, each at the pixel that gives it room: the opening
            // price, its time, the points.
            string[] withTheOpeningPrice =
            {
                "Order", "Buy/Sell", "Lots", "Profit", "Pips", "Closed by", "Open Price", "Close Time", "Close Price",
            };

            // A window resized under a resting pointer leaves the tab's
            // hover shade to the timing of a frame: the pointer waits on
            // the menu bar's bare end.
            stage.Move(new Avalonia.Point(stage.Right(workspace.MenuBar) - 20, stage.Top(workspace.MenuBar) + workspace.MenuBar.Bounds.Height / 2));
            stage.Resize(809, 600);
            Assert.Equal(NarrowHeaders, stage.ShownHeaders(stage.Closed));
            stage.Resize(810, 600);
            Assert.Equal(withTheOpeningPrice, stage.ShownHeaders(stage.Closed));
            Assert.False(stage.ScrollsSideways(stage.Closed));
            Assert.True(stage.IsOnTheWindow(stage.RowsBar(stage.Closed)!));
            stage.Shot("810");

            stage.Resize(952, 600);
            Assert.Equal(withTheOpeningPrice, stage.ShownHeaders(stage.Closed));
            stage.Resize(953, 600);
            Assert.Equal(stage.Closed.Headers.Take(10), stage.ShownHeaders(stage.Closed));
            Assert.False(stage.ScrollsSideways(stage.Closed));
            Assert.True(stage.IsOnTheWindow(stage.RowsBar(stage.Closed)!));
            stage.Shot("953");

            stage.Resize(1012, 600);
            Assert.Equal(stage.Closed.Headers.Take(10), stage.ShownHeaders(stage.Closed));
            stage.Resize(1013, 600);
            Assert.Equal(stage.Closed.Headers, stage.ShownHeaders(stage.Closed));
            stage.Resize(1024, 640);
            Assert.Equal(stage.Closed.Headers, stage.ShownHeaders(stage.Closed));
            Assert.False(stage.ScrollsSideways(stage.Closed));
            Assert.True(stage.IsOnTheWindow(stage.RowsBar(stage.Closed)!));
            Assert.All(stage.HeadersAndCells(stage.Closed, 0), text => Assert.Equal(text.Held, text.Drawn));
            stage.Shot("1024");

            // And narrower again, they go as they came.
            stage.Resize(800, 600);
            Assert.Equal(NarrowHeaders, stage.ShownHeaders(stage.Closed));
            Assert.False(stage.ScrollsSideways(stage.Closed));

            // An order closed while the narrow table is on the screen
            // takes its row with the same columns left out.
            stage.Click(workspace.OrdersTab);
            stage.Click(workspace.ReplayPlayButton);
            stage.Click(workspace.BuyButton);
            stage.Click(workspace.StatisticsTab);
            int closedBefore = stage.Closed.RowCount;
            stage.Click(workspace.ReplayStopButton);
            Assert.Equal(closedBefore + 1, stage.Closed.RowCount);
            Assert.Equal(NarrowHeaders, stage.ShownHeaders(stage.Closed));
            Assert.All(stage.HeadersAndCells(stage.Closed, 0), text => Assert.Equal(text.Held, text.Drawn));
            Assert.False(stage.ScrollsSideways(stage.Closed));

            // The open orders have every column in every window.
            stage.Click(workspace.OrdersTab);
            Assert.Equal(stage.Open.Headers, stage.ShownHeaders(stage.Open));
        }, 800, 600);
    }
}
