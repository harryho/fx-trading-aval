using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;
using Xunit;
using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace fxpa.tests;

/// <summary>
/// The data box as the trader uses it in the window: with the crosshair
/// on, the bar under the pointer is read in a box in the corner of the
/// pane, one row a thing, which steps aside when the pointer comes to
/// it, reads every indicator whole in the smallest window, reads on every
/// scheme, and is switched from the View menu and remembered.
/// </summary>
public class DataBoxWorkflowTests : IDisposable
{
    private readonly FactFolders _made = new();

    private readonly string _folder;

    public DataBoxWorkflowTests() => _folder = _made.Create("fxpa-databox-");

    public void Dispose() => _made.Dispose();

    private const int CrosshairItem = 1;

    private const int DataBoxItem = 2;

    private static void OnThePlatform(string shots, Action<WindowStage> work, int width = 1280, int height = 760)
        => WindowStage.Run("databox-" + shots, work, width, height);

    private static void AddTheIndicators(WindowStage stage)
    {
        foreach (string name in new[] { "Rsi", "MACD", "Stoch" })
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, name);
        }

        stage.Settle();
    }

    private static DataBoxSurface? Box(WindowStage stage)
    {
        stage.Settle();
        return stage.Chart.Surface!.DataBox;
    }

    private static Rect OnTheWindow(WindowStage stage, PixelRect area)
    {
        Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
        return new Rect(origin.X + area.X, origin.Y + area.Y, area.Width, area.Height);
    }

    private static string[] Texts(IReadOnlyList<PlacedRun> row) => row.Select(run => run.Text).ToArray();

    private static string Four(double price) => price.ToString("0.0000", CultureInfo.InvariantCulture);

    /// <summary>
    /// What a trader can check of the box at a glance: the plate stands
    /// over the chart and under no other control, its words are in the
    /// titles' colour, every indicator has its row with all its values,
    /// no row is wrapped and no run is cut, the box is as wide as its
    /// widest row, and no title reads a value while it shows.
    /// </summary>
    private static void TheBoxReadsWhole(WindowStage stage, DataBoxSurface box, string when)
    {
        Rect plate = OnTheWindow(stage, box.Plate);
        foreach (Point at in new[] { plate.TopLeft + new Point(2, 2), plate.TopRight + new Point(-2, 2), plate.BottomLeft + new Point(2, -2), plate.BottomRight + new Point(-2, -2), plate.Center })
        {
            var hit = stage.Window.InputHitTest(at) as Visual;
            Assert.True(
                hit is not null && (ReferenceEquals(hit, stage.Chart) || hit.GetVisualAncestors().Contains(stage.Chart)),
                $"{when}: the box at {at} lies under {hit?.GetType().Name ?? "nothing"}, not the chart");
        }

        string words = stage.Session.View.Appearance.Palette.TitleColour;
        Assert.True(stage.Pixels(plate, words) > 40, $"{when}: the box's words are not in the titles' colour");

        SessionIndicator[] indicators = stage.Session.Panes.SelectMany(pane => pane.Indicators).ToArray();
        int kept = indicators.Length - box.LeftOut;
        Assert.Equal(2 + kept + (box.LeftOut > 0 ? 1 : 0), box.Rows.Count);
        Assert.Single(box.Rows[0]);
        Assert.Equal(4, box.Rows[1].Count);
        for (int i = 0; i < kept; i++)
        {
            Assert.Equal(indicators[i].Outputs.Count, DataBoxLayoutTests.Read(box, indicators[i]).Values.Count);
        }

        Assert.All(stage.Chart.Surface!.Panes, pane => Assert.All(pane.Title!.Runs, run => Assert.True(
            run.Colour is null, $"{when}: a title reads \"{run.Text}\" while the box shows")));
        for (int row = 0; row < box.Rows.Count; row++)
        {
            Assert.True(box.Rows[row][0].Left >= box.Plate.X + DataBoxLayout.Padding - 0.01f, $"{when}: row {row} starts off the plate");
            Assert.All(box.Rows[row], run => Assert.True(
                run.Right <= box.Plate.Right - DataBoxLayout.Padding + 0.01f, $"{when}: \"{run.Text}\" is cut at the plate's edge"));
            Assert.True(
                box.Plate.Y + DataBoxLayout.Padding + ((row + 1) * box.RowHeight) - DataBoxLayout.RowGap <= box.Plate.Bottom - DataBoxLayout.Padding + 0.01f,
                $"{when}: row {row} is cut at the plate's bottom");
        }

        PixelRect plot = stage.Chart.Surface!.Panes[box.Pane].PlotArea;
        Assert.True(box.Plate.X >= plot.X && box.Plate.Right <= plot.Right && box.Plate.Bottom <= plot.Bottom, $"{when}: the box leaves its pane");
        float first = box.Rows[0][0].Left;
        Assert.Equal(MathF.Ceiling(box.Rows.Max(row => row[^1].Right) - first + (2 * DataBoxLayout.Padding)), box.Plate.Width);
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(800, 600)]
    public void The_box_reads_the_bar_under_the_crosshair_in_the_corner_of_the_pane_under_the_pointer(int width, int height)
    {
        OnThePlatform($"reads-{width}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            AddTheIndicators(stage);
            Assert.True(workspace.Editor.DataBox);

            stage.Move(stage.InPlot(0.6, 0.6));
            Assert.Null(Box(stage));

            stage.Click(workspace.CrosshairButton);
            stage.Move(stage.InPlot(0.6, 0.6));
            DataBoxSurface box = Box(stage)!;
            ChartSurface surface = stage.Chart.Surface!;
            CrosshairSurface crosshair = surface.Crosshair!;
            int bar = crosshair.Bar!.Value;
            Bar read = stage.Session.Bars[bar];
            Assert.Equal(bar, stage.Session.PointedBar);
            Assert.Equal(0, box.Pane);
            Assert.Equal(DataBoxCorner.TopLeft, box.Corner);
            Assert.Equal(surface.Panes[0].PlotArea.X + PaneTitles.Inset, box.Plate.X);

            Assert.Equal(new[] { crosshair.TimeTag!.Text + " · " + crosshair.ValueTag!.Text }, Texts(box.Rows[0]));
            Assert.Equal(AxisLayout.FormatShortDateTime(read.Time), crosshair.TimeTag.Text);
            Assert.Matches(@"^1\.\d{4}$", crosshair.ValueTag.Text);
            Assert.Equal(new[] { "O " + Four(read.Open), "H " + Four(read.High), "L " + Four(read.Low), "C " + Four(read.Close) }, Texts(box.Rows[1]));

            Rect plate = OnTheWindow(stage, box.Plate);
            Assert.Equal(0, box.LeftOut);
            string[] names = { "RSI", "MACD", "STOCH" };
            for (int i = 0; i < 3; i++)
            {
                SessionIndicator indicator = stage.Session.Panes[i].Indicators[0];
                (string name, List<PlacedRun> values) = DataBoxLayoutTests.Read(box, indicator);
                Assert.Equal(names[i], name);
                Assert.Equal(indicator.Outputs.Select(output => ReadoutText.Value(output.Values[bar])), values.Select(run => run.Text));
                Assert.Equal(indicator.Outputs.Select(output => output.Colour), values.Select(run => run.Colour));
                Assert.Equal(new[] { indicator.Title }, surface.Panes[i + 1].Title!.Runs.Select(run => run.Text));
                foreach (IndicatorOutput output in indicator.Outputs)
                {
                    Assert.True(stage.Pixels(plate, output.Colour) > 3, $"{width} wide: no mark of {output.Colour} in the box");
                }
            }

            // In the large window the box keeps to its share of the plot; in the small one, where the prices'
            // row alone passes that share, it is as wide as its widest row and no wider.
            float share = DataBoxLayout.MostWidth(surface.Panes[0].PlotArea);
            Assert.Equal(width >= 1280, box.Plate.Width <= share);

            Assert.Equal(new[] { stage.Session.Symbol + " · " + Intervals.Label(stage.Session.Period) }, surface.Panes[0].Title!.Runs.Select(run => run.Text));
            TheBoxReadsWhole(stage, box, $"{width} wide, in the prices");
            stage.Shot("in-the-prices");

            // Over the RSI, whose pane is too short for the whole box, the box stands in the prices'.
            Rect over = stage.PanePlot(1);
            stage.Move(new Point(Math.Round(over.X + (over.Width * 0.6)), Math.Round(over.Y + (over.Height * 0.8))));
            box = Box(stage)!;
            crosshair = stage.Chart.Surface!.Crosshair!;
            Assert.Equal(1, crosshair.Pane);
            Assert.Equal(0, box.Pane);
            Assert.True(over.Height < box.Plate.Height, "the RSI's pane could hold the box");
            Assert.Equal(crosshair.TimeTag!.Text + " · " + crosshair.ValueTag!.Text, box.Rows[0][0].Text);
            TheBoxReadsWhole(stage, box, $"{width} wide, over the RSI");
            stage.Shot("over-the-rsi");
        }, width, height);
    }

    [Fact]
    public void With_one_indicator_the_box_stands_in_its_pane_under_the_title_and_the_close_mark()
    {
        OnThePlatform("in-the-rsi", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            stage.Click(stage.Workspace.CrosshairButton);
            Rect rsi = stage.PanePlot(1);
            stage.Move(new Point(Math.Round(rsi.X + (rsi.Width * 0.6)), Math.Round(rsi.Y + (rsi.Height * 0.85))));
            DataBoxSurface box = Box(stage)!;
            PaneSurface pane = stage.Chart.Surface!.Panes[1];
            Assert.Equal(1, box.Pane);
            Assert.Equal(DataBoxCorner.TopLeft, box.Corner);
            Assert.True(box.Plate.Y >= pane.CloseBox!.Value.Bottom + PaneTitles.Inset);
            Assert.Equal(3, box.Rows.Count);
            TheBoxReadsWhole(stage, box, "in the RSI's pane");
            stage.Shot("left");

            // Into its corner: it stands at the top right, under the close mark, which is still there to click.
            stage.Move(OnTheWindow(stage, box.Plate).Center);
            box = Box(stage)!;
            Assert.Equal(DataBoxCorner.TopRight, box.Corner);
            Assert.True(box.Plate.Y >= pane.CloseBox!.Value.Bottom + PaneTitles.Inset);
            Rect mark = OnTheWindow(stage, pane.CloseBox!.Value);
            Assert.True(stage.Pixels(mark, stage.Session.View.Appearance.Palette.TitleColour) > 6, "the close mark is not drawn");
            TheBoxReadsWhole(stage, box, "at the RSI's top right");
            stage.Shot("right");
        });
    }

    [Fact]
    public void The_box_steps_to_the_top_right_while_the_pointer_is_in_its_corner_and_back_when_it_leaves()
    {
        OnThePlatform("steps-aside", stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            stage.Move(stage.InPlot(0.6, 0.6));
            PixelRect left = Box(stage)!.Plate;
            Rect leftOnTheWindow = OnTheWindow(stage, left);
            string words = stage.Session.View.Appearance.Palette.TitleColour;

            stage.Move(leftOnTheWindow.Center);
            DataBoxSurface box = Box(stage)!;
            Assert.Equal(DataBoxCorner.TopRight, box.Corner);
            Assert.Equal(left.Y, box.Plate.Y);
            Rect right = OnTheWindow(stage, box.Plate);
            Assert.False(right.Contains(leftOnTheWindow.Center));
            Assert.True(stage.Pixels(right, words) > 40, "the box is not painted at the top right");
            stage.Shot("at-the-top-right");

            stage.Move(leftOnTheWindow.BottomRight + new Point(-3, -3));
            Assert.Equal(DataBoxCorner.TopRight, Box(stage)!.Corner);

            stage.Move(stage.InPlot(0.3, 0.75));
            Assert.Equal(DataBoxCorner.TopLeft, Box(stage)!.Corner);
            Assert.True(stage.Pixels(right, words) < 10, "the box is still painted at the top right");
            stage.Shot("back-at-the-top-left");
        });
    }

    [Fact]
    public void In_the_small_window_the_box_takes_the_first_corner_clear_of_the_pointer_and_waits_where_none_is()
    {
        OnThePlatform("corners-800", stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            stage.Move(stage.InPlot(0.9, 0.9));
            DataBoxSurface box = Box(stage)!;
            PixelRect plot = stage.Chart.Surface!.Panes[0].PlotArea;
            PixelRect topLeft = box.Plate;
            Assert.Equal(DataBoxCorner.TopLeft, box.Corner);
            Assert.True(topLeft.Width > plot.Width / 2f, $"the box is {topLeft.Width} wide in a plot {plot.Width} wide");
            float right = plot.Right - PaneTitles.Inset - topLeft.Width;
            float bottom = plot.Bottom - PaneTitles.Inset - topLeft.Height;
            double both = Math.Round((right + topLeft.Right) / 2d);
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;

            stage.Move(new Point(origin.X + both, origin.Y + topLeft.Y + 2));
            box = Box(stage)!;
            Assert.Equal(DataBoxCorner.BottomLeft, box.Corner);
            Assert.Equal(bottom, box.Plate.Y);
            TheBoxReadsWhole(stage, box, "at the bottom left");
            stage.Shot("bottom-left");

            stage.Move(new Point(origin.X + both, origin.Y + Math.Round((bottom + topLeft.Bottom) / 2d)));
            box = Box(stage)!;
            Assert.Equal(DataBoxCorner.None, box.Corner);
            Assert.All(stage.Chart.Surface!.Panes, pane => Assert.All(pane.Title!.Runs, run => Assert.Null(run.Colour)));
            stage.Shot("none");
        }, 800, 600);
    }

    [Fact]
    public void Off_the_plots_and_right_of_the_newest_bar_there_is_no_box_and_the_titles_read_on()
    {
        OnThePlatform("none", stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            Point inside = stage.InPlot(0.6, 0.6);
            Rect prices = stage.PanePlot(0);
            Rect rsi = stage.PanePlot(1);

            foreach ((string where, Point at) in new[]
            {
                ("on the time axis", new Point(inside.X, prices.Bottom + 8)),
                ("on the price axis", new Point(prices.Right + 12, inside.Y)),
                ("on the bar between two panes", new Point(inside.X, rsi.Y - 3)),
                ("right of the newest bar", new Point(prices.Right - 4, prices.Y + 60)),
                ("off the chart", new Point(stage.Window.ClientSize.Width / 2, stage.Window.ClientSize.Height - 6)),
            })
            {
                stage.Move(inside);
                Assert.NotNull(Box(stage));
                stage.Move(at);
                Assert.True(Box(stage) is null, $"a box is drawn with the pointer {where}");
                Assert.Equal(6, stage.Chart.Surface!.Panes[0].Title!.Runs.Count);
            }

            Assert.True(stage.Room > 8, "the chart has no room right of its newest bar");
        });
    }

    [Fact]
    public void While_a_replay_steps_under_a_still_pointer_the_box_reads_the_bar_now_under_it()
    {
        OnThePlatform("replay", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            AddTheIndicators(stage);
            stage.Click(workspace.CrosshairButton);
            stage.Click(workspace.ReplayPlayButton);
            Point pointer = stage.InPlot(0.5, 0.6);
            stage.Move(pointer);
            var read = new HashSet<string>();
            foreach (int pulses in new[] { 1, 9, 50 })
            {
                stage.Pulse(pulses);
                DataBoxSurface box = Box(stage)!;
                int bar = stage.Chart.Surface!.Crosshair!.Bar!.Value;
                Bar now = stage.Session.Bars[bar];
                Assert.Equal(new[] { "O " + Four(now.Open), "H " + Four(now.High), "L " + Four(now.Low), "C " + Four(now.Close) }, Texts(box.Rows[1]));
                Assert.StartsWith(AxisLayout.FormatShortDateTime(now.Time) + " · ", box.Rows[0][0].Text);
                read.Add(box.Rows[0][0].Text);
            }

            Assert.Equal(3, read.Count);

            // Paused, the step key moves the chart a bar at a time under the still pointer.
            stage.Chart.Focus();
            stage.Key(PhysicalKey.F5);
            Assert.False(stage.Session.Replay.IsPlaying);
            foreach (int step in new[] { 1, 2, 3 })
            {
                stage.Key(PhysicalKey.F6);
                read.Add(ReadsTheBarUnderTheCrosshair(stage).Text);
                Assert.Equal(3 + step, read.Count);
            }
        });
    }

    [Fact]
    public void Keys_that_move_the_chart_under_a_still_pointer_leave_the_box_reading_the_bar_now_under_it()
    {
        OnThePlatform("keys", stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            stage.Move(stage.InPlot(0.3, 0.6));
            stage.Chart.Focus();
            var read = new HashSet<int> { ReadsTheBarUnderTheCrosshair(stage).Bar };
            foreach (int press in new[] { 1, 2 })
            {
                stage.Key(PhysicalKey.Equal, RawInputModifiers.Control);
                read.Add(ReadsTheBarUnderTheCrosshair(stage).Bar);
                Assert.True(read.Count == press + 1, $"zoom in {press} left the same bar under the pointer");
            }

            // Dragged back to older bars, End brings the newest in under the still pointer.
            stage.Drag(stage.InPlot(0.3, 0.6), stage.InPlot(0.7, 0.6));
            stage.Move(stage.InPlot(0.3, 0.6));
            int dragged = ReadsTheBarUnderTheCrosshair(stage).Bar;
            stage.Chart.Focus();
            stage.Key(PhysicalKey.End);
            Assert.NotEqual(dragged, ReadsTheBarUnderTheCrosshair(stage).Bar);
        });
    }

    [Fact]
    public void The_switches_act_at_once_with_the_pointer_still_on_the_chart()
    {
        OnThePlatform("at-once", stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            stage.Move(stage.InPlot(0.6, 0.6));
            Assert.NotNull(Box(stage));

            ByTheMenuKeys(stage, DataBoxItem);
            Assert.True(stage.Chart.Surface!.Crosshair?.Bar is not null, "the crosshair left the still pointer");
            Assert.False(stage.Workspace.Editor.DataBox);
            Assert.Null(Box(stage));
            Assert.Contains(stage.Chart.Surface!.Panes[1].Title!.Runs, run => run.Colour is not null);

            ByTheMenuKeys(stage, DataBoxItem);
            Assert.True(stage.Workspace.Editor.DataBox);
            Assert.NotNull(Box(stage));
            Assert.DoesNotContain(stage.Chart.Surface!.Panes[1].Title!.Runs, run => run.Colour is not null);

            ByTheMenuKeys(stage, CrosshairItem);
            Assert.False(stage.Session.View.CrosshairVisible);
            Assert.Null(Box(stage));
            Assert.Contains(stage.Chart.Surface!.Panes[1].Title!.Runs, run => run.Colour is not null);
        });
    }

    [Fact]
    public void After_each_notch_of_a_zoom_by_the_wheel_every_column_of_the_plot_over_a_bar_has_the_box_the_tag_and_the_titles_on_that_bar()
    {
        OnThePlatform("wheel-columns", stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            var missed = new List<string>();
            int swept = 0;
            for (int notch = 1; notch <= 2; notch++)
            {
                Point over = stage.InPlot(0.5, 0.5);
                stage.Move(over);
                stage.Window.MouseWheel(over, new Vector(0, 1), RawInputModifiers.Control);
                stage.Settle();
                Rect plot = stage.Plot;
                for (int x = (int)Math.Ceiling(plot.X); x < (int)Math.Floor(plot.Right); x++)
                {
                    stage.Move(new Point(x, over.Y));
                    ChartSurface surface = stage.Chart.Surface!;
                    if (surface.Crosshair?.Bar is not int bar)
                    {
                        continue;
                    }

                    swept++;
                    string time = AxisLayout.FormatShortDateTime(stage.Session.Bars[bar].Time);
                    DataBoxSurface? box = surface.DataBox;
                    if (stage.Session.PointedBar != bar || surface.Crosshair.TimeTag?.Text != time || box is null || !box.Rows[0][0].Text.StartsWith(time + " · ", StringComparison.Ordinal))
                    {
                        missed.Add($"notch {notch}, x {x}: the tag reads {surface.Crosshair.TimeTag?.Text}, the titles bar {stage.Session.PointedBar?.ToString(CultureInfo.InvariantCulture) ?? "none"}, the box {box?.Rows[0][0].Text ?? "none"}");
                    }
                }
            }

            Assert.True(swept > 1500, $"only {swept} columns over a bar were swept");
            Assert.True(missed.Count == 0, $"{missed.Count} of {swept} columns: " + string.Join("; ", missed.Take(4)));
        });
    }

    // F10 takes the keys to File; View is the next, and its items are Scheme, Crosshair and Data box.
    private static void ByTheMenuKeys(WindowStage stage, int item)
    {
        stage.Chart.Focus();
        stage.Key(PhysicalKey.F10);
        stage.Key(PhysicalKey.ArrowRight);
        stage.Key(PhysicalKey.ArrowDown);
        for (int down = 0; down < item; down++)
        {
            stage.Key(PhysicalKey.ArrowDown);
        }

        stage.Key(PhysicalKey.Enter);
    }

    private static (int Bar, string Text) ReadsTheBarUnderTheCrosshair(WindowStage stage)
    {
        DataBoxSurface box = Box(stage)!;
        int bar = stage.Chart.Surface!.Crosshair!.Bar!.Value;
        Bar now = stage.Session.Bars[bar];
        Assert.Equal(new[] { "O " + Four(now.Open), "H " + Four(now.High), "L " + Four(now.Low), "C " + Four(now.Close) }, Texts(box.Rows[1]));
        Assert.StartsWith(AxisLayout.FormatShortDateTime(now.Time) + " · ", box.Rows[0][0].Text);
        return (bar, box.Rows[0][0].Text);
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(800, 600)]
    public void On_every_scheme_the_box_draws_under_no_control_reads_and_cuts_no_value(int width, int height)
    {
        OnThePlatform($"schemes-{width}", stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            foreach (AppearanceScheme scheme in Enum.GetValues<AppearanceScheme>().Where(scheme => scheme != AppearanceScheme.Custom))
            {
                stage.ChooseFromMenu("View", "Scheme", ReadoutText.Words(scheme.ToString()));
                Assert.Equal(scheme, stage.Session.View.Scheme);
                stage.Move(stage.InPlot(0.6, 0.6));
                TheBoxReadsWhole(stage, Box(stage)!, $"{width} wide on {scheme}");
                if (scheme is AppearanceScheme.DarkNatural or AppearanceScheme.TradeWhite)
                {
                    stage.Shot(scheme.ToString());
                }
            }
        }, width, height);
    }

    [Fact]
    public void View_data_box_switches_the_box_and_the_choice_is_there_when_the_window_opens_again()
    {
        WindowStage.RunTrader("databox-switched-off", _folder, stage =>
        {
            AddTheIndicators(stage);
            stage.Click(stage.Workspace.CrosshairButton);
            stage.Move(stage.InPlot(0.6, 0.6));
            Assert.NotNull(Box(stage));

            MenuItem item = stage.ChooseFromMenu("View", "Data box");
            Assert.False(item.IsChecked);
            Assert.False(stage.Workspace.Editor.DataBox);
            stage.Move(stage.InPlot(0.6, 0.6));
            Assert.Null(Box(stage));

            ChartSurface surface = stage.Chart.Surface!;
            Assert.Equal(surface.Crosshair!.TimeTag!.Text, surface.Panes[0].Title!.Runs[1].Text);
            Assert.Contains(surface.Panes[1].Title!.Runs, run => run.Colour is not null);
            stage.Shot("switched-off");

            // The choice is the workspace's: another symbol's chart takes it too.
            stage.ChooseSymbol(Symbol.EURUSD);
            AnalysisSession other = stage.Workspace.Editor.Session!;
            Assert.NotSame(stage.Session, other);
            Assert.False(other.DataBox);
            stage.ChooseSymbol(Symbol.GBPUSD);
        });

        Assert.Contains("\"dataBox\": false", File.ReadAllText(Path.Combine(_folder, SettingsFile.Name)));

        WindowStage.RunTrader("databox-opened-again", _folder, stage =>
        {
            Assert.False(stage.Workspace.Editor.DataBox);
            Assert.True(stage.Session.View.CrosshairVisible);
            stage.Move(stage.InPlot(0.6, 0.6));
            Assert.Null(Box(stage));

            MenuItem item = stage.ChooseFromMenu("View", "Data box");
            Assert.True(item.IsChecked);
            stage.Move(stage.InPlot(0.6, 0.6));
            Assert.NotNull(Box(stage));
        });

        Assert.Contains("\"dataBox\": true", File.ReadAllText(Path.Combine(_folder, SettingsFile.Name)));
    }
}
