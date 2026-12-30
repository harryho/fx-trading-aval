using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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

    private static readonly Color Gain = Color.Parse(DirectionColours.Up.Solid);
    private static readonly Color Loss = Color.Parse(DirectionColours.Down.Solid);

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

        /// <summary>Charts a symbol by a click on its row of the tool row's drop-down.</summary>
        public void ChooseSymbol(Symbol symbol)
        {
            ComboBox chooser = Workspace.SessionChooser;
            Click(chooser);
            Assert.True(chooser.IsDropDownOpen, "the symbol drop-down did not open");
            Control? row = chooser.ContainerFromIndex(Workspace.Editor.Symbols.ToList().IndexOf(symbol));
            Assert.NotNull(row);
            Click(row!);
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
                .Single(block => (block.Inlines is { Count: > 0 } runs ? runs.Text : block.Text) == sentence
                                 && block.IsEffectivelyVisible);

        /// <summary>A block's text as it is drawn: whole, or cut short and ending in an ellipsis.</summary>
        public string Written(TextBlock block)
            => string.Concat(block.TextLayout.TextLines.SelectMany(line => line.TextRuns).Select(run => run.Text.ToString()));

        /// <summary>A table's sideways scroller: the headers and the rows move in it together.</summary>
        public ScrollViewer Across(ReadingPanel panel) => panel.GetVisualDescendants().OfType<ScrollViewer>().First();

        /// <summary>The rows' own scroller, under the headers.</summary>
        public ScrollViewer Rows(ReadingPanel panel) => panel.GetVisualDescendants().OfType<ScrollViewer>().ElementAt(1);

        /// <summary>Whether a table is wider than the room it has.</summary>
        public bool ScrollsSideways(ReadingPanel panel) => Across(panel).Extent.Width > Across(panel).Viewport.Width + 0.5;

        /// <summary>How many of a table's rows are whole in the rows' view, and how many its edge cuts.</summary>
        public (int Whole, int Cut) RowsShown(ReadingPanel panel)
        {
            ScrollViewer rows = Rows(panel);
            double top = rows.TranslatePoint(new Point(0, 0), Window)!.Value.Y;
            double bottom = top + rows.Viewport.Height;
            int whole = 0;
            int cut = 0;
            for (int row = 0; row < panel.RowCount; row++)
            {
                var line = (Control)panel.CellBox(row, 0)!.Parent!;
                double from = line.TranslatePoint(new Point(0, 0), Window)!.Value.Y;
                double to = from + line.Bounds.Height;
                if (from >= top - 0.5 && to <= bottom + 0.5)
                {
                    whole++;
                }
                else if (to > top + 0.5 && from < bottom - 0.5)
                {
                    cut++;
                }
            }

            return (whole, cut);
        }

        /// <summary>Every header of a table and every cell of one row, as each is drawn against what it holds.</summary>
        public IEnumerable<(string Held, string Drawn)> HeadersAndCells(ReadingPanel panel, int row)
        {
            for (int column = 0; column < panel.Headers.Count; column++)
            {
                yield return (panel.Headers[column], Written(panel.HeaderText(column)!));
                var cell = (TextBlock)panel.CellBox(row, column)!.Child!;
                yield return (cell.Text ?? string.Empty, Written(cell));
            }
        }

        /// <summary>Whether a box shows all it holds: none of its text lies outside the box's own view of it.</summary>
        public bool ShowsItsTextWhole(TextBox box)
        {
            TextPresenter text = box.GetVisualDescendants().OfType<TextPresenter>().Single();
            ScrollViewer view = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
            return text.TextLayout.WidthIncludingTrailingWhitespace <= view.Viewport.Width + 0.5
                   && view.Extent.Width <= view.Viewport.Width + 0.5;
        }

        /// <summary>The colour a block of text, or a tab's caption, is written in.</summary>
        public Color Ink(Control written)
            => ((ISolidColorBrush)(written is TextBlock block
                ? block.Foreground!
                : written.GetVisualDescendants().OfType<TextBlock>().First().Foreground!)).Color;

        /// <summary>The colour of the chrome's plain words.</summary>
        public Color PlainInk => ((ISolidColorBrush)Workspace.Foreground!).Color;

        /// <summary>The colour a table's cell is written in where it has one of its own.</summary>
        public Color? CellInk(ReadingPanel panel, int row, int column) => (panel.CellInk(row, column) as ISolidColorBrush)?.Color;

        /// <summary>The colour the open orders' total is written in where it has one of its own.</summary>
        public Color? TotalInk => (Workspace.OpenTotalInk as ISolidColorBrush)?.Color;

        /// <summary>Whether a table paints nothing behind any of its cells.</summary>
        public bool FillsNoCell(ReadingPanel panel)
            => !panel.GetLogicalDescendants().OfType<Border>().Any(box => box.Background is not null);

        /// <summary>
        /// How many of a control's pixels the window draws in a colour.
        /// A letter's edge is blended with what is behind it, and its
        /// stems are the colour itself, so the count is of the stems.
        /// </summary>
        public int Inked(Control control, Color colour) => InkedPixels(control, colour).Count;

        /// <summary>The window's pixels of a control that are drawn in a colour.</summary>
        public List<PixelPoint> InkedPixels(Control control, Color colour)
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap frame = Window.CaptureRenderedFrame()!;
            using ILockedFramebuffer pixels = frame.Lock();
            bool blueFirst = pixels.Format == PixelFormat.Bgra8888;
            int top = (int)Math.Ceiling(Bottom(control) - control.Bounds.Height);
            var inked = new List<PixelPoint>();
            for (int y = top; y < (int)Math.Floor(Bottom(control)); y++)
            {
                for (int x = (int)Math.Ceiling(Left(control)); x < (int)Math.Floor(Right(control)); x++)
                {
                    int at = y * pixels.RowBytes + x * 4;
                    byte first = Marshal.ReadByte(pixels.Address, at);
                    byte green = Marshal.ReadByte(pixels.Address, at + 1);
                    byte third = Marshal.ReadByte(pixels.Address, at + 2);
                    if (Math.Abs((blueFirst ? third : first) - colour.R) <= 4
                        && Math.Abs(green - colour.G) <= 4
                        && Math.Abs((blueFirst ? first : third) - colour.B) <= 4)
                    {
                        inked.Add(new PixelPoint(x, y));
                    }
                }
            }

            return inked;
        }

        /// <summary>The colour of the ticket's labels: the chrome's muted text.</summary>
        public Color MutedInk
            => Ink(((Panel)Workspace.TicketLots.Parent!).Children.OfType<TextBlock>().First());

        public double Left(Control control) => control.TranslatePoint(new Point(0, 0), Window)!.Value.X;

        public double Top(Control control) => control.TranslatePoint(new Point(0, 0), Window)!.Value.Y;

        public void Move(Point to)
        {
            Window.MouseMove(to);
            Settle();
        }

        /// <summary>
        /// Presses at one point, carries the pointer to another by way
        /// of a point between, and lets go there. The window is laid out
        /// after each step, as it is between two moves of a hand.
        /// </summary>
        public void Drag(Point from, Point to)
        {
            Move(from);
            Window.MouseDown(from, MouseButton.Left);
            Move(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
            Move(to);
            Window.MouseUp(to, MouseButton.Left);
            Settle();
        }

        /// <summary>Gives the window a new size, as a drag on its frame does.</summary>
        public void Resize(double width, double height)
        {
            Window.Width = width;
            Window.Height = height;
            Settle();
            Settle();
        }

        /// <summary>The scroll bar of a table's rows, where it is shown.</summary>
        public ScrollBar? RowsBar(ReadingPanel panel)
            => Rows(panel).GetVisualDescendants().OfType<ScrollBar>()
                .SingleOrDefault(found => found.Orientation == Orientation.Vertical && found.IsEffectivelyVisible);

        public static Color Colour(IBrush brush) => ((ISolidColorBrush)brush).Color;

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

            // Guidance is written quietly: in the labels' muted colour, at their weight.
            TextBlock hint = stage.Drawn(IdleHint);
            Assert.Equal(stage.MutedInk, stage.Ink(hint));
            Assert.NotEqual(stage.PlainInk, stage.MutedInk);
            Assert.Equal(FontWeight.Normal, hint.FontWeight);

            // A tab's caption is read as any other word of the chrome,
            // and the chosen tab's is the heavier of the two. The words
            // under a tab keep their own weight.
            Assert.Equal(stage.PlainInk, stage.Ink(workspace.OrdersTab));
            Assert.Equal(stage.PlainInk, stage.Ink(workspace.StatisticsTab));
            Assert.Equal(FontWeight.SemiBold, workspace.OrdersTab.FontWeight);
            Assert.Equal(FontWeight.Normal, workspace.StatisticsTab.FontWeight);
            Assert.Equal(FontWeight.Normal, ((Panel)workspace.TicketLots.Parent!).Children.OfType<TextBlock>().First().FontWeight);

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
            Assert.Equal(FontWeight.SemiBold, workspace.StatisticsTab.FontWeight);
            Assert.Equal(FontWeight.Normal, workspace.OrdersTab.FontWeight);
            Assert.Equal(stage.PlainInk, stage.Ink(workspace.StatisticsTab));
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

            // A thing done is written as the chrome's plain words are, and heavier than guidance.
            Assert.Equal(stage.PlainInk, stage.Ink(stage.Drawn(stage.Note)));
            Assert.Equal(FontWeight.SemiBold, stage.Drawn(stage.Note).FontWeight);
            Assert.Equal("Orders (1)", workspace.OrdersTabCaption);
            Assert.Equal(new[] { "#1", "Buy", "0.10", "1.5437", "", "", "1.5435", "-2.00", "-2.0" }, stage.Open.RowCells(0));
            Assert.Equal("\u25B2", stage.Open.RowGlyph(0));

            // A loss is written in the colour of a fall, in money and in
            // pips and in the total; the order's other cells are plain,
            // and nothing is painted behind any of them.
            Assert.Equal(Loss, stage.CellInk(stage.Open, 0, 7));
            Assert.Equal(Loss, stage.CellInk(stage.Open, 0, 8));
            Assert.All(Enumerable.Range(0, 7), cell => Assert.Null(stage.CellInk(stage.Open, 0, cell)));
            Assert.True(stage.FillsNoCell(stage.Open), "a cell of the open orders is filled");
            Assert.Equal("Floating -2.00 USD", workspace.OpenTotalText);
            Assert.Equal(Loss, stage.TotalInk);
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
            Assert.Equal(Gain, stage.CellInk(stage.Open, 0, 7));
            Assert.Equal(Gain, stage.CellInk(stage.Open, 0, 8));
            Assert.Equal("Floating +58.00 USD", workspace.OpenTotalText);
            Assert.Equal(Gain, stage.TotalInk);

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

            // One order at a loss under one at a gain: each row's result
            // is in its own colour, and the total in its own.
            Assert.Equal(Loss, stage.CellInk(stage.Open, 0, 7));
            Assert.Equal(Gain, stage.CellInk(stage.Open, 1, 7));
            Assert.Equal(Gain, stage.TotalInk);

            // The two results are two figures, clear of each other and of the box.
            Border profit = stage.Open.CellBox(0, 7)!;
            Border pips = stage.Open.CellBox(0, 8)!;
            Assert.True(stage.Right(profit) + 4 <= stage.Left(pips), "the result's two figures run into one");
            Assert.True(stage.Right(pips) + 4 <= stage.Left(stage.Open.CloseBox(0)!), "the result runs into the box");

            // Buy is in the colour of a rise and Sell of a fall, as the chart draws them.
            Assert.Equal(Color.Parse(DirectionColours.Up.Solid), GlyphColour(workspace.BuyButton));
            Assert.Equal(Color.Parse(DirectionColours.Down.Solid), GlyphColour(workspace.SellButton));
            stage.Shot("two-open");

            // A part of the first order, by the lots typed into its row.
            stage.Type(stage.Open.CloseBox(1)!, "0.04");
            stage.Click(stage.Open.CloseButton(1)!);
            Assert.Equal("Order #1: closed 0.04 at 1.5495 for +23.20 USD, 0.06 still open.", stage.Note);
            Assert.Equal(new[] { "#1", "Buy", "0.06", "1.5437", "", "", "1.5495", "+34.80", "+58.0" }, stage.Open.RowCells(1));
            Assert.Equal("0.06", stage.Open.CloseBox(1)!.Text);
            Assert.Equal("Orders (2)", workspace.OrdersTabCaption);
            Assert.Equal("Statistics", workspace.StatisticsTabCaption);

            // The next key is the chart's here too: it does not press Close again.
            stage.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            stage.Window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            stage.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            stage.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            stage.Settle();
            Assert.Equal(2, stage.Session.Orders.OpenCount);
            Assert.Equal("0.06", stage.Open.RowCells(1)[2]);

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
            Assert.EndsWith(
                "closes the open orders at the last price and shows the whole history again, where the replay stood.",
                ToolTip.GetTip(workspace.ReplayStopButton) as string);
            float stoodAt = stage.Session.View.ViewPan;
            stage.Click(workspace.ReplayStopButton);
            Assert.Equal("Replay stopped: 1 open order closed at the last price.", stage.Note);
            Assert.Equal("Orders", workspace.OrdersTabCaption);
            Assert.Equal("Statistics (2)", workspace.StatisticsTabCaption);
            Assert.Equal("#2", stage.Closed.RowCells(0)[0]);
            Assert.Equal("replay stop", stage.Closed.RowCells(0)[5]);
            Assert.Equal("-4.00", stage.Closed.RowCells(0)[3]);
            Assert.All(new[] { 3, 4, 10 }, cell => Assert.Equal(Loss, stage.CellInk(stage.Closed, 0, cell)));
            Assert.All(new[] { 0, 1, 2, 5, 6, 7, 8, 9 }, cell => Assert.Null(stage.CellInk(stage.Closed, 0, cell)));
            Assert.All(new[] { 3, 4, 10 }, cell => Assert.Equal(Gain, stage.CellInk(stage.Closed, 1, cell)));
            Assert.True(stage.FillsNoCell(stage.Closed), "a cell of the closed orders is filled");
            Assert.Equal(
                "Net +54.00 USD · Trades 2 · Wins 1 · Losses 1 · Gross profit +58.00 · Gross loss -4.00",
                workspace.RunSummaryText);
            Assert.False(workspace.BuyButton.IsEnabled);
            Assert.Equal(string.Empty, workspace.BuyPriceText);
            stage.Shot("stopped");

            // The chart stays where the replay stood, on the whole
            // history: every act of the run is still marked in the plot,
            // the stop's own close with the rest.
            Assert.Equal(3300, stage.Session.Bars.Count);
            Assert.Equal(stoodAt, stage.Session.View.ViewPan);
            Assert.Equal(
                new[] { (true, true), (false, false), (false, false), (false, true), (true, false) },
                stage.Marks.Select(mark => (mark.Up, mark.Opening)));
            plot = stage.Session.View.PlotArea;
            Assert.All(stage.Marks, mark => Assert.All(mark.Outline, point => Assert.True(
                point.X >= plot.X && point.X <= plot.Right && point.Y >= plot.Y && point.Y <= plot.Bottom,
                "a mark of the run is not whole inside the plot")));
            stage.Click(workspace.OrdersTab);
            stage.Shot("stopped-orders");

            // The next replay is a new run from the last day, as the
            // first was: the chart has not been moved since the stop.
            stage.Click(workspace.ReplayPlayButton);
            Assert.Equal(2640, stage.Session.Bars.Count);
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

            // The whole history is never shifted: its bars run on
            // through what was the room.
            stage.Click(workspace.ReplayStopButton);
            Assert.Equal(0f, stage.Session.View.EndRoom);
            Assert.True(stage.Room < 0f, "the plot is empty right of the history's bars");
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
            Assert.Equal(FontWeight.SemiBold, stage.Drawn(stage.Note).FontWeight);
            stage.Shot("too-many-lots");

            // An emptied box is told the most this order can close.
            stage.Type(stage.Open.CloseBox(0)!, "");
            stage.Click(stage.Open.CloseButton(0)!);
            Assert.Equal("Not closed: enter the volume to close, from 0.01 to the order's 0.10 lots.", stage.Note);
            Assert.True(workspace.TradeNoteIsARefusal);

            // A word the parser takes for a number is none on a ticket.
            stage.Type(workspace.TicketStopLoss, "Infinity");
            stage.Click(workspace.SellButton);
            Assert.Equal("Not placed: the stop loss is not a number: Infinity.", stage.Note);

            // A level typed finer than a price is checked as the row would write it: at the ask, and so refused.
            stage.Type(workspace.TicketStopLoss, "1.54374");
            stage.Click(workspace.SellButton);
            Assert.Equal("Not placed: a sell's stop loss must be above the ask.", stage.Note);
            Assert.Equal(1, stage.Open.RowCount);
            stage.Shot("finer-than-a-price");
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

            // The note names both, and is read whole beside the captions.
            Assert.Equal("2 orders closed: #1 stop loss -62.00, #2 take profit +58.00 USD.", stage.Note);
            Assert.Equal(stage.Note, stage.Written(stage.Drawn(stage.Note)));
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
            Assert.Equal(Loss, stage.CellInk(stage.Closed, 1, 3));
            Assert.Equal(Gain, stage.CellInk(stage.Closed, 0, 3));
            Assert.Null(stage.CellInk(stage.Closed, 1, 0));
            Assert.True(stage.FillsNoCell(stage.Closed), "a cell of the closed orders is filled");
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
    public void The_orders_are_the_charted_symbols_own_and_a_symbol_with_no_history_has_no_price_to_trade_at()
    {
        OnThePlatform("other-symbol", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            stage.Click(workspace.BuyButton);
            Assert.Equal("Orders (1)", workspace.OrdersTabCaption);

            // A ticket made ready for the pound, and not placed.
            stage.Type(workspace.TicketLots, "0.33");
            stage.Type(workspace.TicketStopLoss, "1.5400");
            stage.Type(workspace.TicketTakeProfit, "1.5600");

            stage.ChooseSymbol(Symbol.USDJPY);

            // Its levels are prices of the pound and do not follow to
            // the yen; the lots are the trader's size and do.
            Assert.True(string.IsNullOrEmpty(workspace.TicketStopLoss.Text), "the pound's stop loss stands on the yen's ticket");
            Assert.True(string.IsNullOrEmpty(workspace.TicketTakeProfit.Text), "the pound's take profit stands on the yen's ticket");
            Assert.Equal("0.33", workspace.TicketLots.Text);
            Assert.Equal(Symbol.USDJPY, workspace.Editor.Session!.Symbol);
            Assert.Equal("No history is loaded for USDJPY: there is no price to trade at.", stage.Note);
            Assert.False(workspace.BuyButton.IsEnabled);
            Assert.False(workspace.SellButton.IsEnabled);
            Assert.Equal(string.Empty, workspace.BuyPriceText);
            Assert.Equal("Orders", workspace.OrdersTabCaption);
            Assert.Equal(0, stage.Open.RowCount);
            Assert.Equal(string.Empty, workspace.OpenTotalText);
            stage.Shot("no-history");

            // Back on the pound its replay waits, paused, with the order still open.
            stage.ChooseSymbol(Symbol.GBPUSD);
            Assert.True(string.IsNullOrEmpty(workspace.TicketStopLoss.Text));
            Assert.Equal("0.33", workspace.TicketLots.Text);
            Assert.Equal("Orders (1)", workspace.OrdersTabCaption);
            Assert.Equal("#1", stage.Open.RowCells(0)[0]);
            Assert.Equal("Order #1: bought 0.10 at 1.5437.", stage.Note);
            Assert.True(workspace.BuyButton.IsEnabled);
            Assert.Single(stage.Marks);
        });
    }

    [Theory]
    [InlineData(800, 600, 363)]
    [InlineData(1024, 640, 403)]
    [InlineData(1280, 760, 523)]
    [InlineData(1920, 1040, 803)]
    [InlineData(2540, 1000, 763)]
    public void The_ticket_and_the_newest_order_are_whole_and_reachable_in_every_window(int width, int height, int chart)
    {
        OnThePlatform($"size-{width}x{height}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            double chartHeight = workspace.Chart.Bounds.Height;
            stage.Click(workspace.ReplayPlayButton);
            stage.Type(workspace.TicketStopLoss, "1.5400");
            stage.Type(workspace.TicketTakeProfit, "1.5500");
            stage.Click(workspace.BuyButton);
            Assert.Equal(chartHeight, workspace.Chart.Bounds.Height);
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

            // The chart keeps the height it opened with, whatever the tabs hold.
            Assert.Equal(chartHeight, workspace.Chart.Bounds.Height);
            Assert.True(chartHeight >= chart, $"the chart is {chartHeight} high in a {width}x{height} window");
            Assert.Equal(154, stage.Bottom((Control)workspace.StatisticsTab.Parent!) - stage.Top(workspace.TabsHandle), 0);

            // Nobody has dragged the handle: three rows, and it can be
            // dragged where the chart has a row's height to give.
            Assert.Equal(3, workspace.OrderRowsShown);
            Assert.Equal(chartHeight >= OrderRowsSplit.LeastChartHeight + ReadingPanel.RowStep, workspace.TabsHandle.CanMove);

            // No row is cut by the tabs' edge, no header and no figure is cut short, and nothing scrolls sideways.
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));
            Assert.False(stage.ScrollsSideways(stage.Open));
            Assert.All(Enumerable.Range(0, 3).SelectMany(row => stage.HeadersAndCells(stage.Open, row)), text => Assert.Equal(text.Held, text.Drawn));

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
            Assert.Equal(chartHeight, workspace.Chart.Bounds.Height);

            // The closed orders are whole from the restored window's width
            // up; the smallest window scrolls them sideways.
            Assert.Equal(width < 1024, stage.ScrollsSideways(stage.Closed));
            stage.Shot("statistics");

            stage.Click(workspace.OrdersTab);
            Assert.True(stage.Open.IsEffectivelyVisible);
        }, width, height);
    }

    [Fact]
    public void More_orders_than_the_tab_shows_scroll_under_headers_that_stay_a_whole_row_to_a_turn_of_the_wheel()
    {
        OnThePlatform("five-open", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            for (int order = 0; order < 5; order++)
            {
                stage.Click(workspace.BuyButton);
            }

            ScrollViewer rows = stage.Rows(stage.Open);
            Assert.True(rows.Extent.Height > rows.Viewport.Height, "five orders are all in sight where three are due");
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));
            Assert.Equal("#5", stage.Open.RowCells(0)[0]);

            // The scroll bar takes its width and the rows still fit beside it.
            ScrollBar bar = rows.GetVisualDescendants().OfType<ScrollBar>()
                .Single(found => found.Orientation == Orientation.Vertical && found.IsEffectivelyVisible);
            Assert.False(stage.ScrollsSideways(stage.Open));
            Assert.True(stage.Right(stage.Open.CloseButton(0)!) <= stage.Left(bar), "the newest order's Close is under the scroll bar");
            stage.Shot("five-open");

            double headers = stage.Bottom(stage.Open.HeaderText(0)!);
            Point overTheRows = stage.Centre(stage.Open.CellBox(1, 3)!);
            stage.Window.MouseWheel(overTheRows, new Vector(0, -1));
            stage.Settle();

            // One turn, one row: the newest has gone up under the headers, and no row is cut.
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));
            Assert.Equal(headers, stage.Bottom(stage.Open.HeaderText(0)!));
            Assert.True(stage.Bottom(stage.Open.CloseButton(0)!) <= headers + 1, "the newest order is still in sight after a turn");
            Assert.True(stage.Bottom(stage.Open.CloseButton(1)!) > headers + 1, "a turn moved more than one row");
            stage.Shot("scrolled");

            stage.Window.MouseWheel(overTheRows, new Vector(0, -1));
            stage.Window.MouseWheel(overTheRows, new Vector(0, -1));
            stage.Settle();
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));

            // The oldest order, scrolled to, is closed from its row.
            stage.Click(stage.Open.CloseButton(4)!);
            Assert.StartsWith("Order #1 closed at 1.5435", stage.Note);
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));

            stage.Window.MouseWheel(overTheRows, new Vector(0, 1));
            stage.Settle();
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));
            Assert.True(stage.IsOnTheWindow(stage.Open.CloseButton(0)!), "a turn back does not bring the newest order back");

            // The widest an open order can read, which this history cannot reach.
            stage.Open.SetRows(new List<PanelRow>
            {
                new(new List<string> { "#999", "Sell", "100.00", "1.5437", "1.5400", "1.5500", "1.5435", "+999,999.99", "+999.9" }, 0, false)
                {
                    Key = 999,
                },
            });
            stage.Settle();
            Assert.All(stage.HeadersAndCells(stage.Open, 0), text => Assert.Equal(text.Held, text.Drawn));
            Assert.False(stage.ScrollsSideways(stage.Open));

            // Its box holds all hundred lots to be read.
            Assert.Equal("100.00", stage.Open.CloseBox(0)!.Text);
            Assert.True(stage.ShowsItsTextWhole(stage.Open.CloseBox(0)!), "a hundred lots are cut short in the row's box");
            stage.Shot("widest-row");

            // The closed orders are wider than this window: they scroll
            // sideways, and the rows over that bar are whole ones.
            stage.Click(workspace.ReplayStopButton);
            stage.Click(workspace.StatisticsTab);
            Assert.Equal("Statistics (5)", workspace.StatisticsTabCaption);
            Assert.True(stage.ScrollsSideways(stage.Closed), "the closed orders fit the smallest window");
            Assert.Equal((2, 0), stage.RowsShown(stage.Closed));
            stage.Shot("statistics");
        }, 800, 600);
    }

    [Fact]
    public void Lots_typed_into_a_rows_box_outlive_a_tick_and_close_that_part()
    {
        OnThePlatform("typed-lots", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            stage.Click(workspace.BuyButton);

            stage.Type(stage.Open.CloseBox(0)!, "0.04");
            Assert.Equal(1, stage.Pulse());
            Assert.Equal("+58.00", stage.Open.RowCells(0)[7]);
            Assert.Equal("0.04", stage.Open.CloseBox(0)!.Text);

            stage.Click(stage.Open.CloseButton(0)!);
            Assert.Equal("Order #1: closed 0.04 at 1.5495 for +23.20 USD, 0.06 still open.", stage.Note);
            Assert.Equal("0.06", stage.Open.CloseBox(0)!.Text);
        });
    }

    [Fact]
    public void A_result_is_drawn_in_its_signs_colour_tick_by_tick_and_one_of_nought_in_the_chromes_own()
    {
        OnThePlatform("toned", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            Assert.Equal(1, stage.Pulse());
            stage.Click(workspace.BuyButton);

            // Bought at the ask, 1.5497, two pips over the bid; fourteen
            // ticks on the bid stands there, and later it is over it.
            var seen = new HashSet<FigureTone>();
            for (int tick = 0; tick <= 120 && seen.Count < 3; tick++)
            {
                if (tick > 0)
                {
                    Assert.Equal(1, stage.Pulse());
                }

                string money = stage.Open.RowCells(0)[7];
                FigureTone tone = money[0] == '+' ? FigureTone.Gain : money[0] == '-' ? FigureTone.Loss : FigureTone.Plain;
                Color? ink = tone == FigureTone.Gain ? Gain : tone == FigureTone.Loss ? Loss : null;
                if (seen.Add(tone))
                {
                    stage.Shot(tone.ToString().ToLowerInvariant());
                }

                Assert.Equal(ink, stage.CellInk(stage.Open, 0, 7));
                Assert.Equal(ink, stage.CellInk(stage.Open, 0, 8));
                Assert.Equal(ink, stage.TotalInk);

                // A plain figure is written as the order's other cells are.
                var profit = (TextBlock)stage.Open.CellBox(0, 7)!.Child!;
                Assert.Equal(ink ?? stage.Ink((TextBlock)stage.Open.CellBox(0, 0)!.Child!), stage.Ink(profit));
                Assert.Equal("Floating " + money + " USD", workspace.OpenTotalText);

                // What the window draws, and not only what the cell was told.
                foreach (Control drawn in new Control[] { stage.Open.CellBox(0, 7)!, stage.Drawn(workspace.OpenTotalText) })
                {
                    int red = stage.Inked(drawn, Loss);
                    int green = stage.Inked(drawn, Gain);
                    Assert.True(tone == FigureTone.Loss ? red > 0 : red == 0, $"{money}: {red} pixels in a loss's colour");
                    Assert.True(tone == FigureTone.Gain ? green > 0 : green == 0, $"{money}: {green} pixels in a gain's colour");
                }
            }

            Assert.Equal(new[] { FigureTone.Plain, FigureTone.Gain, FigureTone.Loss }, seen.OrderBy(tone => tone));
            Assert.True(stage.FillsNoCell(stage.Open));
        });
    }

    [Fact]
    public void The_closed_orders_fit_the_restored_window_beside_a_scroll_bar_with_the_widest_figures_of_a_run()
    {
        OnThePlatform("closed-wide", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            stage.Type(workspace.TicketLots, "100");
            for (int order = 0; order < 5; order++)
            {
                stage.Click(workspace.SellButton);
            }

            Assert.Equal(1, stage.Pulse());
            Assert.All(stage.HeadersAndCells(stage.Open, 0), text => Assert.Equal(text.Held, text.Drawn));
            Assert.Equal("100.00", stage.Open.CloseBox(0)!.Text);
            Assert.True(stage.ShowsItsTextWhole(stage.Open.CloseBox(0)!), "a hundred lots are cut short in the row's box");
            stage.Shot("hundred-lots-open");
            stage.Click(workspace.ReplayStopButton);
            stage.Click(workspace.StatisticsTab);

            Assert.Equal("Statistics (5)", workspace.StatisticsTabCaption);
            Assert.Equal(
                new[]
                {
                    "#5", "Sell", "100.00", "-62,000.00", "-62.0", "replay stop", "30/12/2010 23:59", "1.5435",
                    "31/12/2010 10:00", "1.5497", "-620",
                },
                stage.Closed.RowCells(0));
            stage.Shot("statistics");

            // More rows than the tab shows, so the scroll bar is there,
            // and the table is still no wider than the window.
            ScrollViewer rows = stage.Rows(stage.Closed);
            Assert.True(rows.Extent.Height > rows.Viewport.Height, "five closed orders are all in sight");
            Assert.False(stage.ScrollsSideways(stage.Closed), "the closed orders scroll sideways in the restored window");
            Assert.Equal((3, 0), stage.RowsShown(stage.Closed));
            Assert.All(stage.HeadersAndCells(stage.Closed, 0), text => Assert.Equal(text.Held, text.Drawn));

            // The widest a run can reach, which this history cannot: a
            // gain short of a million, a thousand pips, the thousandth order.
            stage.Closed.SetRows(new List<PanelRow>
            {
                new(
                    new List<string>
                    {
                        "#999", "Sell", "100.00", "+999,999.99", "+999.9", "replay stop", "30/12/2010 23:59", "1.5435",
                        "31/12/2010 10:00", "1.5497", "+9999",
                    },
                    0,
                    false) { Key = 999 },
            });
            stage.Settle();
            Assert.All(stage.HeadersAndCells(stage.Closed, 0), text => Assert.Equal(text.Held, text.Drawn));
            Assert.False(stage.ScrollsSideways(stage.Closed));

            // The source's own words for the last column are a pointer away.
            Assert.Equal("Points", stage.Closed.Headers[10]);
            Assert.StartsWith("Profit/Loss (Point)", ToolTip.GetTip((Control)stage.Closed.HeaderText(10)!.Parent!) as string);
        }, 1024, 640);
    }

    [Fact]
    public void A_drag_on_the_handle_over_the_tabs_shows_more_whole_orders_and_stops_at_three_and_at_the_charts_least()
    {
        OnThePlatform("handle", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            TabsHandle handle = workspace.TabsHandle;
            double row = ReadingPanel.RowStep;
            stage.Click(workspace.ReplayPlayButton);
            for (int order = 0; order < 9; order++)
            {
                stage.Click(workspace.BuyButton);
            }

            // The handle lies between the chart and the tabs from edge
            // to edge, and with three rows shown the chart is as high as
            // it was before there was a handle.
            Assert.Equal(TabsHandle.BarHeight, handle.Bounds.Height);
            Assert.True(handle.Bounds.Height >= 6, "the handle is too thin to take hold of");
            Assert.Equal(stage.Window.ClientSize.Width, handle.Bounds.Width);
            Assert.Equal(stage.Bottom(workspace.Chart), stage.Top(handle));
            Assert.Equal(stage.Bottom(handle), stage.Top(workspace.OrdersTab));
            double chart = workspace.Chart.Bounds.Height;
            Assert.Equal(523, chart);
            Assert.Equal(3, workspace.OrderRowsShown);
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));

            // Its grip is a short row of dots at its middle, in the
            // chrome's muted grey on the grey of the panes' bars.
            stage.Move(stage.Centre(workspace.Chart));
            Assert.False(handle.IsHot);
            Assert.Equal(Color.Parse(PaneSplitters.Fill), Stage.Colour(handle.Fill));
            Assert.Equal(stage.MutedInk, Stage.Colour(handle.GripInk));
            List<PixelPoint> dots = stage.InkedPixels(handle, stage.MutedInk);
            Assert.Equal(TabsHandle.Dots * 9, dots.Count);
            double middle = stage.Left(handle) + handle.Bounds.Width / 2;
            Assert.Equal(middle, (dots.Min(dot => dot.X) + dots.Max(dot => dot.X) + 1) / 2d, 0);
            Assert.InRange(dots.Max(dot => dot.X) - dots.Min(dot => dot.X), 40, 80);
            Assert.True(stage.Inked(handle, Color.Parse(PaneSplitters.Fill)) > handle.Bounds.Width * 3, "the bar is not the panes' grey");
            stage.Shot("handle");

            // Under the pointer it lights, and the pointer says which way it goes.
            Point grip = stage.Centre(handle);
            stage.Move(grip);
            Assert.True(handle.CanMove);
            Assert.True(handle.IsHot);
            Assert.Equal(StandardCursorType.SizeNorthSouth.ToString(), handle.Cursor?.ToString());
            Assert.NotEqual(Color.Parse(PaneSplitters.Fill), Stage.Colour(handle.Fill));
            Assert.NotEqual(stage.MutedInk, Stage.Colour(handle.GripInk));
            Assert.True(stage.Inked(handle, Stage.Colour(handle.Fill)) > handle.Bounds.Width * 3, "the bar does not light under the pointer");
            Assert.Equal(TabsHandle.Dots * 9, stage.Inked(handle, Stage.Colour(handle.GripInk)));
            Assert.StartsWith("Drag to show more orders", ToolTip.GetTip(handle) as string);
            stage.Shot("handle-lit");

            // It is taken hold of anywhere on its height, and nowhere off it.
            stage.Move(new Point(grip.X, stage.Top(handle) + 0.5));
            Assert.True(handle.IsHot, "the handle's top row does not take the pointer");
            stage.Move(new Point(grip.X, stage.Bottom(handle) - 0.5));
            Assert.True(handle.IsHot, "the handle's bottom row does not take the pointer");
            stage.Move(new Point(grip.X, stage.Top(handle) - 1));
            Assert.False(handle.IsHot);
            stage.Move(new Point(grip.X, stage.Bottom(handle) + 1));
            Assert.False(handle.IsHot);
            stage.Move(grip);

            // A press and a pull of less than half a row moves nothing;
            // half a row on, one more order is shown, before the button
            // is let go, and the bar stays lit off the pointer.
            stage.Window.MouseDown(grip, MouseButton.Left);
            stage.Move(new Point(grip.X, grip.Y - (row / 2 - 1)));
            Assert.Equal(3, workspace.OrderRowsShown);
            stage.Move(new Point(grip.X + 300, grip.Y - row / 2));
            Assert.Equal(4, workspace.OrderRowsShown);
            Assert.Equal((4, 0), stage.RowsShown(stage.Open));
            Assert.True(handle.IsHot);

            // The bar has gone up under the pointer, and a pixel more of
            // the pull is still the one row.
            Assert.Equal(grip.Y - row, stage.Centre(handle).Y);
            stage.Move(new Point(grip.X + 300, grip.Y - row / 2 - 1));
            Assert.Equal(4, workspace.OrderRowsShown);
            stage.Window.MouseUp(new Point(grip.X + 300, grip.Y - row / 2 - 1), MouseButton.Left);
            stage.Settle();
            Assert.Equal(chart - row, workspace.Chart.Bounds.Height);
            Assert.Equal(grip.Y - row, stage.Centre(handle).Y);

            // Two rows more.
            stage.Drag(stage.Centre(handle), new Point(grip.X, stage.Centre(handle).Y - 2 * row));
            Assert.Equal(6, workspace.OrderRowsShown);
            Assert.Equal((6, 0), stage.RowsShown(stage.Open));
            Assert.Equal(chart - 3 * row, workspace.Chart.Bounds.Height);

            // Pulled to the top of the window it stops where the chart
            // is at its least, with whole rows and the chart above them.
            stage.Drag(stage.Centre(handle), new Point(grip.X, 40));
            Assert.Equal(7, workspace.OrderRowsShown);
            Assert.Equal((7, 0), stage.RowsShown(stage.Open));
            Assert.Equal(chart - 4 * row, workspace.Chart.Bounds.Height);
            Assert.True(workspace.Chart.Bounds.Height >= OrderRowsSplit.LeastChartHeight);
            Assert.True(workspace.Chart.Bounds.Height - row < OrderRowsSplit.LeastChartHeight, "there was room for one more row");
            Assert.True(stage.IsOnTheWindow(stage.Open.CloseButton(6)!));
            Assert.Equal("Orders (9)", workspace.OrdersTabCaption);
            stage.Shot("dragged-up");

            // The other tab is as high.
            double dragged = workspace.Chart.Bounds.Height;
            stage.Click(workspace.StatisticsTab);
            Assert.Equal(dragged, workspace.Chart.Bounds.Height);
            stage.Click(workspace.OrdersTab);
            Assert.Equal(dragged, workspace.Chart.Bounds.Height);

            // Pulled to the bottom it stops at three rows.
            stage.Drag(stage.Centre(handle), new Point(grip.X, stage.Window.ClientSize.Height - 2));
            Assert.Equal(3, workspace.OrderRowsShown);
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));
            Assert.Equal(chart, workspace.Chart.Bounds.Height);
            Assert.Equal(grip.Y, stage.Centre(handle).Y);

            // A double-click hands the three rows back from wherever it stands.
            stage.Drag(stage.Centre(handle), new Point(grip.X, grip.Y - 2 * row));
            Assert.Equal(5, workspace.OrderRowsShown);
            Point there = stage.Centre(handle);
            stage.Window.MouseMove(there);
            stage.Window.MouseDown(there, MouseButton.Left);
            stage.Window.MouseUp(there, MouseButton.Left);
            stage.Window.MouseDown(there, MouseButton.Left);
            stage.Window.MouseUp(there, MouseButton.Left);
            stage.Settle();
            Assert.Equal(3, workspace.OrderRowsShown);
            Assert.Equal(chart, workspace.Chart.Bounds.Height);
        });
    }

    [Fact]
    public void The_rows_dragged_to_outlive_a_window_made_too_small_for_them_and_a_window_with_no_room_says_so()
    {
        OnThePlatform("handle-resize", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            TabsHandle handle = workspace.TabsHandle;
            double row = ReadingPanel.RowStep;
            stage.Click(workspace.ReplayPlayButton);
            for (int order = 0; order < 9; order++)
            {
                stage.Click(workspace.BuyButton);
            }

            stage.Drag(stage.Centre(handle), new Point(600, 40));
            Assert.Equal(7, workspace.OrderRowsShown);
            Assert.Equal(523 - 4 * row, workspace.Chart.Bounds.Height);

            // The restored window's height: the chart is at its least
            // with three rows, so three are shown and the handle has
            // nowhere to go, and says so.
            stage.Resize(1280, 640);
            Assert.Equal(3, workspace.OrderRowsShown);
            Assert.Equal((3, 0), stage.RowsShown(stage.Open));
            Assert.Equal(OrderRowsSplit.LeastChartHeight, workspace.Chart.Bounds.Height);
            Assert.False(handle.CanMove);
            stage.Move(stage.Centre(handle));
            Assert.False(handle.IsHot);
            Assert.Null(handle.Cursor);
            Assert.StartsWith("No room to show more orders", ToolTip.GetTip(handle) as string);
            stage.Drag(stage.Centre(handle), new Point(600, 40));
            Assert.Equal(3, workspace.OrderRowsShown);
            Assert.Equal(OrderRowsSplit.LeastChartHeight, workspace.Chart.Bounds.Height);
            stage.Shot("no-room");

            // A little taller: as many of the seven as there is room for.
            stage.Resize(1280, 700);
            Assert.Equal(5, workspace.OrderRowsShown);
            Assert.Equal((5, 0), stage.RowsShown(stage.Open));
            Assert.Equal(463 - 2 * row, workspace.Chart.Bounds.Height);
            Assert.True(handle.CanMove);

            // As tall as it was: the seven are back.
            stage.Resize(1280, 760);
            Assert.Equal(7, workspace.OrderRowsShown);
            Assert.Equal((7, 0), stage.RowsShown(stage.Open));
            Assert.Equal(523 - 4 * row, workspace.Chart.Bounds.Height);

            // Taller and wider than it ever was: still the seven dragged
            // to, and the chart takes the rest.
            stage.Resize(1600, 1000);
            Assert.Equal(7, workspace.OrderRowsShown);
            Assert.Equal((7, 0), stage.RowsShown(stage.Open));
            Assert.Equal(763 - 4 * row, workspace.Chart.Bounds.Height);

            // The drag ended when the button was let go: a pointer that
            // comes to the bar again moves nothing.
            stage.Move(stage.Centre(handle));
            Assert.True(handle.IsHot);
            Assert.Equal(7, workspace.OrderRowsShown);
            stage.Shot("taller");

            // A stop, another symbol and the first one again leave the rows as dragged.
            stage.Click(workspace.ReplayStopButton);
            stage.ChooseSymbol(Symbol.USDJPY);
            stage.ChooseSymbol(Symbol.GBPUSD);
            Assert.Equal(7, workspace.OrderRowsShown);
        });
    }

    [Theory]
    [InlineData(800, 600, 3)]
    [InlineData(1024, 640, 3)]
    [InlineData(1280, 760, 7)]
    [InlineData(1920, 1040, 18)]
    [InlineData(2540, 1000, 16)]
    public void The_handle_pulled_to_the_top_gives_the_rows_each_window_has_room_for(int width, int height, int most)
    {
        OnThePlatform($"most-{width}x{height}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            TabsHandle handle = workspace.TabsHandle;
            double chart = workspace.Chart.Bounds.Height;
            stage.Click(workspace.ReplayPlayButton);
            for (int order = 0; order < most + 1; order++)
            {
                stage.Click(workspace.BuyButton);
            }

            stage.Drag(stage.Centre(handle), new Point(stage.Centre(handle).X, 30));

            Assert.Equal(most, workspace.OrderRowsShown);
            Assert.Equal((most, 0), stage.RowsShown(stage.Open));
            Assert.Equal(chart - (most - 3) * ReadingPanel.RowStep, workspace.Chart.Bounds.Height);
            Assert.True(most == 3 || workspace.Chart.Bounds.Height >= OrderRowsSplit.LeastChartHeight);
            Assert.True(stage.IsOnTheWindow(stage.Open.CloseButton(most - 1)!), "the last row shown is not whole on the window");
            Assert.Equal(0, stage.Left(stage.RowsBar(stage.Open)!) - stage.Right(stage.Open.CloseButton(0)!), 0);
            stage.Shot("dragged-up");
        }, width, height);
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 760)]
    [InlineData(2540, 1000)]
    public void The_rows_scroll_bar_stands_beside_the_last_column_in_a_window_of_any_width(int width, int height)
    {
        OnThePlatform($"scroll-bar-{width}x{height}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayPlayButton);
            Assert.Null(stage.RowsBar(stage.Open));
            for (int order = 0; order < 5; order++)
            {
                stage.Click(workspace.BuyButton);
            }

            // Against the Close buttons, and not at the window's far edge.
            ScrollBar bar = stage.RowsBar(stage.Open)!;
            Assert.Equal(0, stage.Left(bar) - stage.Right(stage.Open.CloseButton(0)!), 0);
            Assert.True(stage.IsOnTheWindow(bar));
            Assert.False(stage.ScrollsSideways(stage.Open));
            stage.Shot("five-open");

            // The closed orders have no button: their bar is against the last column.
            stage.Click(workspace.ReplayStopButton);
            stage.Click(workspace.StatisticsTab);
            ScrollBar closed = stage.RowsBar(stage.Closed)!;
            Border last = stage.Closed.CellBox(0, stage.Closed.Headers.Count - 1)!;
            double halfGap = (stage.Left(stage.Closed.CellBox(0, 1)!) - stage.Right(stage.Closed.CellBox(0, 0)!)) / 2;
            Assert.Equal(halfGap, stage.Left(closed) - stage.Right(last), 0);
            Assert.Equal(width >= 1024, stage.IsOnTheWindow(closed));
            stage.Shot("five-closed");
        }, width, height);
    }

    private static Color GlyphColour(Button ticketButton)
    {
        var face = (StackPanel)ticketButton.Content!;
        return ((ISolidColorBrush)((TextBlock)face.Children[0]).Foreground!).Color;
    }
}
