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
/// The crosshair as the trader uses it in the window: switched on from
/// the tool row, it follows the pointer through every pane and tags
/// the price and the time on the axes. The bar under it is read in the
/// panes' titles, and nothing is drawn over the bars beside the pointer.
/// </summary>
public class CrosshairWorkflowTests
{
    private static void OnThePlatform(string shots, Action<WindowStage> work, int width = 1280, int height = 760)
        => WindowStage.Run("crosshair-" + shots, work, width, height);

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
