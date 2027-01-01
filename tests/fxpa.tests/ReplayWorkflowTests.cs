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
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The replay as a trader works it: every step is a click on a real
/// button, a row of a drop-down or an item of the menu, or a key
/// delivered to the shown window, on the bundled history. What is read
/// back is what the trader would see: the button's face, the status
/// bar, the watchlist's prices and the bars on the chart. The clock is
/// the one thing stood in for - a pulse is sent by hand, so that a step
/// of the replay is the same on every run - and one fact lets the real
/// timer send it.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class ReplayWorkflowTests
{
    private const int LastDayStart = DrawingFixture.BundledLastDayStart;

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

        public SessionReplay Replay => Session.Replay;

        /// <summary>The watchlist's row for the charted symbol, as the trader reads it.</summary>
        public IReadOnlyList<string> Price
        {
            get
            {
                WatchlistPanel list = Workspace.Watchlist;
                for (int row = 0; row < list.RowCount; row++)
                {
                    if (list.RowCells(row)[0] == Session.Symbol.ToString())
                    {
                        return list.RowCells(row);
                    }
                }

                return Array.Empty<string>();
            }
        }

        /// <summary>Which way the charted symbol's row says its bid last moved.</summary>
        public int Move
        {
            get
            {
                WatchlistPanel list = Workspace.Watchlist;
                for (int row = 0; row < list.RowCount; row++)
                {
                    if (list.RowCells(row)[0] == Session.Symbol.ToString())
                    {
                        return list.RowMove(row);
                    }
                }

                return 0;
            }
        }

        public string PlayTip => ToolTip.GetTip(Workspace.ReplayPlayButton) as string ?? string.Empty;

        /// <summary>The price pane's title as the chart last painted it.</summary>
        public string PriceTitle => Workspace.Chart.Surface!.Panes[0].Title!.Text;

        /// <summary>How many pixels across a bar is drawn.</summary>
        public float BarWidth => Session.View.ViewZoom * Session.View.Pitch;

        /// <summary>
        /// A sentence of the status bar as it is drawn: whole, or cut
        /// short and ending in an ellipsis.
        /// </summary>
        public string Drawn(string sentence)
        {
            TextBlock cell = Workspace.GetVisualDescendants().OfType<TextBlock>()
                .Single(block => block.Text == sentence && block.IsEffectivelyVisible);
            return string.Concat(cell.TextLayout.TextLines
                .SelectMany(line => line.TextRuns)
                .Select(run => run.Text.ToString()));
        }

        /// <summary>Whether the newest bar's high and low lie inside the prices the plot shows.</summary>
        public bool NewestBarIsWhole
        {
            get
            {
                Fxpa.Core.Charting.RectF window = Session.View.DrawingSpaceWindow();
                Bar newest = Session.Bars[Session.Bars.Count - 1];
                return newest.High <= window.Top + 0.00002f && newest.Low >= window.Y - 0.00002f;
            }
        }

        public Point InPlot(double across, double down)
        {
            Point origin = Workspace.Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            Fxpa.Core.Charting.PixelRect plot = Session.View.PlotArea;
            return new Point(
                Math.Round(origin.X + plot.X + plot.Width * across),
                Math.Round(origin.Y + plot.Y + plot.Height * down));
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

        public void Key(PhysicalKey key)
        {
            Window.KeyPressQwerty(key, RawInputModifiers.None);
            Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Settle();
        }

        /// <summary>The clock's pulse, sent by hand, and the frame it leaves.</summary>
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

        public void ChooseSpeed(int barsPerSecond)
        {
            ComboBox chooser = Workspace.ReplaySpeedChooser;
            Click(chooser);
            Assert.True(chooser.IsDropDownOpen, "the speed drop-down did not open");
            Control? row = chooser.ContainerFromIndex(SessionReplay.Speeds.ToList().IndexOf(barsPerSecond));
            Assert.NotNull(row);
            Click(row!);
        }

        public void ChoosePeriod(Interval period)
        {
            ComboBox chooser = Workspace.PeriodChooser;
            Click(chooser);
            Assert.True(chooser.IsDropDownOpen, "the period drop-down did not open");
            Control? row = chooser.ContainerFromIndex(new List<Interval>(WorkspaceEditor.Periods).IndexOf(period));
            Assert.NotNull(row);
            Click(row!);
            Assert.Equal(period, Session.Period);
        }

        /// <summary>
        /// Walks the menu bar by clicks, down to the last item named. A
        /// walk goes no deeper than a submenu's own items: the menu's
        /// delayed checks run here only when the next input arrives, and
        /// a submenu inside a submenu would not outlast a slow host.
        /// </summary>
        public MenuItem ChooseFromMenu(params string[] path)
        {
            Assert.True(path.Length <= 3, "a walk goes no deeper than a submenu's own items");
            ItemsControl parent = Workspace.MenuBar;
            MenuItem? item = null;
            foreach (string header in path)
            {
                item = parent.Items.OfType<MenuItem>()
                    .FirstOrDefault(entry => (entry.Header as string)?.Replace("_", string.Empty) == header);
                Assert.True(item is not null, $"the menu has no item '{header}'");
                Assert.True(item!.IsEffectivelyEnabled, $"'{header}' is not live");
                Click(item);
                parent = item;
            }

            return item!;
        }

        /// <summary>
        /// Runs the pending layout and the platform's own render pass, so
        /// the view carries the chart as it now stands.
        /// </summary>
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

    private static void OnThePlatform(
        string shots, Action<Stage> work, int width = 1280, int height = 760, bool ownClock = false)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl();
            if (!ownClock)
            {
                // Delivered input runs a timer that has fallen due, so on
                // a slow host the window's clock would add pulses of its
                // own to the ones a fact sends and counts.
                workspace.ReplayPulsePeriod = TimeSpan.FromDays(1);
            }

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
    public void Before_any_replay_the_watchlist_prices_the_charted_symbol_and_nothing_plays()
    {
        OnThePlatform("idle", stage =>
        {
            Assert.Equal(new[] { "GBPUSD", "1.5592", "1.5594", "" }, stage.Price);
            Assert.Equal(string.Empty, stage.Workspace.ReplayStatusText);
            Assert.StartsWith("Play", stage.PlayTip);
            Assert.True(stage.Workspace.ReplayPlayButton.IsEnabled);
            Assert.True(stage.Workspace.ReplayStepButton.IsEnabled);
            Assert.False(stage.Workspace.ReplayStopButton.IsEnabled);
            Assert.False(stage.Workspace.ReplayTimerRunning);
            Assert.Equal(1, stage.Workspace.ReplaySpeedChooser.SelectedItem);

            // A symbol with no history has no price, and the list says why.
            WatchlistPanel list = stage.Workspace.Watchlist;
            Assert.Equal(new[] { "USDJPY", "", "", "" }, Enumerable.Range(0, list.RowCount)
                .Select(list.RowCells).Single(cells => cells[0] == "USDJPY"));
            Assert.Equal("No live feed: prices are from history.", list.EmptyReason);
            Assert.StartsWith("No history loaded", ToolTip.GetTip(list.RowOf("USDJPY")!) as string);
            Assert.Equal("Double-click to chart GBPUSD", ToolTip.GetTip(list.RowOf("GBPUSD")!) as string);

            // The replay's controls stand in the tool row with the rest.
            var row = Assert.IsAssignableFrom<Panel>(stage.Workspace.ReplayPlayButton.Parent);
            Assert.Same(row, stage.Workspace.CursorButton.Parent);
            Assert.Same(row, stage.Workspace.ReplayStepButton.Parent);
            Assert.Same(row, stage.Workspace.ReplayStopButton.Parent);
            Assert.Same(row, stage.Workspace.ReplaySpeedChooser.Parent);
        });
    }

    [Fact]
    public void A_click_on_play_starts_the_last_day_and_every_pulse_moves_the_chart_and_the_price()
    {
        OnThePlatform("play", stage =>
        {
            List<Bar> history = DrawingFixture.BundledBars();

            stage.Click(stage.Workspace.ReplayPlayButton);

            Assert.True(stage.Replay.IsPlaying);
            Assert.True(stage.Workspace.ReplayTimerRunning);
            Assert.StartsWith("Pause", stage.PlayTip);
            Assert.True(stage.Workspace.ReplayStopButton.IsEnabled);
            Assert.Equal("Replay playing · 30/12/2010 23:59 · bar 2,640 of 3,300", stage.Workspace.ReplayStatusText);
            Assert.Equal("GBPUSD · M1 · 2,640 bars", stage.Workspace.SummaryText);
            Assert.Equal(LastDayStart, stage.Session.Bars.Count);
            Assert.True(stage.Session.View.EndsAtTheLimit, "the view does not end at the newest bar played");

            // The bars were a pixel wide, and are now wide enough to watch.
            Assert.Equal(1f, stage.Session.View.ViewZoom, 3);
            stage.Shot("started");

            // The last day opens 60 pips above the close before it, at
            // 1.5495, which is the bar's low as well; it touches 1.5496
            // and closes back at 1.5495: four pulses at one bar a second.
            Bar next = history[LastDayStart];
            Assert.Equal("GBPUSD · M1  30/12/2010 23:59  O 1.5433  H 1.5435  L 1.5433  C 1.5435", stage.PriceTitle);
            var bids = new List<string>();
            var moves = new List<int>();
            var titles = new List<string>();
            for (int tick = 0; tick < 4; tick++)
            {
                Assert.Equal(1, stage.Pulse());
                bids.Add(stage.Price[1]);
                moves.Add(stage.Move);
                titles.Add(stage.PriceTitle);
                Assert.True(stage.Session.View.EndsAtTheLimit, $"the view fell behind at tick {tick + 1}");
            }

            Assert.Equal(next, stage.Session.Bars[LastDayStart]);
            Assert.Equal(new[] { "1.5495", "1.5495", "1.5496", "1.5495" }, bids);
            Assert.Equal(new[] { 1, 1, 1, -1 }, moves);
            Assert.Equal("1.5497", stage.Price[2]);
            Assert.Equal("GBPUSD · M1 · 2,641 bars", stage.Workspace.SummaryText);
            Assert.Contains("31/12/2010 10:00 · bar 2,641 of 3,300", stage.Workspace.ReplayStatusText);

            // The pane's title reads the bar being formed, tick by tick:
            // its high is made by the third tick and its close moves
            // with every one.
            Assert.Equal(
                new[]
                {
                    "GBPUSD · M1  31/12/2010 10:00  O 1.5495  H 1.5495  L 1.5495  C 1.5495",
                    "GBPUSD · M1  31/12/2010 10:00  O 1.5495  H 1.5495  L 1.5495  C 1.5495",
                    "GBPUSD · M1  31/12/2010 10:00  O 1.5495  H 1.5496  L 1.5495  C 1.5496",
                    "GBPUSD · M1  31/12/2010 10:00  O 1.5495  H 1.5496  L 1.5495  C 1.5495",
                },
                titles);
            stage.Shot("one-bar-played");
        });
    }

    [Fact]
    public void A_second_click_pauses_and_a_step_plays_one_bar_by_the_button_and_by_its_key()
    {
        OnThePlatform("pause-step", stage =>
        {
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Pulse();
            stage.Click(stage.Workspace.ReplayPlayButton);

            Assert.False(stage.Replay.IsPlaying);
            Assert.True(stage.Replay.IsActive);
            Assert.False(stage.Workspace.ReplayTimerRunning);
            Assert.StartsWith("Play", stage.PlayTip);
            Assert.StartsWith("Replay paused", stage.Workspace.ReplayStatusText);
            Assert.Equal(0, stage.Pulse());
            Assert.Equal(LastDayStart + 1, stage.Session.Bars.Count);
            stage.Shot("paused");

            // A step finishes the bar being formed; the next plays a whole one.
            stage.Click(stage.Workspace.ReplayStepButton);
            Assert.Equal(DrawingFixture.BundledBars().Take(LastDayStart + 1), stage.Session.Bars);
            stage.Click(stage.Workspace.ReplayStepButton);
            Assert.Equal(LastDayStart + 2, stage.Session.Bars.Count);

            stage.Key(PhysicalKey.F6);
            Assert.Equal(LastDayStart + 3, stage.Session.Bars.Count);
            Assert.False(stage.Replay.IsPlaying);

            stage.Key(PhysicalKey.F5);
            Assert.True(stage.Replay.IsPlaying);
            Assert.True(stage.Workspace.ReplayTimerRunning);
            stage.Key(PhysicalKey.F5);
            Assert.False(stage.Replay.IsPlaying);
            stage.Shot("stepped");
        });
    }

    [Fact]
    public void The_speed_is_chosen_from_its_drop_down_and_the_menu_marks_it()
    {
        OnThePlatform("speed", stage =>
        {
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Click(stage.Workspace.ReplaySpeedChooser);
            stage.Shot("speeds");
            stage.Workspace.ReplaySpeedChooser.IsDropDownOpen = false;
            Dispatcher.UIThread.RunJobs();

            stage.ChooseSpeed(10);

            Assert.Equal(10, stage.Replay.Speed);
            Assert.Contains("replay: playing · 30/12/2010 23:59 · bar 2,640 of 3,300 · 10 bars/s", stage.Workspace.DiagnosticsText);
            Assert.Equal(10, stage.Pulse());
            Assert.Equal(LastDayStart + 3, stage.Session.Bars.Count);

            MenuItem replay = stage.ChooseFromMenu("Chart", "Replay");
            stage.Shot("menu-speed");
            MenuItem[] speeds = replay.Items.OfType<MenuItem>()
                .Where(item => item.ToggleType == MenuItemToggleType.CheckBox).ToArray();
            Assert.Equal(
                new[] { "1 bar/s", "2 bars/s", "5 bars/s", "10 bars/s", "30 bars/s", "60 bars/s" },
                speeds.Select(item => item.Header as string));
            Assert.Equal("10 bars/s", speeds.Single(item => item.IsChecked).Header);

            stage.Click(speeds.First(item => (string?)item.Header == "2 bars/s"));
            Assert.False(stage.Workspace.MenuBar.IsOpen);
            Assert.Equal(2, stage.Replay.Speed);
            Assert.Equal(2, stage.Workspace.ReplaySpeedChooser.SelectedItem);
        });
    }

    [Fact]
    public void On_an_hourly_chart_a_step_plays_an_hour_and_one_bar_a_second_is_an_hour_a_second()
    {
        OnThePlatform("hourly", stage =>
        {
            stage.ChoosePeriod(Interval.MIN60);
            Assert.Equal("GBPUSD · H1 · 67 bars", stage.Workspace.SummaryText);

            // The hours are counted from the history's first bar, at
            // 14:40: the last day's first hour bar ends at 10:39.
            stage.Click(stage.Workspace.ReplayStepButton);
            Assert.Equal("Replay paused · 31/12/2010 10:39 · bar 56 of 67", stage.Workspace.ReplayStatusText);
            Assert.Equal("GBPUSD · H1 · 56 bars", stage.Workspace.SummaryText);
            Assert.True(stage.Session.View.EndsAtTheLimit, "the view does not end at the hour played");
            stage.Shot("an-hour-stepped");

            // At one bar a second the next hour takes four pulses.
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.Equal(240, stage.Pulse(4));
            Assert.Equal("Replay playing · 31/12/2010 11:39 · bar 57 of 67", stage.Workspace.ReplayStatusText);
            Assert.Equal(1.5499, DrawingFixture.BundledBars()[LastDayStart + 99].Close);
            Assert.Equal("1.5499", stage.Price[1]);
            stage.Shot("an-hour-played");

            // The same place on the one-minute chart is counted in minutes.
            stage.ChoosePeriod(Interval.MIN1);
            Assert.Equal("Replay playing · 31/12/2010 11:39 · bar 2,740 of 3,300", stage.Workspace.ReplayStatusText);
        });
    }

    [Fact]
    public void Stop_brings_the_whole_history_back_and_the_menu_runs_the_same_commands()
    {
        OnThePlatform("stop", stage =>
        {
            stage.ChooseFromMenu("Chart", "Replay", "Play");
            Assert.True(stage.Replay.IsPlaying);
            stage.Pulse(6);
            Assert.Equal(LastDayStart + 2, stage.Session.Bars.Count);

            stage.ChooseFromMenu("Chart", "Replay", "Pause");
            Assert.False(stage.Replay.IsPlaying);

            stage.ChooseFromMenu("Chart", "Replay", "Step one bar");
            Assert.Equal(LastDayStart + 2, stage.Session.Bars.Count);
            Assert.Equal(DrawingFixture.BundledBars()[LastDayStart + 1], stage.Session.Bars[LastDayStart + 1]);

            stage.ChooseFromMenu("Chart", "Replay", "Restart");
            Assert.Equal(LastDayStart, stage.Session.Bars.Count);
            Assert.True(stage.Replay.IsActive);
            stage.Shot("restarted");

            // Stop, from the menu and then from the tool row, each on a
            // replay of its own. The whole history is drawn where the
            // replay stood, and not from its newest bar.
            void Stopped(string by, float pan)
            {
                Assert.False(stage.Replay.IsActive, $"{by} left the replay under way");
                Assert.Equal(3300, stage.Session.Bars.Count);
                Assert.Equal(string.Empty, stage.Workspace.ReplayStatusText);
                Assert.Equal("GBPUSD · M1 · 3,300 bars", stage.Workspace.SummaryText);
                Assert.Equal(new[] { "GBPUSD", "1.5592", "1.5594", "" }, stage.Price);
                Assert.False(stage.Workspace.ReplayStopButton.IsEnabled);
                Assert.Equal(pan, stage.Session.View.ViewPan);
                Assert.False(stage.Session.View.EndsAtTheLimit, $"{by} took the chart to the history's newest bar");
            }

            float stoodAt = stage.Session.View.ViewPan;
            stage.ChooseFromMenu("Chart", "Replay", "Stop");
            Assert.False(stage.Workspace.MenuBar.IsOpen);
            Stopped("the menu's Stop", stoodAt);
            stage.Shot("stopped-from-the-menu");

            // The next replay is the last day's again, as the first
            // was: the trader has not moved the chart since the stop.
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.Equal(LastDayStart, stage.Session.Bars.Count);
            stage.Pulse(4);
            Assert.Equal(LastDayStart + 1, stage.Session.Bars.Count);
            stoodAt = stage.Session.View.ViewPan;
            stage.Click(stage.Workspace.ReplayStopButton);
            Stopped("the tool row's Stop", stoodAt);
            stage.Shot("stopped");

            // The prices are the ones the history shows these bars at:
            // dragged away and back, the chart is as the stop left it.
            float scale = stage.Session.View.ViewZoomY;
            float offset = stage.Session.View.ViewPanY;
            Point from = stage.InPlot(0.5, 0.5);
            stage.Window.MouseDown(from, MouseButton.Left);
            stage.Window.MouseMove(new Point(from.X + 60, from.Y));
            stage.Settle();
            Assert.Equal(stoodAt + 60f, stage.Session.View.ViewPan);
            stage.Window.MouseMove(from);
            stage.Window.MouseUp(from, MouseButton.Left);
            stage.Settle();
            Assert.Equal(stoodAt, stage.Session.View.ViewPan);
            Assert.Equal(scale, stage.Session.View.ViewZoomY, 4);
            Assert.InRange(stage.Session.View.ViewPanY, offset - 0.5f, offset + 0.5f);
        });
    }

    [Fact]
    public void A_change_of_period_while_playing_leaves_bars_wide_enough_to_watch()
    {
        OnThePlatform("period-change", stage =>
        {
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Pulse(6);
            Assert.Equal(8f, stage.BarWidth, 2);
            stage.Shot("m1-playing");

            // The hours played so far are few, and their fit is wider
            // than a bar's natural eight pixels: it is left as it is.
            stage.ChoosePeriod(Interval.MIN60);
            Assert.True(stage.Replay.IsPlaying);
            Assert.StartsWith("Replay playing", stage.Workspace.ReplayStatusText);
            Assert.True(stage.BarWidth >= 8f, $"an hour's bar is {stage.BarWidth} pixels across");
            Assert.True(stage.Session.View.EndsAtTheLimit, "the hourly view does not end at the bar being formed");
            Assert.True(stage.NewestBarIsWhole);
            Assert.Equal(40, stage.Pulse());
            Assert.True(stage.Session.View.EndsAtTheLimit);
            stage.Shot("h1-playing");

            // Back on the one-minute chart the fit of 2,700 bars rests
            // at a pixel a bar, and the replay is given its eight again.
            stage.ChoosePeriod(Interval.MIN1);
            Assert.True(stage.Replay.IsPlaying);
            Assert.Equal(8f, stage.BarWidth, 2);
            Assert.True(stage.Session.View.EndsAtTheLimit, "the view does not end at the bar being formed");
            Assert.True(stage.NewestBarIsWhole);
            stage.Shot("m1-again");

            float left = stage.Session.View.DrawingSpaceWindow().X;
            Assert.Equal(4, stage.Pulse(4));
            Assert.Equal(8f, stage.BarWidth, 2);
            Assert.True(stage.Session.View.EndsAtTheLimit, "the view fell behind after the change of period");
            Assert.True(stage.Session.View.DrawingSpaceWindow().X > left, "the view did not follow the next bar");
            Assert.True(stage.NewestBarIsWhole);

            // The same from the Chart menu, on a replay that is paused.
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.False(stage.Replay.IsPlaying);
            stage.ChooseFromMenu("Chart", "Period", "M5");
            Assert.Equal(Interval.MIN5, stage.Session.Period);
            stage.ChooseFromMenu("Chart", "Period", "M1");
            Assert.Equal(8f, stage.BarWidth, 2);
            Assert.True(stage.Session.View.EndsAtTheLimit);

            // From then on the scale is the trader's own.
            stage.Click(stage.Workspace.ZoomOutButton);
            Assert.Equal(4f, stage.BarWidth, 2);
            stage.Click(stage.Workspace.ReplayStepButton);
            Assert.Equal(4f, stage.BarWidth, 2);
            stage.Shot("zoomed-out-by-hand");

            // With no replay a change of period is the plain fit it was.
            stage.Click(stage.Workspace.ReplayStopButton);
            stage.ChoosePeriod(Interval.MIN5);
            stage.ChoosePeriod(Interval.MIN1);
            Assert.Equal(1f, stage.BarWidth, 2);
        });
    }

    [Fact]
    public void After_a_stop_play_starts_the_last_day_again_until_the_trader_moves_the_chart()
    {
        OnThePlatform("play-after-stop", stage =>
        {
            Assert.Contains("It starts at the first bar of the last day.", stage.PlayTip);
            Assert.Contains("scroll the chart back first", stage.PlayTip);

            void PlayedAndStopped()
            {
                stage.Pulse(8);
                Assert.Equal(LastDayStart + 2, stage.Session.Bars.Count);
                stage.Click(stage.Workspace.ReplayStopButton);
                Assert.Equal(3300, stage.Session.Bars.Count);
                Assert.False(stage.Session.View.EndsAtTheLimit);
            }

            int AtTheEdge()
            {
                Fxpa.Core.Charting.RectF window = stage.Session.View.DrawingSpaceWindow();
                return (int)(window.Right / stage.Session.View.Pitch);
            }

            void PlaysFromTheEdge(string after)
            {
                int atTheEdge = AtTheEdge();
                Assert.False(stage.Session.View.EndsAtTheLimit, $"{after}, the chart shows the newest bar");
                Assert.NotEqual(LastDayStart, atTheEdge);
                stage.Click(stage.Workspace.ReplayPlayButton);
                Assert.True(atTheEdge == stage.Session.Bars.Count, $"{after}, play showed {stage.Session.Bars.Count} bars and the plot {atTheEdge}");
                stage.Pulse(4);
                Assert.Equal(atTheEdge + 1, stage.Session.Bars.Count);
                stage.Click(stage.Workspace.ReplayStopButton);
            }

            // Stop and Play, and nothing between them.
            stage.Click(stage.Workspace.ReplayPlayButton);
            PlayedAndStopped();
            stage.Shot("stopped");
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.Equal(LastDayStart, stage.Session.Bars.Count);
            Assert.Equal(LastDayStart, stage.Replay.Position);
            Assert.True(stage.Session.View.EndsAtTheLimit, "the view does not end at the bar the replay starts from");
            stage.Shot("the-last-day-again");

            // A click in the plot moves nothing, and chooses no start.
            PlayedAndStopped();
            stage.Click(stage.InPlot(0.5, 0.5));
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.Equal(LastDayStart, stage.Session.Bars.Count);

            // A drag: the chart is the trader's, and Play starts at its right edge.
            PlayedAndStopped();
            Point from = stage.InPlot(0.3, 0.5);
            var to = new Point(from.X + 400, from.Y);
            stage.Window.MouseDown(from, MouseButton.Left);
            stage.Window.MouseMove(new Point((from.X + to.X) / 2, from.Y));
            stage.Window.MouseMove(to);
            stage.Window.MouseUp(to, MouseButton.Left);
            stage.Settle();
            Assert.InRange(AtTheEdge(), LastDayStart - 60, LastDayStart - 30);
            stage.Shot("dragged-back-after-the-stop");
            PlaysFromTheEdge("after a drag");

            // That replay's own stop leaves the view the replay's again.
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.Equal(LastDayStart, stage.Session.Bars.Count);

            // A turn of the wheel.
            PlayedAndStopped();
            stage.Window.MouseWheel(stage.InPlot(0.5, 0.5), new Vector(0, 1));
            stage.Settle();
            PlaysFromTheEdge("after a turn of the wheel");

            // The menu's zoom.
            stage.Click(stage.Workspace.ReplayPlayButton);
            PlayedAndStopped();
            stage.ChooseFromMenu("Chart", "Zoom Out");
            stage.Settle();
            PlaysFromTheEdge("after the menu's zoom");

            // Fit screen shows the newest bar, and nothing is ahead of it.
            stage.Click(stage.Workspace.ReplayPlayButton);
            PlayedAndStopped();
            stage.ChooseFromMenu("Chart", "Fit screen");
            stage.Settle();
            Assert.True(stage.Session.View.EndsAtTheLimit);
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.Equal(LastDayStart, stage.Session.Bars.Count);
            stage.Shot("the-last-day-after-a-fit");
        });
    }

    [Fact]
    public void A_chart_dragged_back_starts_the_replay_at_its_right_edge()
    {
        OnThePlatform("from-the-view", stage =>
        {
            Point from = stage.InPlot(0.3, 0.5);
            var to = new Point(from.X + 400, from.Y);
            stage.Window.MouseDown(from, MouseButton.Left);
            stage.Window.MouseMove(new Point((from.X + to.X) / 2, from.Y));
            stage.Window.MouseMove(to);
            stage.Window.MouseUp(to, MouseButton.Left);
            stage.Settle();
            Assert.False(stage.Session.View.EndsAtTheLimit);
            Fxpa.Core.Charting.RectF window = stage.Session.View.DrawingSpaceWindow();
            int atTheEdge = (int)(window.Right / stage.Session.View.Pitch);

            // Four hundred columns back at a pixel a bar, from a view
            // that ended the chart shift's 48 short of the plot's edge.
            Assert.InRange(atTheEdge, 2938, 2958);
            stage.Shot("dragged-back");

            stage.Click(stage.Workspace.ReplayPlayButton);

            Assert.Equal(atTheEdge, stage.Replay.Position);
            Assert.Equal(atTheEdge, stage.Session.Bars.Count);
            Assert.True(stage.Session.View.EndsAtTheLimit, "the view does not end at the bar the replay starts from");
            stage.Pulse(4);
            Assert.Equal(atTheEdge + 1, stage.Session.Bars.Count);
            Assert.True(stage.Session.View.EndsAtTheLimit);
            stage.Shot("playing-from-there");
        });
    }

    [Fact]
    public void A_drawing_keeps_its_time_and_price_through_a_replay_and_a_tool_works_while_one_plays()
    {
        OnThePlatform("drawings", stage =>
        {
            // A level drawn on the whole history, before any replay.
            stage.Click(stage.Workspace.ToolButton(DrawingKind.HorizontalLine));
            stage.Click(stage.InPlot(0.40, 0.50));
            Assert.Equal(1, stage.Session.Drawings.Count);
            DrawingAnchor level = stage.Session.Drawings.Items[0].Anchors[0];

            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Pulse(4);
            Assert.Equal(level, stage.Session.Drawings.Items[0].Anchors[0]);

            // A segment drawn while the replay plays, between two pulses.
            stage.Click(stage.Workspace.ToolButton(DrawingKind.Segment));
            stage.Click(stage.InPlot(0.30, 0.30));
            stage.Pulse();
            stage.Window.MouseMove(stage.InPlot(0.60, 0.60));
            stage.Click(stage.InPlot(0.60, 0.60));
            Assert.Equal(2, stage.Session.Drawings.Count);
            DrawingAnchor[] segment = stage.Session.Drawings.Items[1].Anchors.ToArray();
            Assert.True(segment[0].Time < segment[1].Time);
            stage.Shot("drawn-while-playing");

            stage.Pulse(8);
            stage.Click(stage.Workspace.ReplayStopButton);

            Assert.Equal(2, stage.Session.Drawings.Count);
            Assert.Equal(level, stage.Session.Drawings.Items[0].Anchors[0]);
            Assert.Equal(segment, stage.Session.Drawings.Items[1].Anchors);
            Assert.Equal(3300, stage.Session.Bars.Count);
            stage.Shot("stopped");
        });
    }

    [Fact]
    public void The_replay_runs_to_the_newest_bar_and_then_says_it_has_ended()
    {
        OnThePlatform("end", stage =>
        {
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.ChooseSpeed(60);

            Assert.Equal(660 * 4, stage.Pulse(44));

            Assert.True(stage.Replay.AtEnd);
            Assert.False(stage.Replay.IsPlaying);
            Assert.False(stage.Workspace.ReplayTimerRunning);
            Assert.Equal("Replay ended · 31/12/2010 20:59 · bar 3,300 of 3,300", stage.Workspace.ReplayStatusText);
            Assert.False(stage.Workspace.ReplayPlayButton.IsEnabled);
            Assert.False(stage.Workspace.ReplayStepButton.IsEnabled);
            Assert.True(stage.Workspace.ReplayStopButton.IsEnabled);
            Assert.Equal(3300, stage.Session.Bars.Count);
            stage.Shot("ended");
        });
    }

    [Fact]
    public void Another_symbol_pauses_the_replay_and_coming_back_finds_it_where_it_was()
    {
        OnThePlatform("symbols", stage =>
        {
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Pulse(4);
            string bid = stage.Price[1];

            ComboBox symbols = stage.Workspace.SessionChooser;
            stage.Click(symbols);
            stage.Click(symbols.ContainerFromIndex(stage.Workspace.Editor.Symbols.ToList().IndexOf(Symbol.USDJPY))!);

            Assert.Equal(Symbol.USDJPY, stage.Workspace.Editor.Session!.Symbol);
            Assert.False(stage.Replay.IsPlaying);
            Assert.False(stage.Workspace.ReplayTimerRunning);
            Assert.False(stage.Workspace.ReplayPlayButton.IsEnabled);
            Assert.Equal(string.Empty, stage.Workspace.ReplayStatusText);
            Assert.Equal(0, stage.Pulse());

            // The first symbol's row keeps the price its replay had reached.
            WatchlistPanel list = stage.Workspace.Watchlist;
            Assert.Equal(bid, Enumerable.Range(0, list.RowCount)
                .Select(list.RowCells).Single(cells => cells[0] == "GBPUSD")[1]);
            stage.Shot("another-symbol");

            stage.Click(symbols);
            stage.Click(symbols.ContainerFromIndex(stage.Workspace.Editor.Symbols.ToList().IndexOf(Symbol.GBPUSD))!);

            Assert.True(stage.Replay.IsActive);
            Assert.Equal(LastDayStart + 1, stage.Session.Bars.Count);
            Assert.StartsWith("Replay paused", stage.Workspace.ReplayStatusText);
            Assert.True(stage.Workspace.ReplayPlayButton.IsEnabled);
        });
    }

    [Fact]
    public void The_windows_own_timer_sends_the_pulses()
    {
        OnThePlatform("timer", ownClock: true, work: stage =>
        {
            Assert.Equal(TimeSpan.FromMilliseconds(250), stage.Workspace.ReplayPulsePeriod);
            stage.Click(stage.Workspace.ReplayPlayButton);
            int before = stage.Replay.Position;

            // The platform's own loop is run until the replay moves, and
            // for five seconds of the real clock at most: at one bar a
            // second a bar opens with the first pulse.
            var loop = new DispatcherFrame();
            stage.Replay.Changed += _ => loop.Continue = false;
            var limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            limit.Tick += (_, _) => loop.Continue = false;
            limit.Start();
            Dispatcher.UIThread.PushFrame(loop);
            limit.Stop();

            Assert.True(stage.Replay.Position > before, "no pulse arrived in five seconds");
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.False(stage.Workspace.ReplayTimerRunning);
        });
    }

    [Fact]
    public void A_window_that_closes_pauses_its_replay_and_stops_its_clock()
    {
        WorkspaceControl? workspace = null;
        AnalysisSession? session = null;
        OnThePlatform("closed", stage =>
        {
            stage.Click(stage.Workspace.ReplayPlayButton);
            Assert.True(stage.Replay.IsPlaying);
            Assert.True(stage.Workspace.ReplayTimerRunning);
            workspace = stage.Workspace;
            session = stage.Session;
        });

        HeadlessPlatform.Run(() =>
        {
            Assert.True(session!.Replay.IsActive);
            Assert.False(session.Replay.IsPlaying);
            Assert.False(workspace!.ReplayTimerRunning);
        });
    }

    [Fact]
    public void In_the_smallest_window_the_replay_keeps_its_place_on_the_one_line_of_tools()
    {
        OnThePlatform("smallest", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            double chartTop = workspace.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value.Y;
            var replay = new Control[]
            {
                workspace.ReplayPlayButton, workspace.ReplayStepButton,
                workspace.ReplayStopButton, workspace.ReplaySpeedChooser,
            };

            void OnOneLine(string when)
            {
                double row = stage.Centre(workspace.CursorButton).Y;
                double left = stage.Centre(workspace.ToolButton(DrawingKind.Text)).X;
                foreach (Control control in replay)
                {
                    Point centre = stage.Centre(control);
                    Assert.True(Math.Abs(centre.Y - row) <= 1, $"{when}, a replay control is on a line of its own");
                    Assert.True(centre.X > left, $"{when}, two replay controls are out of their order");
                    Assert.True(
                        centre.X + control.Bounds.Width / 2 <= TraderWindow.SmallestWidth,
                        $"{when}, a replay control reaches past the window's edge");
                    left = centre.X;
                }

                Assert.Equal(chartTop, workspace.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value.Y);
            }

            OnOneLine("before a replay");

            stage.Click(workspace.ReplayPlayButton);
            Assert.True(stage.Replay.IsPlaying);
            stage.Pulse(4);
            OnOneLine("while playing");
            stage.ChooseSpeed(5);
            Assert.Equal(5, stage.Replay.Speed);
            stage.Pulse(4);
            Assert.Equal(LastDayStart + 6, stage.Session.Bars.Count);
            stage.Shot("playing");

            stage.Click(workspace.ReplayStepButton);
            Assert.False(stage.Replay.IsPlaying);
            OnOneLine("paused");
            stage.Click(workspace.ReplayStopButton);
            Assert.False(stage.Replay.IsActive);
            OnOneLine("stopped");
        }, (int)TraderWindow.SmallestWidth, (int)TraderWindow.SmallestHeight);
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1024, 640)]
    [InlineData(1280, 760)]
    [InlineData(1920, 1040)]
    public void While_a_replay_runs_the_status_bar_cuts_no_word_and_the_summary_gives_way_before_the_hint(
        int width, int height)
    {
        OnThePlatform($"status-{width}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            const string Summary = "GBPUSD · M1 · 3,300 bars";

            // A sentence is drawn whole, or cut between two of its
            // words and ended with an ellipsis: never between two
            // letters or figures.
            void EndsOnAWord(string sentence)
            {
                string drawn = stage.Drawn(sentence);
                if (drawn == sentence)
                {
                    return;
                }

                Assert.EndsWith("…", drawn);
                string kept = drawn[..^1];
                Assert.StartsWith(kept, sentence);
                Assert.True(kept.Length > 0, $"nothing of '{sentence}' is drawn");
                Assert.False(
                    char.IsLetterOrDigit(kept[^1]) && char.IsLetterOrDigit(sentence[kept.Length]),
                    $"'{sentence}' is cut inside a word: '{drawn}'");
            }

            // With no replay the bar holds the hint and the summary whole.
            string idle = workspace.HintText;
            Assert.Equal(idle, stage.Drawn(idle));
            Assert.Equal(Summary, workspace.SummaryText);
            Assert.Equal(Summary, stage.Drawn(Summary));

            stage.Click(workspace.ReplayPlayButton);
            stage.Pulse(4);
            string replay = workspace.ReplayStatusText;
            Assert.Equal("Replay playing · 31/12/2010 10:00 · bar 2,641 of 3,300", replay);
            Assert.Equal(replay, stage.Drawn(replay));
            EndsOnAWord(idle);

            // The three are whole together only in a bar wide enough;
            // in a narrower one the summary is the cell that goes, and
            // the hint is whole wherever the bar holds it beside the
            // replay.
            bool roomForAll = width >= 1280;
            Assert.Equal(roomForAll ? "GBPUSD · M1 · 2,641 bars" : string.Empty, workspace.SummaryText);
            if (width >= 1024)
            {
                Assert.Equal(idle, stage.Drawn(idle));
            }

            Assert.Equal(idle, ToolTip.GetTip(workspace.GetVisualDescendants().OfType<TextBlock>()
                .Single(block => block.Text == idle)) as string);
            stage.Shot("playing");

            // An armed tool's next step is a longer sentence, and it is
            // cut by the same rule.
            foreach (DrawingKind kind in DrawingKinds.All)
            {
                stage.Click(workspace.ToolButton(kind));
                Assert.NotEqual(idle, workspace.HintText);
                EndsOnAWord(workspace.HintText);
                Assert.Equal(replay, stage.Drawn(replay));
            }

            stage.Shot("armed-while-playing");
            stage.Key(PhysicalKey.Escape);
            Assert.Equal(idle, workspace.HintText);

            // The summary is back when the replay's cell has gone.
            stage.Click(workspace.ReplayStopButton);
            Assert.Equal(Summary, workspace.SummaryText);
            Assert.Equal(Summary, stage.Drawn(Summary));
            Assert.Equal(idle, stage.Drawn(idle));
        }, width, height);
    }

    [Fact]
    public void The_tool_row_keeps_one_line_and_the_chart_its_floor_in_the_restored_window()
    {
        OnThePlatform("restored", stage =>
        {
            double row = stage.Centre(stage.Workspace.CursorButton).Y;
            foreach (Control control in new Control[]
                     {
                         stage.Workspace.ReplayPlayButton, stage.Workspace.ReplayStepButton,
                         stage.Workspace.ReplayStopButton, stage.Workspace.ReplaySpeedChooser,
                     })
            {
                Assert.Equal(row, stage.Centre(control).Y, 1);
                Assert.True(stage.Centre(control).X + control.Bounds.Width / 2 <= TraderWindow.RestoredWidth);
            }

            Assert.True(stage.Workspace.Chart.Bounds.Width >= 760 && stage.Workspace.Chart.Bounds.Height >= 403,
                $"the chart is {stage.Workspace.Chart.Bounds.Width} by {stage.Workspace.Chart.Bounds.Height}");
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Pulse(4);
            stage.Shot("playing");
        }, (int)TraderWindow.RestoredWidth, (int)TraderWindow.RestoredHeight);
    }
}
