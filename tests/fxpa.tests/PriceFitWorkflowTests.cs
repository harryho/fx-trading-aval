using System;
using System.Collections.Generic;
using Avalonia;
using Fxpa.App;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The prices the chart shows while a line the trader drew runs out of
/// its side, as the trader works it in the window: the line is drawn by clicks
/// on the whole history, a replay is played, paused and stepped, and
/// the chart is given other heights and widths by its bars and by the
/// window. What is read back is what the trader would see: prices and a grid
/// from the plot's top to its bottom, the line as far as the plot's
/// side, and a frame that is the one a paint of the whole chart gives.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class PriceFitWorkflowTests
{
    /// <summary>The line's two ends: a bar and a price each. The second is among the last day's bars, over every price before them.</summary>
    private static readonly (int Bar, float Price) From = (2632, 1.5525f);

    private static readonly (int Bar, float Price) To = (3124, 1.5655f);

    private static Point OnTheWindow(WindowStage stage, (int Bar, float Price) place)
    {
        ChartViewState view = stage.Session.View;
        Pt pixel = view.PixelAt(new Pt(place.Bar * view.Pitch, place.Price));
        Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
        return new Point(Math.Round(origin.X + pixel.X), Math.Round(origin.Y + pixel.Y));
    }

    /// <summary>Where the price plot and the pane under it stand in the chart: the same at every size.</summary>
    private static (float Top, float Under, float Foot) Margins(WindowStage stage)
    {
        stage.Settle();
        IReadOnlyList<PaneSurface> panes = stage.Chart.Surface!.Panes;
        return (
            panes[0].PlotArea.Y,
            panes[1].Splitter!.Value.Y - panes[0].PlotArea.Bottom,
            (float)Math.Ceiling(stage.Chart.Bounds.Height) - panes[1].PlotArea.Bottom);
    }

    private static void AssertThePlotIsFullOfItsPrices(WindowStage stage, (float Top, float Under, float Foot) margins, string when)
    {
        Assert.Equal(margins, Margins(stage));

        ChartViewState view = stage.Session.View;
        RectF window = view.DrawingSpaceWindow();
        RectF limit = view.DisplayLimit;
        Assert.True(
            window.Top <= limit.Top + 0.00002f && window.Y >= limit.Y - 0.00002f,
            $"{when}: the plot shows prices {window.Y:0.0000} to {window.Top:0.0000}, and the chart has bars for {limit.Y:0.0000} to {limit.Top:0.0000} only");

        // The line is in view as far as the plot's right side.
        IReadOnlyList<Pt> ends = stage.Session.Drawings.Placements()[0].Points;
        float atTheSide = ends[0].Y + (ends[1].Y - ends[0].Y) * (window.Right - ends[0].X) / (ends[1].X - ends[0].X);
        Assert.True(ends[1].X > window.Right, $"{when}: the line's end is in view");
        Assert.True(atTheSide >= window.Y && atTheSide <= window.Top + 0.00002f, $"{when}: the line leaves the plot by its top");

        // The grid's dashes cross the plot's first rows and its last.
        Rect plot = stage.PanePlot(0);
        string grid = view.Appearance.Palette.GridColour;
        Assert.True(stage.Pixels(new Rect(plot.X, plot.Y + 1, plot.Width, 12), grid) > 0, $"{when}: no grid in the plot's first rows");
        Assert.True(stage.Pixels(new Rect(plot.X, plot.Bottom - 13, plot.Width, 12), grid) > 0, $"{when}: no grid in the plot's last rows");

        Rect chart = stage.Placed(stage.Chart);
        int[] shown = stage.Snapshot(chart);
        stage.Chart.Refresh();
        Assert.True(shown.AsSpan().SequenceEqual(stage.Snapshot(chart)), $"{when}: the frame shown is not the one a whole paint gives");
    }

    private static void DragTheTabsHandleTo(WindowStage stage, double row)
    {
        Point handle = stage.Centre(stage.Workspace.TabsHandle);
        stage.Drag(handle, new Point(handle.X, row));
    }

    private static void DragThePaneBarBy(WindowStage stage, double rows)
    {
        stage.Settle();
        Fxpa.Core.Charting.PixelRect bar = stage.Chart.Surface!.Panes[1].Splitter!.Value;
        Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
        var grip = new Point(Math.Round(origin.X + bar.X + bar.Width / 2), Math.Round(origin.Y + bar.Y + bar.Height / 2));
        stage.Drag(grip, new Point(grip.X, grip.Y + rows));
    }

    [Theory]
    [InlineData(1280, 760, true)]
    [InlineData(1280, 760, false)]
    [InlineData(2540, 1300, true)]
    [InlineData(2540, 1300, false)]
    public void A_line_that_runs_on_past_a_replays_newest_bar_leaves_no_empty_plot_over_the_bars_at_any_size_of_the_chart(
        int width, int height, bool shift)
    {
        WindowStage.Run($"line-{width}-{(shift ? "shift" : "noshift")}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "MacdExt");
            stage.Settle();
            if (!shift)
            {
                stage.ChooseFromMenu("Chart", "Chart shift");
            }

            Assert.Equal(shift, workspace.Editor.ChartShift);

            stage.Click(workspace.ToolButton(DrawingKind.Segment));
            Point to = OnTheWindow(stage, To);
            stage.Click(OnTheWindow(stage, From));
            stage.Move(to);
            stage.Click(to);
            Assert.Single(stage.Session.Drawings.Placements());
            stage.Shot("line-drawn");

            // Playing: the newest bar is followed, a bar at a time.
            stage.Click(workspace.ReplayPlayButton);
            Assert.True(stage.Session.Replay.IsPlaying);
            (float Top, float Under, float Foot) margins = Margins(stage);
            AssertThePlotIsFullOfItsPrices(stage, margins, "the replay started");
            stage.Shot("replay-started");
            Assert.True(stage.Pulse(4) > 0);
            AssertThePlotIsFullOfItsPrices(stage, margins, "bars played");

            double tabs = stage.Centre(workspace.TabsHandle).Y;
            DragTheTabsHandleTo(stage, tabs - (6 * ReadingPanel.RowStep));
            Assert.True(stage.Centre(workspace.TabsHandle).Y < tabs - ReadingPanel.RowStep, "the tabs' bar did not move");
            AssertThePlotIsFullOfItsPrices(stage, margins, "playing, the tables made taller");
            Assert.True(stage.Pulse(2) > 0);
            AssertThePlotIsFullOfItsPrices(stage, margins, "a bar played in the shorter chart");

            // Paused and stepped.
            stage.Click(workspace.ReplayPlayButton);
            Assert.True(stage.Session.Replay.IsActive && !stage.Session.Replay.IsPlaying);
            DragTheTabsHandleTo(stage, stage.Window.ClientSize.Height - 2);
            AssertThePlotIsFullOfItsPrices(stage, margins, "paused, the chart made taller");
            stage.Shot("chart-taller");

            float macd = stage.Chart.Surface!.Panes[1].PlotArea.Height;
            DragThePaneBarBy(stage, -90);
            Assert.True(stage.Chart.Surface!.Panes[1].PlotArea.Height > macd + 60, "the pane's bar did not move");
            AssertThePlotIsFullOfItsPrices(stage, margins, "the indicator's pane made taller");
            DragThePaneBarBy(stage, 150);
            Assert.True(stage.Chart.Surface!.Panes[1].PlotArea.Height < macd, "the pane's bar did not move back");
            AssertThePlotIsFullOfItsPrices(stage, margins, "the price pane made taller");
            stage.Shot("price-pane-taller");

            stage.Click(workspace.ReplayStepButton);
            AssertThePlotIsFullOfItsPrices(stage, margins, "stepped");

            stage.Resize(width - 260, height - 150);
            AssertThePlotIsFullOfItsPrices(stage, margins, "the window made smaller");
            stage.Resize(width, height);
            AssertThePlotIsFullOfItsPrices(stage, margins, "the window made larger");
            stage.Shot("window-larger");
        }, width, height);
    }
}
