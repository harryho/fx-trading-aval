using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The crosshair as the trader uses it in the window with the data box
/// switched off: switched on from the tool row, it follows the pointer
/// through every pane and tags the price and the time on the axes. The
/// bar under it is read in the panes' titles, and nothing is drawn over
/// the bars beside the pointer.
/// </summary>
public class CrosshairWorkflowTests
{
    private static void OnThePlatform(string shots, Action<WindowStage> work, int width = 1280, int height = 760)
        => WindowStage.Run("crosshair-" + shots, stage =>
        {
            stage.ChooseFromMenu("View", "Data box");
            Assert.False(stage.Workspace.Editor.DataBox);
            work(stage);
        }, width, height);

    private static CrosshairSurface? Drawn(WindowStage stage)
    {
        stage.Settle();
        return stage.Chart.Surface!.Crosshair;
    }

    /// <summary>The window point over a pixel of the chart.</summary>
    private static Point OnTheWindow(WindowStage stage, float x, float y)
    {
        Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
        return new Point(origin.X + x, origin.Y + y);
    }

    private static Rect OnTheWindow(WindowStage stage, Fxpa.Core.Charting.PixelRect area)
    {
        Point corner = OnTheWindow(stage, area.X, area.Y);
        return new Rect(corner.X, corner.Y, area.Width, area.Height);
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(800, 600)]
    public void The_crosshair_runs_through_every_pane_and_tags_the_axes_and_the_titles_read_the_bar_under_it(int width, int height)
    {
        OnThePlatform($"readout-{width}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, workspace, "MACD");
            stage.Settle();

            // Off, there is no crosshair, whatever the pointer does.
            stage.Move(stage.InPlot(0.4, 0.4));
            Assert.Null(Drawn(stage));

            // On, with the pointer still on its button: the crosshair is
            // where the pointer is, and the pointer is not on the chart.
            stage.Click(workspace.CrosshairButton);
            Assert.True(stage.Session.View.CrosshairVisible);
            Assert.Null(Drawn(stage));
            Point pointer = stage.InPlot(0.4, 0.4);
            stage.Move(pointer);
            CrosshairSurface crosshair = Drawn(stage)!;
            string ink = stage.Session.View.Appearance.Palette.AxisLabelColour;
            int[] withTheCrosshair = stage.Snapshot(stage.Plot);

            // The upright line runs down all three panes.
            for (int pane = 0; pane < 3; pane++)
            {
                Rect plot = stage.PanePlot(pane);
                Assert.True(
                    stage.Pixels(new Rect(pointer.X - 1, plot.Y, 3, plot.Height), ink) > plot.Height * 0.6,
                    $"{width} wide: the upright line is not drawn down pane {pane}");
            }

            // The price pane's title reads the bar under the pointer,
            // and the tags say the same time and write a price to the
            // same places: four for the pound.
            int bar = stage.Session.PointedBar!.Value;
            Fxpa.Core.Data.Bar read = stage.Session.Bars[bar];
            IReadOnlyList<TitleRun> title = stage.Chart.Surface!.Panes[0].Title!.Runs;
            Assert.Equal(AxisLayout.FormatShortDateTime(read.Time), title[1].Text);
            Assert.Equal("O " + read.Open.ToString("0.0000", CultureInfo.InvariantCulture), title[2].Text);
            Assert.Equal("C " + read.Close.ToString("0.0000", CultureInfo.InvariantCulture), title[5].Text);
            Assert.Equal(title[1].Text, crosshair.TimeTag!.Text);
            Assert.Matches(@"^1\.5\d{3}$", crosshair.ValueTag!.Text);
            Rect valuePlate = OnTheWindow(stage, crosshair.ValueTag.Plate);
            Rect timePlate = OnTheWindow(stage, crosshair.TimeTag.Plate);
            string plate = stage.Session.View.Appearance.Palette.TitleColour;
            Assert.True(stage.Pixels(valuePlate, plate) > valuePlate.Width * valuePlate.Height * 0.5, "the price's tag is not painted");
            Assert.True(stage.Pixels(timePlate, plate) > timePlate.Width * timePlate.Height * 0.5, "the time's tag is not painted");
            Assert.True(valuePlate.Right <= stage.Plot.X, "the price's tag covers the plot");
            Assert.True(timePlate.Y >= stage.Plot.Bottom, "the time's tag covers the plot");

            // Each indicator's value on that bar is in its own pane's
            // title, on the screen in its line's colour.
            IReadOnlyList<PaneTitle> readTitles = stage.Session.PaneTitles();
            for (int pane = 1; pane < 3; pane++)
            {
                Rect plot = stage.PanePlot(pane);
                PaneTitle drawn = stage.Chart.Surface!.Panes[pane].Title!;
                Assert.Equal(readTitles[pane].Runs.Select(run => run.Text), drawn.Runs.Select(run => run.Text));
                Assert.All(drawn.Runs.Where(run => run.Colour is not null), run => Assert.True(
                    stage.Pixels(new Rect(plot.X, plot.Y, plot.Width, 20), run.Colour!) > 3,
                    $"{run.Text} is not written in {run.Colour} in pane {pane}'s title"));
            }

            Assert.Equal(4, readTitles.Skip(1).SelectMany(found => found.Runs).Count(run => run.Colour is not null));

            // No run of a title ends under its pane's close mark, and
            // the mark is as clear over a long title as over a short one.
            TitlesStandClearOfTheirCloseMarks(stage, width);
            PaneSurface macd = stage.Chart.Surface!.Panes[2];
            double[] values = stage.Session.Panes[1].Indicators[0].Outputs.Select(output => output.Values[bar]).ToArray();
            if (width == 800)
            {
                // Too narrow for the lines' names: every value stays, whole, beside its colour mark.
                Assert.Equal(
                    new[] { "FXPA MACD (12, 26, 9)" }.Concat(values.Select(value => ReadoutText.Value(value))),
                    macd.TitleDrawn.Select(run => run.Text));
            }
            else
            {
                Assert.Equal(macd.Title!.Runs.Select(run => run.Text), macd.TitleDrawn.Select(run => run.Text));
            }

            Assert.Equal(3, macd.TitleDrawn.Count(run => run.Colour is not null));
            stage.Shot("over-the-prices");

            // Another bar under the pointer, and the titles and the tag read that one.
            stage.Move(new Point(pointer.X - 120, pointer.Y));
            Assert.NotEqual(bar, stage.Session.PointedBar);
            string earlier = AxisLayout.FormatShortDateTime(stage.Session.Bars[stage.Session.PointedBar!.Value].Time);
            Assert.Equal(earlier, Drawn(stage)!.TimeTag!.Text);
            Assert.Equal(earlier, stage.Chart.Surface!.Panes[0].Title!.Runs[1].Text);
            stage.Move(pointer);

            // Over the RSI the level line and the tag are the RSI's own.
            Rect rsi = stage.PanePlot(1);
            stage.Move(new Point(pointer.X, rsi.Y + (rsi.Height / 2)));
            crosshair = Drawn(stage)!;
            Assert.Equal(1, crosshair.Pane);
            Assert.InRange(float.Parse(crosshair.ValueTag!.Text, CultureInfo.InvariantCulture), 0f, 100f);
            Assert.Equal(bar, crosshair.Bar);
            Assert.Equal(title[1].Text, crosshair.TimeTag!.Text);
            stage.Shot("over-the-rsi");

            // At the newest bar, low in the last pane, the line still
            // runs up through the prices and the time is the newest bar's.
            Rect last = stage.PanePlot(2);
            ChartViewState view = stage.Session.View;
            float newest = view.PixelAt(new Pt((stage.Session.Bars.Count - 0.5f) * view.Pitch, 0f)).X;
            Point corner = OnTheWindow(stage, newest, 0);
            corner = new Point(corner.X, last.Bottom - 6);
            stage.Move(corner);
            crosshair = Drawn(stage)!;
            Assert.Equal(2, crosshair.Pane);
            Assert.Equal(stage.Session.Bars.Count - 1, crosshair.Bar);
            Assert.Equal(AxisLayout.FormatShortDateTime(stage.Session.Bars[^1].Time), crosshair.TimeTag!.Text);
            Assert.True(
                stage.Pixels(new Rect(corner.X - 1, stage.Plot.Y, 3, stage.Plot.Height), ink) > stage.Plot.Height * 0.6,
                "the upright line at the newest bar is not drawn up through the prices");
            stage.Shot("at-the-newest-bar");

            // In the room right of the newest bar there is no bar to read.
            stage.Move(new Point(stage.Plot.Right - 8, stage.Plot.Y + 60));
            crosshair = Drawn(stage)!;
            Assert.Null(crosshair.TimeTag);
            Assert.NotNull(crosshair.ValueTag);

            // The pointer taken off the chart takes the crosshair with it.
            stage.Move(pointer);
            Assert.NotNull(Drawn(stage));
            stage.Move(new Point(stage.Window.ClientSize.Width / 2, stage.Window.ClientSize.Height - 6));
            Assert.Null(Drawn(stage));
            stage.Shot("pointer-off-the-chart");
            stage.Move(pointer);
            Assert.NotNull(Drawn(stage));

            // Switched off from the View menu, it is gone. With the
            // pointer where it was, the prices' plot differs from the
            // one with the crosshair on by the two lines and by nothing
            // else: no box stands over the bars beside the pointer.
            stage.ChooseFromMenu("View", "Crosshair");
            stage.Move(pointer);
            Assert.Null(Drawn(stage));
            int[] withoutIt = stage.Snapshot(stage.Plot);
            int across = (int)Math.Floor(stage.Plot.Right) - (int)Math.Ceiling(stage.Plot.X);
            int lineColumn = (int)Math.Round(pointer.X - Math.Ceiling(stage.Plot.X));
            int lineRow = (int)Math.Round(pointer.Y - Math.Ceiling(stage.Plot.Y));
            int beside = 0;
            int onTheLines = 0;
            for (int at = 0; at < withoutIt.Length; at++)
            {
                if (withoutIt[at] == withTheCrosshair[at])
                {
                    continue;
                }

                if (Math.Abs((at % across) - lineColumn) <= 1 || Math.Abs((at / across) - lineRow) <= 1)
                {
                    onTheLines++;
                }
                else
                {
                    beside++;
                }
            }

            Assert.True(onTheLines > stage.Plot.Width * 0.6, "the frame taken with the crosshair on has no lines in it");
            Assert.Equal(0, beside);
        }, width, height);
    }

    /// <summary>
    /// Every drawn run of every pane's title ends left of the pane's
    /// close mark, and on the screen the mark's square holds as much of
    /// the titles' ink over each pane: the mark's own two strokes.
    /// </summary>
    private static void TitlesStandClearOfTheirCloseMarks(WindowStage stage, int width)
    {
        ChartSurface surface = stage.Chart.Surface!;
        string ink = stage.Session.View.Appearance.Palette.TitleColour;
        var inTheMark = new List<int>();
        for (int pane = 0; pane < surface.Panes.Count; pane++)
        {
            PaneSurface drawn = surface.Panes[pane];
            float room = PaneTitles.RoomRight(drawn.PlotArea, drawn.CloseBox);
            Assert.NotEmpty(drawn.TitleDrawn);
            Assert.All(drawn.TitleDrawn, run => Assert.True(
                run.Right <= room,
                $"{width} wide, pane {pane}: \"{run.Text}\" ends at {run.Right}, past its room's end at {room}"));
            if (drawn.CloseBox is { } box)
            {
                Assert.True(room < box.X);
                inTheMark.Add(stage.Pixels(OnTheWindow(stage, box), ink));
            }
        }

        Assert.True(inTheMark.Count >= 2 && inTheMark[0] > 0, "no close mark is drawn");
        Assert.All(inTheMark, count => Assert.Equal(inTheMark[0], count));
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(800, 600)]
    public void While_a_replay_plays_under_a_still_pointer_the_crosshair_stays_at_the_pointer_and_reads_the_bar_under_it(int width, int height)
    {
        OnThePlatform($"replay-{width}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, workspace, "MACD");
            stage.Settle();
            stage.Click(workspace.CrosshairButton);
            stage.Click(workspace.ReplayPlayButton);
            stage.Settle();
            string ink = stage.Session.View.Appearance.Palette.AxisLabelColour;
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;

            // The pointer comes to rest over the RSI and does not move again.
            Rect rsi = stage.PanePlot(1);
            var pointer = new Point(Math.Round(rsi.X + (rsi.Width * 0.5)), Math.Round(rsi.Y + (rsi.Height * 0.5)));
            var onTheChart = new Pt((float)(pointer.X - origin.X), (float)(pointer.Y - origin.Y));
            stage.Move(pointer);
            CrosshairSurface atRest = Drawn(stage)!;
            Assert.Equal(onTheChart, atRest.Pixel);
            int first = atRest.Bar!.Value;
            int bars = stage.Session.Bars.Count;
            var pointed = new List<int> { first };

            foreach (int pulses in new[] { 1, 9, 50 })
            {
                stage.Pulse(pulses);
                CrosshairSurface crosshair = Drawn(stage)!;
                ChartSurface surface = stage.Chart.Surface!;
                string when = $"{width} wide, {pulses} more pulses";

                // The lines are where the pointer is: bars that arrive move the bars, not the crosshair.
                Assert.Equal(onTheChart, crosshair.Pixel);
                Assert.Equal(1, crosshair.Pane);
                for (int pane = 0; pane < 3; pane++)
                {
                    Rect plot = stage.PanePlot(pane);
                    Assert.True(
                        stage.Pixels(new Rect(pointer.X - 1, plot.Y, 3, plot.Height), ink) > plot.Height * 0.6,
                        $"{when}: the upright line is not at the pointer in pane {pane}");
                }

                rsi = stage.PanePlot(1);
                Assert.True(
                    stage.Pixels(new Rect(rsi.X, pointer.Y - 1, rsi.Width, 3), ink) > rsi.Width * 0.6,
                    $"{when}: the level line is not at the pointer's height");

                // The level is the RSI's own scale at the pointer's row, whatever the prices' scale has done.
                Assert.Equal(ReadoutText.Value(CrosshairLayout.ValueAt(surface.Panes[1], onTheChart.Y)), crosshair.ValueTag!.Text);
                Assert.InRange(float.Parse(crosshair.ValueTag.Text, CultureInfo.InvariantCulture), 0f, 100f);
                Assert.InRange(onTheChart.Y, crosshair.ValueTag.Plate.Y, crosshair.ValueTag.Plate.Bottom);

                // The titles and the time's tag read the bar now under the pointer.
                int bar = crosshair.Bar!.Value;
                pointed.Add(bar);
                Assert.Equal(bar, stage.Session.PointedBar);
                string time = AxisLayout.FormatShortDateTime(stage.Session.Bars[bar].Time);
                Assert.Equal(time, crosshair.TimeTag!.Text);
                Assert.Equal(time, surface.Panes[0].Title!.Runs[1].Text);
                Assert.Equal(time, surface.Panes[0].TitleDrawn[1].Text);
                double value = stage.Session.Panes[0].Indicators[0].Outputs[0].Values[bar];
                Assert.Equal(ReadoutText.Value(value), surface.Panes[1].Title!.Runs[1].Text);
                Assert.Equal(pointer.X, OnTheWindow(stage, crosshair.TimeTag.Plate).Center.X, 1);
            }

            // Bars came in, the view followed them, and so the bar under the still pointer is a later one.
            Assert.True(stage.Session.Bars.Count >= bars + 10, "the replay brought no bars");
            Assert.True(pointed[^1] > first, $"the bar under the still pointer stayed {first} while {stage.Session.Bars.Count - bars} bars came in");
            Assert.Equal(pointed.Order(), pointed);
            TitlesStandClearOfTheirCloseMarks(stage, width);
            stage.Shot("parked-over-the-rsi");

            // Paused, the crosshair still follows the pointer, and playing again it stays with it.
            stage.Click(workspace.ReplayPlayButton);
            stage.Move(pointer);
            Assert.Equal(onTheChart, Drawn(stage)!.Pixel);
        }, width, height);
    }

    [Fact]
    public void Between_the_plots_the_upright_line_stays_and_beside_them_there_is_no_crosshair()
    {
        OnThePlatform("off-the-plots", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            stage.Settle();
            string ink = stage.Session.View.Appearance.Palette.AxisLabelColour;
            string plate = stage.Session.View.Appearance.Palette.TitleColour;
            string newest = AxisLayout.FormatShortDateTime(stage.Session.Bars[^1].Time);
            Point inside = stage.InPlot(0.4, 0.4);
            Rect prices = stage.PanePlot(0);
            Rect rsi = stage.PanePlot(1);
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            string Time() => stage.Chart.Surface!.Panes[0].Title!.Runs[1].Text;
            int Upright(double column) => stage.Pixels(new Rect(column - 1, rsi.Y + 24, 3, rsi.Height - 28), ink);

            // The two margins as they are with no value's tag in them:
            // on this scheme the axis's own figures are the plate's colour.
            int InTheMargins() => stage.Pixels(new Rect(origin.X, prices.Y, prices.X - origin.X - 1, prices.Height), plate)
                                  + stage.Pixels(new Rect(origin.X, rsi.Y, rsi.X - origin.X - 1, rsi.Height), plate);
            stage.Move(inside);
            stage.Settle();
            int bare = InTheMargins();
            stage.Click(workspace.CrosshairButton);

            void ThereIsOne()
            {
                stage.Move(inside);
                CrosshairSurface crosshair = Drawn(stage)!;
                Assert.NotNull(crosshair.TimeTag);
                Assert.NotNull(crosshair.ValueTag);
                Assert.True(InTheMargins() > bare + 100, "the value's tag is not drawn in the margin");
                Assert.NotEqual(newest, Time());
                Assert.True(stage.Pixels(new Rect(inside.X - 1, rsi.Y, 3, rsi.Height), ink) > rsi.Height * 0.6);
            }

            void TheUprightLineStays(string where, Point at)
            {
                stage.Move(at);
                CrosshairSurface? crosshair = Drawn(stage);
                Assert.True(crosshair is not null, $"no crosshair is drawn with the pointer {where}");

                // The line down every pane at the pointer's column, and the time's tag under the prices.
                Assert.True(Upright(at.X) > (rsi.Height - 28) * 0.6, $"with the pointer {where} no upright line stands at {at.X}");
                Assert.True(Upright(inside.X) < rsi.Height * 0.2, $"with the pointer {where} a line still stands at {inside.X}");
                Fxpa.Core.Charting.PixelRect time = crosshair!.TimeTag!.Plate;
                var timePlate = new Rect(origin.X + time.X, origin.Y + time.Y, time.Width, time.Height);
                Assert.True(stage.Pixels(timePlate, plate) > timePlate.Width * timePlate.Height * 0.5);

                // The titles read that line's bar, as the tag does.
                Assert.Equal(crosshair.Bar, stage.Session.PointedBar);
                Assert.Equal(crosshair.TimeTag.Text, Time());
                Assert.NotEqual(newest, Time());

                // No pane is pointed at: no level line, and no value's tag in either margin.
                Assert.Null(crosshair.Pane);
                Assert.Null(crosshair.ValueTag);
                Assert.All(crosshair.Lines, line => Assert.Equal(line.X1, line.X2));
                Assert.Equal(bare, InTheMargins());
            }

            void ThereIsNone(string where, Point at)
            {
                stage.Move(at);
                Assert.True(Drawn(stage) is null, $"a crosshair is drawn with the pointer {where}");
                Assert.Null(stage.Session.PointedBar);
                Assert.Equal(newest, Time());

                // Neither the line that stood at the last place inside, nor one at the pointer's column.
                foreach (double column in new[] { inside.X, at.X })
                {
                    if (column >= rsi.X + 2 && column < rsi.Right - 2)
                    {
                        Assert.True(Upright(column) < rsi.Height * 0.2, $"with the pointer {where} an upright line stands at {column}");
                    }
                }
            }

            ThereIsOne();
            var onTheTimeAxis = new Point(Math.Round(prices.X + (prices.Width * 0.7)), prices.Bottom + 8);
            TheUprightLineStays("on the time axis under the prices", onTheTimeAxis);
            stage.Shot("on-the-time-axis");
            ThereIsOne();
            ThereIsNone("in the price margin", new Point(origin.X + 10, prices.Y + (prices.Height * 0.2)));
            stage.Shot("in-the-price-margin");
            ThereIsOne();
            TheUprightLineStays("on the bar between the two panes", new Point(Math.Round(prices.X + (prices.Width * 0.3)), rsi.Y - 3));
            ThereIsOne();
            ThereIsNone("in the RSI's margin", new Point(origin.X + 10, rsi.Y + (rsi.Height * 0.5)));
            ThereIsOne();

            // Switched off, the crosshair draws nothing there and the
            // titles read the bar at the pointer's column all the same.
            stage.Click(workspace.CrosshairButton);
            Assert.False(stage.Session.View.CrosshairVisible);
            stage.Move(inside);
            stage.Move(onTheTimeAxis);
            Assert.Null(Drawn(stage));
            Assert.NotNull(stage.Session.PointedBar);
            Assert.NotEqual(newest, Time());
            Assert.True(Upright(onTheTimeAxis.X) < rsi.Height * 0.2);
            stage.Move(new Point(origin.X + 10, prices.Y + (prices.Height * 0.2)));
            Assert.Null(stage.Session.PointedBar);
            Assert.Equal(newest, Time());
        });
    }

    [Fact]
    public void A_drag_carried_off_the_chart_takes_the_crosshair_and_the_titles_bar_with_it()
    {
        OnThePlatform("dragged-off", stage =>
        {
            stage.Click(stage.Workspace.CrosshairButton);
            string newest = AxisLayout.FormatShortDateTime(stage.Session.Bars[^1].Time);
            string Time() => stage.Chart.Surface!.Panes[0].Title!.Runs[1].Text;
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            Point from = stage.InPlot(0.4, 0.4);

            // The button held, the pointer goes up over the toolbar: the
            // chart still hears it, between the plots' edges and off the chart.
            stage.Move(from);
            Assert.NotNull(Drawn(stage));
            stage.Window.MouseDown(from, MouseButton.Left);
            var above = new Point(from.X + 30, origin.Y - 12);
            stage.Move(new Point(from.X + 15, from.Y - 40));
            stage.Move(above);
            Assert.True(Drawn(stage) is null, "a crosshair is drawn with the pointer carried off the chart");
            Assert.Null(stage.Session.PointedBar);
            Assert.Equal(newest, Time());

            // Carried back, the crosshair and its bar are back with it.
            var back = new Point(from.X + 30, from.Y);
            stage.Move(back);
            CrosshairSurface crosshair = Drawn(stage)!;
            Assert.NotNull(crosshair);
            Assert.Equal(crosshair.Bar, stage.Session.PointedBar);
            Assert.Equal(crosshair.TimeTag!.Text, Time());
            stage.Window.MouseUp(back, MouseButton.Left);
            stage.Settle();
        });
    }

    [Fact]
    public void Two_drags_from_one_spot_are_no_double_click_and_leave_the_crosshair_as_it_was()
    {
        OnThePlatform("drags", stage =>
        {
            Assert.False(stage.Session.View.CrosshairVisible);
            Point from = stage.InPlot(0.5, 0.5);
            var to = new Point(from.X + 60, from.Y);

            // The first drag pans. The second starts on the same spot
            // inside the platform's double-click time, which the stage
            // makes sure of on any host: the platform counts its press two.
            float pan = stage.Session.View.ViewPan;
            stage.Drag(from, to);
            float afterOne = stage.Session.View.ViewPan;
            Assert.NotEqual(pan, afterOne);
            for (int again = 0; again < 3; again++)
            {
                WindowStage.CountTheNextPressWithTheLast(stage.Window);
                float before = stage.Session.View.ViewPan;
                stage.Drag(from, to);
                Assert.False(stage.Session.View.CrosshairVisible, $"drag {again + 2} from one spot switched the crosshair on");
                Assert.False(workspace(stage).CrosshairButton.IsChecked);
                Assert.NotEqual(before, stage.Session.View.ViewPan);
            }

            // A press and release on that spot straight after a drag is one click, not the second of two.
            WindowStage.CountTheNextPressWithTheLast(stage.Window);
            stage.Click(from);
            Assert.False(stage.Session.View.CrosshairVisible);

            // Two clicks on one spot are a double-click still, and switch it on and off.
            stage.DoubleClick(from);
            Assert.True(stage.Session.View.CrosshairVisible);
            Assert.True(workspace(stage).CrosshairButton.IsChecked);
            stage.DoubleClick(from);
            Assert.False(stage.Session.View.CrosshairVisible);

            // A hand that shakes a pixel between press and release has still clicked.
            WindowStage.ForgetTheLastPress(stage.Window);
            stage.Move(from);
            stage.Window.MouseDown(from, MouseButton.Left);
            stage.Move(new Point(from.X + 1, from.Y + 1));
            stage.Window.MouseUp(new Point(from.X + 1, from.Y + 1), MouseButton.Left);
            WindowStage.CountTheNextPressWithTheLast(stage.Window);
            stage.Window.MouseDown(from, MouseButton.Left);
            stage.Window.MouseUp(from, MouseButton.Left);
            stage.Settle();
            Assert.True(stage.Session.View.CrosshairVisible, "a double-click with a pixel's shake in it was not taken for one");

            static WorkspaceControl workspace(WindowStage on) => on.Workspace;
        });
    }

    [Fact]
    public void A_double_click_on_a_panes_close_mark_closes_the_pane_and_is_no_double_click_of_the_charts()
    {
        OnThePlatform("close-twice", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            stage.Settle();
            Point mark = OnTheWindow(stage, stage.Chart.Surface!.Panes[1].CloseBox!.Value).Center;

            // The first press closes the pane, and the second lands on the prices that took its room.
            stage.DoubleClick(mark);
            stage.Settle();

            Assert.Empty(stage.Session.Panes);
            Assert.False(stage.Session.View.CrosshairVisible, "a double-click on a close mark switched the crosshair on");
            Assert.False(stage.Workspace.CrosshairButton.IsChecked);
        });
    }

    [Fact]
    public void The_times_tag_leaves_no_half_of_an_axis_time_standing_beside_it()
    {
        OnThePlatform("time-tag", stage =>
        {
            stage.Click(stage.Workspace.CrosshairButton);
            string ink = stage.Session.View.Appearance.Palette.AxisLabelColour;
            ChartSurface before = stage.Chart.Surface!;
            PaneSurface price = before.Panes[0];
            using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, stage.Session.View.Appearance.AxisLabelFontSize);

            // A time that is drawn, well inside the plot, and the pointer over its first letters.
            XAxisTick tick = price.XTicks.First(found =>
                found.Label.Length > 0
                && found.PixelX > price.PlotArea.X + 150f
                && AxisLayout.TimeLabelFits(found.PixelX, font.MeasureText(found.Label), price.PlotArea));
            float labelWidth = font.MeasureText(tick.Label);
            Rect label = OnTheWindow(stage, new Fxpa.Core.Charting.PixelRect(tick.PixelX, tick.LabelY, labelWidth, 12f));
            stage.Move(stage.InPlot(0.05, 0.9));
            Assert.True(stage.Pixels(label, ink) > 20, "the time is not drawn before the tag comes");

            stage.Move(OnTheWindow(stage, tick.PixelX + 30f, price.PlotArea.Y + 60f));
            CrosshairSurface crosshair = Drawn(stage)!;
            Rect plate = OnTheWindow(stage, crosshair.TimeTag!.Plate);
            Assert.True(plate.X < label.Right && plate.Right > label.X, "the tag does not stand over the time");
            Assert.Contains(price.XTicks.ToList().IndexOf(tick), crosshair.TimesLeftOut);

            // What of the time stood clear of the plate is gone with the rest of it.
            if (plate.Right < label.Right)
            {
                Assert.Equal(0, stage.Pixels(new Rect(plate.Right + 1, label.Y, label.Right - plate.Right + 2, label.Height), ink));
            }

            if (plate.X > label.X + 2)
            {
                Assert.Equal(0, stage.Pixels(new Rect(label.X + 2, label.Y, plate.X - label.X - 3, label.Height), ink));
            }

            stage.Shot("over-an-axis-time");

            // The tag gone, the time is back.
            stage.Move(stage.InPlot(0.05, 0.9));
            Assert.True(stage.Pixels(label, ink) > 20, "the time did not come back when the tag left it");
        });
    }

    [Fact]
    public void On_a_light_scheme_the_lines_are_the_axes_ink_and_the_tags_read_on_plates_of_the_titles()
    {
        OnThePlatform("light", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            stage.ChooseFromMenu("View", "Scheme", "Trade white");
            stage.Click(stage.Workspace.CrosshairButton);
            Point pointer = stage.InPlot(0.5, 0.4);
            stage.Move(pointer);
            CrosshairSurface crosshair = Drawn(stage)!;
            SchemePalette palette = stage.Session.View.Appearance.Palette;

            Assert.True(ColourCode.IsLight(palette.BackgroundFill));
            Assert.True(
                stage.Pixels(new Rect(pointer.X - 1, stage.Plot.Y, 3, stage.Plot.Height), palette.AxisLabelColour) > stage.Plot.Height * 0.6,
                "the upright line is not drawn in the axes' ink");
            Rect valuePlate = OnTheWindow(stage, crosshair.ValueTag!.Plate);
            Rect timePlate = OnTheWindow(stage, crosshair.TimeTag!.Plate);
            Assert.NotEqual(palette.AxisLabelColour, palette.TitleColour);
            Assert.True(stage.Pixels(valuePlate, palette.TitleColour) > valuePlate.Width * valuePlate.Height * 0.5);
            Assert.True(stage.Pixels(timePlate, palette.TitleColour) > timePlate.Width * timePlate.Height * 0.5);
            Assert.True(
                ColourCode.Contrast(palette.SeriesFill, palette.TitleColour) >= 4.5,
                $"a tag's text is {ColourCode.Contrast(palette.SeriesFill, palette.TitleColour):0.0} to 1 on its plate");
            stage.Shot("trade-white");
        });
    }
}
