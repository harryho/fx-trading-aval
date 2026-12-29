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
    private const int LastDayStart = 2640;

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
            var bids = new List<string>();
            var moves = new List<int>();
            for (int tick = 0; tick < 4; tick++)
            {
                Assert.Equal(1, stage.Pulse());
                bids.Add(stage.Price[1]);
                moves.Add(stage.Move);
                Assert.True(stage.Session.View.EndsAtTheLimit, $"the view fell behind at tick {tick + 1}");
            }

            Assert.Equal(next, stage.Session.Bars[LastDayStart]);
            Assert.Equal(new[] { "1.5495", "1.5495", "1.5496", "1.5495" }, bids);
            Assert.Equal(new[] { 1, 1, 1, -1 }, moves);
            Assert.Equal("1.5497", stage.Price[2]);
            Assert.Equal("GBPUSD · M1 · 2,641 bars", stage.Workspace.SummaryText);
            Assert.Contains("31/12/2010 10:00 · bar 2,641 of 3,300", stage.Workspace.ReplayStatusText);
            Assert.StartsWith("GBPUSD · M1", stage.Workspace.Chart.Surface!.Panes[0].Title!.Runs[0].Text);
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

            stage.Click(stage.Workspace.ReplayStopButton);

            Assert.False(stage.Replay.IsActive);
            Assert.Equal(3300, stage.Session.Bars.Count);
            Assert.Equal(string.Empty, stage.Workspace.ReplayStatusText);
            Assert.Equal("GBPUSD · M1 · 3,300 bars", stage.Workspace.SummaryText);
            Assert.Equal(new[] { "GBPUSD", "1.5592", "1.5594", "" }, stage.Price);
            Assert.False(stage.Workspace.ReplayStopButton.IsEnabled);
            Assert.True(stage.Session.View.EndsAtTheLimit);
            stage.Shot("stopped");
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
            Assert.InRange(atTheEdge, 2890, 2910);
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

            Assert.True(stage.Workspace.Chart.Bounds.Width >= 760 && stage.Workspace.Chart.Bounds.Height >= 460,
                $"the chart is {stage.Workspace.Chart.Bounds.Width} by {stage.Workspace.Chart.Bounds.Height}");
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Pulse(4);
            stage.Shot("playing");
        }, (int)TraderWindow.RestoredWidth, (int)TraderWindow.RestoredHeight);
    }
}
