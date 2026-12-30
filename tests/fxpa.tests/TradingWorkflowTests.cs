using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The trading surface as a trader works it: every step is a click on a
/// real button or a tab, or text typed into a box of the shown window,
/// on the bundled history. What is read back is what the trader would
/// see: the words on the buttons, the rows of the two tables, the tabs'
/// captions and the line that says what the last act did. The replay's
/// clock is stood in for - a pulse is sent by hand.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class TradingWorkflowTests
{
    private const string IdleHint = "Start a replay to trade (Play, F5): an order fills at the replay's price.";
    private const string ReplayHint = "Buy opens at the ask and Sell at the bid. A stop loss and a take profit are optional.";

    private sealed class Stage
    {
        private readonly string _shots;
        private int _shot;

        public Stage(Window window, WorkspaceControl workspace, AnalysisSession session, string shots)
        {
            Window = window;
            Workspace = workspace;
            Session = session;
            _shots = shots;
        }

        public Window Window { get; }

        public WorkspaceControl Workspace { get; }

        public AnalysisSession Session { get; }

        public ReadingPanel Open => Workspace.OrdersPanel;

        public ReadingPanel Closed => Workspace.StatisticsPanel;

        public string Note => Workspace.TradeNoteText;

        /// <summary>The order marks the chart last painted.</summary>
        public IReadOnlyList<OrderMarkShape> Marks => Workspace.Chart.Surface!.Panes[0].OrderMarks;

        /// <summary>How many pixels of the plot lie right of the newest bar's right edge.</summary>
        public float Room
        {
            get
            {
                ChartViewState view = Session.View;
                return view.PlotArea.Right - view.PixelAt(new Pt(Session.Bars.Count * view.Pitch, 0f)).X;
            }
        }

        /// <summary>Walks the menu bar by clicks, down to the last item named.</summary>
        public MenuItem ChooseFromMenu(params string[] path)
        {
            ItemsControl parent = Workspace.MenuBar;
            MenuItem? item = null;
            foreach (string header in path)
            {
                item = parent.Items.OfType<MenuItem>()
                    .FirstOrDefault(entry => (entry.Header as string)?.Replace("_", string.Empty) == header);
                Assert.True(item is not null, $"the menu has no item '{header}'");
                Click(item!);
                parent = item!;
            }

            return item!;
        }

        public void Click(Point at)
        {
            Window.MouseMove(at);
            Window.MouseDown(at, MouseButton.Left);
            Window.MouseUp(at, MouseButton.Left);
            Settle();
        }

        public Point Centre(Control control)
            => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

        public void Click(Control control) => Click(Centre(control));

        /// <summary>Clicks into a box, and types over all that it holds.</summary>
        public void Type(TextBox box, string text)
        {
            Click(box);
            Assert.True(box.IsFocused, "the click did not put the caret in the box");
            Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
            Window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.Control);
            if (text.Length == 0)
            {
                Window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
                Window.KeyReleaseQwerty(PhysicalKey.Delete, RawInputModifiers.None);
            }
            else
            {
                Window.KeyTextInput(text);
            }

            Settle();
            Assert.Equal(text, box.Text ?? string.Empty);
        }

        public int Pulse(int times = 1)
        {
            int played = 0;
            for (int i = 0; i < times; i++)
            {
                played += Workspace.ReplayPulse();
            }

            Settle();
            return played;
        }

        /// <summary>Whether the whole of a control lies inside the window, where a pointer can reach it.</summary>
        public bool IsOnTheWindow(Control control)
        {
            Point? corner = control.TranslatePoint(new Point(0, 0), Window);
            return control.IsEffectivelyVisible && corner is { } at
                   && at.X >= 0 && at.Y >= 0
                   && at.X + control.Bounds.Width <= Window.ClientSize.Width + 0.5
                   && at.Y + control.Bounds.Height <= Window.ClientSize.Height + 0.5;
        }

        /// <summary>The one shown block of text that holds a sentence.</summary>
        public TextBlock Drawn(string sentence)
            => Workspace.GetVisualDescendants().OfType<TextBlock>()
                .Single(block => block.Text == sentence && block.IsEffectivelyVisible);

        /// <summary>A block's text as it is drawn: whole, or cut short and ending in an ellipsis.</summary>
        public string Written(TextBlock block)
            => string.Concat(block.TextLayout.TextLines.SelectMany(line => line.TextRuns).Select(run => run.Text.ToString()));

        public double Left(Control control) => control.TranslatePoint(new Point(0, 0), Window)!.Value.X;

        public double Right(Control control) => Left(control) + control.Bounds.Width;

        public double Bottom(Control control)
            => control.TranslatePoint(new Point(0, control.Bounds.Height), Window)!.Value.Y;

        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.CaptureRenderedFrame()?.Dispose();
        }

        public void Shot(string step)
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap? frame = Window.CaptureRenderedFrame();
            Assert.NotNull(frame);

            string? folder = Environment.GetEnvironmentVariable("FXPA_WORKFLOW_SHOTS");
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            Directory.CreateDirectory(folder);
            _shot++;
            frame!.Save(Path.Combine(folder, $"{_shots}-{_shot:00}-{step}.png"));
        }
    }

    private static void OnThePlatform(string shots, Action<Stage> work, int width = 1280, int height = 760)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl();

            // Delivered input runs a timer that has fallen due, so the
            // window's clock is held off and a fact sends every pulse.
            workspace.ReplayPulsePeriod = TimeSpan.FromDays(1);
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);

            var window = new Window { Width = width, Height = height, Content = workspace };
            window.Show();
            try
            {
                var stage = new Stage(window, workspace, session, shots);
                stage.Shot("opened");
                work(stage);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void Before_a_replay_the_ticket_waits_and_says_how_to_start()
    {
        OnThePlatform("idle", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;

            Assert.Equal(IdleHint, stage.Note);
            Assert.False(workspace.TradeNoteIsARefusal);
            Assert.False(workspace.SellButton.IsEnabled);
            Assert.False(workspace.BuyButton.IsEnabled);
            Assert.Equal(string.Empty, workspace.SellPriceText);
            Assert.Equal(string.Empty, workspace.BuyPriceText);
            Assert.Equal("0.10", workspace.TicketLots.Text);
            Assert.True(string.IsNullOrEmpty(workspace.TicketStopLoss.Text));
            Assert.True(string.IsNullOrEmpty(workspace.TicketTakeProfit.Text));
            Assert.Equal("none", workspace.TicketStopLoss.Watermark);
            Assert.Equal("Orders", workspace.OrdersTabCaption);
            Assert.Equal("Statistics", workspace.StatisticsTabCaption);
            Assert.Equal("No open orders.", stage.Open.EmptyNote);
            Assert.Equal(string.Empty, workspace.OpenTotalText);

            // A click on a button that waits places nothing.
            stage.Click(workspace.BuyButton);
            Assert.Empty(stage.Session.Orders.Orders);
            Assert.Equal(IdleHint, stage.Note);

            // Sell stands left of Buy, as the bid stands left of the ask in the watchlist.
            Assert.True(stage.Right(workspace.SellButton) <= stage.Left(workspace.BuyButton));

            stage.Click(workspace.StatisticsTab);
            Assert.StartsWith("No closed orders yet", stage.Closed.EmptyNote);
            Assert.Equal(string.Empty, workspace.RunSummaryText);
            stage.Shot("statistics-empty");
        });
    }

    [Fact]
    public void A_trader_buys_sells_closes_a_part_and_the_rest_and_reads_every_result()
    {
        OnThePlatform("trade", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);

            Assert.Equal(ReplayHint, stage.Note);
            Assert.True(workspace.BuyButton.IsEnabled);
            Assert.Equal("1.5435", workspace.SellPriceText);
            Assert.Equal("1.5437", workspace.BuyPriceText);

            stage.Click(workspace.BuyButton);
            Assert.Equal("Order #1: bought 0.10 at 1.5437.", stage.Note);
            Assert.False(workspace.TradeNoteIsARefusal);
            Assert.Equal("Orders (1)", workspace.OrdersTabCaption);
            Assert.Equal(new[] { "#1", "Buy", "0.10", "1.5437", "", "", "1.5435", "-2.00", "-2.0" }, stage.Open.RowCells(0));
            Assert.Equal("\u25B2", stage.Open.RowGlyph(0));
            Assert.True(stage.Open.CellIsColoured(0, 7), "a result that is a loss is not in the loss colour");
            Assert.False(stage.Open.CellIsColoured(0, 0), "an open order is coloured as if it had closed at a loss");
            Assert.Equal("Floating -2.00 USD", workspace.OpenTotalText);
            Assert.Equal("0.10", stage.Open.CloseBox(0)!.Text);

            // The chart marks the buy: an arrow up, whole inside the plot, at the newest bar.
            OrderMarkShape bought = Assert.Single(stage.Marks);
            Assert.True(bought.Up && bought.Opening);
            Fxpa.Core.Charting.PixelRect plot = stage.Session.View.PlotArea;
            Assert.All(bought.Outline, point => Assert.True(
                point.X >= plot.X && point.X <= plot.Right && point.Y >= plot.Y && point.Y <= plot.Bottom,
                "the mark is not whole inside the plot"));
            float barWidth = stage.Session.View.ViewZoom * stage.Session.View.Pitch;
            Assert.InRange(bought.Outline[0].X, plot.Right - 48f - barWidth, plot.Right - 48f);
            stage.Shot("bought");

            // The next key is the chart's: it does not press Buy again.
            stage.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            stage.Window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            stage.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            stage.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            stage.Settle();
            Assert.Single(stage.Session.Orders.Orders);

            // The last day opens 60 pips higher: the result moves with the tick.
            Assert.Equal(1, stage.Pulse());
            Assert.Equal("1.5495", workspace.SellPriceText);
            Assert.Equal("1.5497", workspace.BuyPriceText);
            Assert.Equal(new[] { "#1", "Buy", "0.10", "1.5437", "", "", "1.5495", "+58.00", "+58.0" }, stage.Open.RowCells(0));
            Assert.False(stage.Open.CellIsColoured(0, 7));
            Assert.Equal("Floating +58.00 USD", workspace.OpenTotalText);

            stage.Type(workspace.TicketLots, "0,2");
            stage.Type(workspace.TicketStopLoss, "1.5600");
            stage.Type(workspace.TicketTakeProfit, "1.5300");
            stage.Shot("ticket-typed");
            stage.Click(workspace.SellButton);
            Assert.Equal("Order #2: sold 0.20 at 1.5495, stop loss 1.5600, take profit 1.5300.", stage.Note);
            Assert.Equal("Orders (2)", workspace.OrdersTabCaption);
            Assert.Equal(
                new[] { "#2", "Sell", "0.20", "1.5495", "1.5600", "1.5300", "1.5497", "-4.00", "-2.0" }, stage.Open.RowCells(0));
            Assert.Equal("\u25BC", stage.Open.RowGlyph(0));
            Assert.Equal("#1", stage.Open.RowCells(1)[0]);
            Assert.Equal("Floating +54.00 USD", workspace.OpenTotalText);

            // The levels were that order's; the lots are the trader's size and stay.
            Assert.True(string.IsNullOrEmpty(workspace.TicketStopLoss.Text));
            Assert.True(string.IsNullOrEmpty(workspace.TicketTakeProfit.Text));
            Assert.Equal("0,2", workspace.TicketLots.Text);
            stage.Shot("two-open");

            // A part of the first order, by the lots typed into its row.
            stage.Type(stage.Open.CloseBox(1)!, "0.04");
            stage.Click(stage.Open.CloseButton(1)!);
            Assert.Equal("Order #1: closed 0.04 at 1.5495 for +23.20 USD, 0.06 still open.", stage.Note);
            Assert.Equal(new[] { "#1", "Buy", "0.06", "1.5437", "", "", "1.5495", "+34.80", "+58.0" }, stage.Open.RowCells(1));
            Assert.Equal("0.06", stage.Open.CloseBox(1)!.Text);
            Assert.Equal("Orders (2)", workspace.OrdersTabCaption);
            Assert.Equal("Statistics", workspace.StatisticsTabCaption);

            // Two orders opened and a part closed: an arrow for each, the close an outline pointing down.
            Assert.Equal(new[] { (true, true), (false, false), (false, true) }, stage.Marks.Select(mark => (mark.Up, mark.Opening)));
            stage.Shot("part-closed");

            // The rest of it, by the button alone.
            stage.Click(stage.Open.CloseButton(1)!);
            Assert.Equal("Order #1 closed at 1.5495: +58.00 USD, +58.0 pips.", stage.Note);
            Assert.Equal(1, stage.Open.RowCount);
            Assert.Equal("Orders (1)", workspace.OrdersTabCaption);
            Assert.Equal("Statistics (1)", workspace.StatisticsTabCaption);

            stage.Click(workspace.StatisticsTab);
            Assert.Equal(
                "Net +58.00 USD · Trades 1 · Wins 1 · Losses 0 · Gross profit +58.00 · Gross loss 0.00",
                workspace.RunSummaryText);
            Assert.Equal(
                new[]
                {
                    "#1", "Buy", "0.10", "+58.00", "+58.0", "trader", "30/12/2010 23:59", "1.5437",
                    "31/12/2010 10:00", "1.5495", "+580",
                },
                stage.Closed.RowCells(0));
            Assert.StartsWith("Closed in 2 parts: 0.04 at 1.5495", stage.Closed.RowTip(0));
            Assert.Null(stage.Closed.CloseButton(0));

            // The note is read on this tab as on the other.
            Assert.Equal("Order #1 closed at 1.5495: +58.00 USD, +58.0 pips.", stage.Note);
            stage.Shot("statistics");

            // Stop closes what is open at the last price, and the run's figures stay to be read.
            stage.Click(workspace.ReplayStopButton);
            Assert.Equal("Replay stopped: 1 open order closed at the last price.", stage.Note);
            Assert.Equal("Orders", workspace.OrdersTabCaption);
            Assert.Equal("Statistics (2)", workspace.StatisticsTabCaption);
            Assert.Equal("#2", stage.Closed.RowCells(0)[0]);
            Assert.Equal("replay stop", stage.Closed.RowCells(0)[5]);
            Assert.True(stage.Closed.CellIsColoured(0, 3), "a closed loss is not in the loss colour");
            Assert.Equal(
                "Net +54.00 USD · Trades 2 · Wins 1 · Losses 1 · Gross profit +58.00 · Gross loss -4.00",
                workspace.RunSummaryText);
            Assert.False(workspace.BuyButton.IsEnabled);
            Assert.Equal(string.Empty, workspace.BuyPriceText);
            stage.Shot("stopped");

            // The run's marks stay on the whole history; the next replay is a new run.
            Assert.Equal(5, stage.Session.OrderMarks().Count);
            stage.Click(workspace.ReplayPlayButton);
            Assert.Empty(stage.Marks);
            Assert.Equal(ReplayHint, stage.Note);
            Assert.Equal("Statistics", workspace.StatisticsTabCaption);
            Assert.Equal(0, stage.Closed.RowCount);
            Assert.Equal(string.Empty, workspace.RunSummaryText);
        });
    }

    [Fact]
    public void The_bar_being_formed_and_its_marks_stand_clear_of_the_charts_edge_and_the_chart_menu_switches_that()
    {
        OnThePlatform("shift", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(0f, stage.Room, 1);

            stage.Click(workspace.ReplayPlayButton);
            stage.Pulse();
            Assert.Equal(48f, stage.Room, 1);

            // A sell and a close at the bar being formed: both marks are whole, left of the room.
            stage.Click(workspace.SellButton);
            stage.Click(stage.Open.CloseButton(0)!);
            Fxpa.Core.Charting.PixelRect plot = stage.Session.View.PlotArea;
            Assert.Equal(2, stage.Marks.Count);
            Assert.All(stage.Marks, mark => Assert.All(mark.Outline, point => Assert.InRange(point.X, plot.X, plot.Right - 40f)));
            stage.Shot("shifted");

            MenuItem item = stage.ChooseFromMenu("Chart", "Chart shift");
            Assert.False(item.IsChecked);
            Assert.False(workspace.Editor.ChartShift);
            Assert.Equal(0f, stage.Room, 1);
            stage.Pulse(4);
            Assert.Equal(0f, stage.Room, 1);
            stage.Shot("at-the-edge");

            item = stage.ChooseFromMenu("Chart", "Chart shift");
            Assert.True(item.IsChecked);
            Assert.Equal(48f, stage.Room, 1);

            // The whole history is never shifted.
            stage.Click(workspace.ReplayStopButton);
            Assert.Equal(0f, stage.Room, 1);
            Assert.True(workspace.Editor.ChartShift);
        });
    }

    [Fact]
    public void A_ticket_that_cannot_be_placed_says_why_in_the_warning_colour_and_keeps_what_was_typed()
    {
        OnThePlatform("refused", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);

            stage.Type(workspace.TicketLots, "lots");
            stage.Click(workspace.BuyButton);
            Assert.Equal("Not placed: the volume is not a number: lots.", stage.Note);
            Assert.True(workspace.TradeNoteIsARefusal);
            Assert.Equal("lots", workspace.TicketLots.Text);
            Assert.Empty(stage.Session.Orders.Orders);
            stage.Shot("not-a-number");

            stage.Type(workspace.TicketLots, "");
            stage.Click(workspace.SellButton);
            Assert.Equal("Not placed: enter a volume in lots, from 0.01 to 100.", stage.Note);

            stage.Type(workspace.TicketLots, "0.10");
            stage.Type(workspace.TicketStopLoss, "1.5500");
            stage.Click(workspace.BuyButton);
            Assert.Equal("Not placed: a buy's stop loss must be below the bid.", stage.Note);
            Assert.True(workspace.TradeNoteIsARefusal);
            Assert.Equal("1.5500", workspace.TicketStopLoss.Text);
            Assert.Equal("Orders", workspace.OrdersTabCaption);
            stage.Shot("wrong-side");

            // The same ticket is a sell's: the stop stands above the ask.
            stage.Click(workspace.SellButton);
            Assert.Equal("Order #1: sold 0.10 at 1.5435, stop loss 1.5500.", stage.Note);
            Assert.False(workspace.TradeNoteIsARefusal);

            // More lots than the order has open.
            stage.Type(stage.Open.CloseBox(0)!, "0.5");
            stage.Click(stage.Open.CloseButton(0)!);
            Assert.Equal(
                "Not closed: the volume to close must be between 0.01 and the order's 0.10 lots, in steps of 0.01.",
                stage.Note);
            Assert.True(workspace.TradeNoteIsARefusal);
            Assert.Equal("0.5", stage.Open.CloseBox(0)!.Text);
            Assert.Equal(1, stage.Open.RowCount);
            stage.Shot("too-many-lots");
        });
    }

    [Fact]
    public void A_stop_met_by_a_tick_closes_the_order_and_the_window_says_so()
    {
        OnThePlatform("stopped-out", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            stage.Type(workspace.TicketStopLoss, "1.5490");
            stage.Click(workspace.SellButton);
            stage.Type(workspace.TicketTakeProfit, "1.5490");
            stage.Click(workspace.BuyButton);
            Assert.Equal("Orders (2)", workspace.OrdersTabCaption);

            stage.Pulse();

            Assert.Equal("2 orders closed on their stops and targets.", stage.Note);
            Assert.Equal("Orders", workspace.OrdersTabCaption);
            Assert.Equal("Statistics (2)", workspace.StatisticsTabCaption);
            Assert.Equal(0, stage.Open.RowCount);
            Assert.Equal("No open orders.", stage.Open.EmptyNote);
            Assert.Equal(string.Empty, workspace.OpenTotalText);

            stage.Click(workspace.StatisticsTab);
            Assert.Equal(new[] { "#2", "#1" }, new[] { stage.Closed.RowCells(0)[0], stage.Closed.RowCells(1)[0] });
            Assert.Equal("take profit", stage.Closed.RowCells(0)[5]);
            Assert.Equal("stop loss", stage.Closed.RowCells(1)[5]);
            Assert.Equal("-62.00", stage.Closed.RowCells(1)[3]);
            Assert.True(stage.Closed.CellIsColoured(1, 0));
            Assert.False(stage.Closed.CellIsColoured(0, 0));
            stage.Shot("statistics");
        });
    }

    [Fact]
    public void A_tick_that_lands_inside_a_click_does_not_lose_the_click()
    {
        OnThePlatform("mid-click", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            stage.Click(workspace.BuyButton);

            Point close = stage.Centre(stage.Open.CloseButton(0)!);
            stage.Window.MouseMove(close);
            stage.Window.MouseDown(close, MouseButton.Left);
            Assert.Equal(1, stage.Pulse());
            stage.Window.MouseUp(close, MouseButton.Left);
            stage.Settle();

            Assert.Equal("Order #1 closed at 1.5495: +58.00 USD, +58.0 pips.", stage.Note);

            // And on the ticket's own button, whose price a tick rewrites.
            Point buy = stage.Centre(workspace.BuyButton);
            stage.Window.MouseMove(buy);
            stage.Window.MouseDown(buy, MouseButton.Left);
            stage.Pulse();
            stage.Window.MouseUp(buy, MouseButton.Left);
            stage.Settle();
            Assert.Equal("Order #2: bought 0.10 at 1.5497.", stage.Note);
        });
    }

    [Fact]
    public void A_symbol_with_no_history_has_no_price_to_trade_at_and_the_ticket_says_so()
    {
        OnThePlatform("no-history", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            ComboBox chooser = workspace.SessionChooser;
            stage.Click(chooser);
            Assert.True(chooser.IsDropDownOpen, "the symbol drop-down did not open");
            Control? row = chooser.ContainerFromIndex(workspace.Editor.Symbols.ToList().IndexOf(Symbol.USDJPY));
            Assert.NotNull(row);
            stage.Click(row!);

            Assert.Equal(Symbol.USDJPY, workspace.Editor.Session!.Symbol);
            Assert.Equal("No history is loaded for USDJPY: there is no price to trade at.", stage.Note);
            Assert.False(workspace.BuyButton.IsEnabled);
            Assert.False(workspace.SellButton.IsEnabled);
            stage.Shot("no-history");
        });
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1024, 640)]
    [InlineData(1280, 760)]
    [InlineData(1920, 1040)]
    public void The_ticket_and_the_newest_order_are_whole_and_reachable_in_every_window(int width, int height)
    {
        OnThePlatform($"size-{width}x{height}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            stage.Type(workspace.TicketStopLoss, "1.5400");
            stage.Type(workspace.TicketTakeProfit, "1.5500");
            stage.Click(workspace.BuyButton);
            stage.Click(workspace.SellButton);
            stage.Click(workspace.BuyButton);
            stage.Pulse(2);
            Assert.Equal("Orders (3)", workspace.OrdersTabCaption);
            stage.Shot("three-open");

            foreach (Control control in new Control[]
                     {
                         workspace.TicketLots, workspace.TicketStopLoss, workspace.TicketTakeProfit,
                         workspace.SellButton, workspace.BuyButton,
                         stage.Open.CloseBox(0)!, stage.Open.CloseButton(0)!,
                     })
            {
                Assert.True(stage.IsOnTheWindow(control), $"{control.GetType().Name} is not whole in a {width}x{height} window");
            }

            // The note starts clear of the two captions, and what the
            // open orders stand at is read whole at the ticket's end.
            TextBlock note = stage.Drawn(stage.Note);
            Assert.True(stage.Left(note) >= stage.Right(workspace.StatisticsTab), "the note stands on a tab's caption");
            Assert.True(stage.IsOnTheWindow(note));
            Assert.Equal("Floating +54.00 USD", workspace.OpenTotalText);
            Assert.Equal(workspace.OpenTotalText, stage.Written(stage.Drawn(workspace.OpenTotalText)));

            // Three orders are read without a scroll in every window, the smallest too.
            int whole = Enumerable.Range(0, 3).Count(row => stage.IsOnTheWindow(stage.Open.CloseButton(row)!)
                                                          && stage.Bottom(stage.Open.CloseButton(row)!) <= stage.Bottom(stage.Open));
            Assert.Equal(3, whole);

            // The newest order is closed from its row, whatever the window.
            stage.Click(stage.Open.CloseButton(0)!);
            Assert.StartsWith("Order #3 closed at 1.5495", stage.Note);
            Assert.Equal("Orders (2)", workspace.OrdersTabCaption);
            Assert.Equal("Statistics (1)", workspace.StatisticsTabCaption);

            stage.Click(workspace.StatisticsTab);
            Assert.True(stage.Closed.IsEffectivelyVisible);
            Assert.StartsWith("Net ", workspace.RunSummaryText);
            stage.Shot("statistics");

            stage.Click(workspace.OrdersTab);
            Assert.True(stage.Open.IsEffectivelyVisible);
        }, width, height);
    }
}
