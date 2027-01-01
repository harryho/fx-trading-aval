using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The grid and the price labels of the price plot as the trader works
/// the chart in the window: after the wheel has zoomed the prices out
/// past the bars', after a drag with the limit off has left the bars
/// behind, and through a replay with a drawing that climbs over every
/// price played. What is read back is what he would see: level lines
/// and labels from the plot's top to its bottom, and a highest price
/// that does not jump as a bar is played.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class PriceLadderWorkflowTests
{
    /// <summary>The most the plot's highest price moves as one bar is played: twenty-five pips.</summary>
    private const float MostTheTopMovesInABar = 0.0025f;

    private static Point OnTheWindow(WindowStage stage, int bar, float price)
    {
        ChartViewState view = stage.Session.View;
        Pt pixel = view.PixelAt(new Pt(bar * view.Pitch, price));
        Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
        return new Point(Math.Round(origin.X + pixel.X), Math.Round(origin.Y + pixel.Y));
    }

    private static void ZoomThePricesOut(WindowStage stage, int notches)
    {
        Point over = stage.InPlot(0.5, 0.5);
        stage.Move(over);
        for (int i = 0; i < notches; i++)
        {
            stage.Window.MouseWheel(over, new Vector(0, -1), RawInputModifiers.Shift);
        }

        stage.Settle();
    }

    /// <summary>
    /// The labels are a step apart and come within a step of the plot's
    /// two ends, and the frame has grid ink within a step of each end.
    /// With bars across the plot the upright lines put it in the very
    /// first rows and the last.
    /// </summary>
    private static void AssertTheLadderRunsThePlot(WindowStage stage, string when, bool barsInView = true)
    {
        stage.Settle();
        ChartViewState view = stage.Session.View;
        RectF window = view.DrawingSpaceWindow();
        PaneSurface pane = stage.Chart.Surface!.Panes[0];
        float[] labels = pane.YLabels.Select(label => label.Value).OrderBy(value => value).ToArray();
        Assert.True(labels.Length > 2, $"{when}: the axis has {labels.Length} labels");
        float step = labels[1] - labels[0];
        Assert.All(Enumerable.Range(1, labels.Length - 1), i => Assert.Equal(step, labels[i] - labels[i - 1], 5));
        Assert.True(
            labels[0] - window.Y <= step * 1.01f && window.Top - labels[^1] <= step * 1.01f,
            $"{when}: the labels run {labels[0]:0.0000} to {labels[^1]:0.0000} and the plot {window.Y:0.0000} to {window.Top:0.0000}");

        Rect plot = stage.PanePlot(0);
        double rows = barsInView ? 12 : Math.Ceiling(step * plot.Height / window.Height) + 2;
        string grid = view.Appearance.Palette.GridColour;
        Assert.True(stage.Pixels(new Rect(plot.X, plot.Y + 1, plot.Width, rows), grid) > 0, $"{when}: no grid in the plot's first rows");
        Assert.True(stage.Pixels(new Rect(plot.X, plot.Bottom - rows - 1, plot.Width, rows), grid) > 0, $"{when}: no grid in the plot's last rows");

        Rect chart = stage.Placed(stage.Chart);
        int[] shown = stage.Snapshot(chart);
        stage.Chart.Refresh();
        Assert.True(shown.AsSpan().SequenceEqual(stage.Snapshot(chart)), $"{when}: the frame shown is not the one a whole paint gives");
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(2540, 1300)]
    public void Prices_zoomed_out_past_the_bars_have_the_grid_and_the_labels_from_the_plots_top_to_its_bottom(int width, int height)
    {
        WindowStage.Run($"ladder-zoom-{width}", stage =>
        {
            ChartViewState view = stage.Session.View;
            RectF limit = view.DisplayLimit;
            AssertTheLadderRunsThePlot(stage, "opened");
            float[] before = stage.Chart.Surface!.Panes[0].YLabels.Select(label => label.Value).ToArray();

            ZoomThePricesOut(stage, 6);
            RectF window = view.DrawingSpaceWindow();
            Assert.True(window.Y < limit.Y - limit.Height * 0.2f, $"the plot's lowest price is {window.Y:0.0000} and the bars' {limit.Y:0.0000}");
            AssertTheLadderRunsThePlot(stage, "zoomed out");
            stage.Shot("zoomed-out");

            // The prices the bars have keep labels on the ladder's rungs.
            float[] after = stage.Chart.Surface!.Panes[0].YLabels.Select(label => label.Value).ToArray();
            Assert.Contains(after, value => before.Any(was => Math.Abs(was - value) < 0.00001f));
            Assert.Contains(after, value => value < limit.Y);

            // In a replay the bars played are fewer, and so are the
            // prices they have: zoomed out there, the plot runs under them.
            stage.Click(stage.Workspace.ReplayStepButton);
            Assert.True(stage.Session.Replay.IsActive);
            AssertTheLadderRunsThePlot(stage, "a replay begun");
            ZoomThePricesOut(stage, 6);
            window = view.DrawingSpaceWindow();
            Assert.True(window.Y < view.DisplayLimit.Y - view.DisplayLimit.Height * 0.2f);
            AssertTheLadderRunsThePlot(stage, "zoomed out in a replay");
            stage.Shot("zoomed-out-replay");
        }, width, height);
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(2540, 1300)]
    public void A_view_dragged_off_the_bars_with_the_limit_off_has_the_level_lines_and_the_labels_from_the_plots_top_to_its_bottom(int width, int height)
    {
        WindowStage.Run($"ladder-drag-{width}", stage =>
        {
            ChartViewState view = stage.Session.View;
            RectF limit = view.DisplayLimit;
            stage.ChooseFromMenu("Chart", "Limit view");
            Assert.False(view.LimitedView);

            // Dragged left and down, a part of the plot's width at a
            // time: the bars still in view keep the prices theirs.
            Rect plot = stage.PanePlot(0);
            var by = new Vector(-plot.Width * 0.45, plot.Height * 0.25);
            stage.Drag(stage.InPlot(0.75, 0.4), stage.InPlot(0.75, 0.4) + by);
            RectF window = view.DrawingSpaceWindow();
            Assert.True(window.Right > limit.Right + (limit.Width * 0.01f) && window.X < limit.Right, "the newest bars are not part way across the plot");
            Assert.True(window.Top <= limit.Top + 0.00002f && window.Y >= limit.Y - 0.00002f);
            AssertTheLadderRunsThePlot(stage, "dragged part way off the bars");
            stage.Shot("dragged-part-way");

            // Dragged on until no bar is in view. From there a drag
            // moves the prices too, and nothing brings them back.
            for (int drag = 0; drag < 3 && view.DrawingSpaceWindow().X < limit.Right; drag++)
            {
                stage.Drag(stage.InPlot(0.75, 0.4), stage.InPlot(0.75, 0.4) + by);
            }

            Assert.True(view.DrawingSpaceWindow().X > limit.Right, "bars are still in view");
            for (int drag = 0; drag < 3; drag++)
            {
                stage.Drag(stage.InPlot(0.5, 0.2), stage.InPlot(0.5, 0.2) + new Vector(0, plot.Height * 0.6));
            }

            window = view.DrawingSpaceWindow();
            Assert.True(
                window.Top > limit.Top + limit.Height * 0.1f || window.Y < limit.Y - limit.Height * 0.1f,
                $"the plot shows {window.Y:0.0000} to {window.Top:0.0000}, inside the bars' {limit.Y:0.0000} to {limit.Top:0.0000}");
            AssertTheLadderRunsThePlot(stage, "dragged off the bars", barsInView: false);
            stage.Shot("dragged-off");
        }, width, height);
    }

    [Theory]
    [InlineData(1280, 760, 2639, 1.5520f, 2740, 1.5700f, DrawingKind.Segment)]
    [InlineData(1280, 760, 2620, 1.5530f, 2670, 1.5700f, DrawingKind.Segment)]
    [InlineData(1280, 760, 2639, 1.5560f, 2680, 1.5700f, DrawingKind.Segment)]
    [InlineData(1280, 760, 2610, 1.5490f, 3040, 1.5700f, DrawingKind.FibonacciRetracement)]
    [InlineData(2540, 1300, 2639, 1.5520f, 2740, 1.5700f, DrawingKind.Segment)]
    [InlineData(2540, 1300, 2620, 1.5530f, 2670, 1.5700f, DrawingKind.Segment)]
    [InlineData(2540, 1300, 2639, 1.5560f, 2680, 1.5700f, DrawingKind.Segment)]
    [InlineData(2540, 1300, 2610, 1.5490f, 3040, 1.5700f, DrawingKind.FibonacciRetracement)]
    public void A_drawing_that_climbs_over_the_prices_a_replay_has_played_leaves_the_plot_full_of_its_prices_and_its_top_steady(
        int width, int height, int fromBar, float fromPrice, int toBar, float toPrice, DrawingKind kind)
    {
        WindowStage.Run($"climb-{width}-{fromBar}-{toBar}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            ChartViewState view = stage.Session.View;

            // Drawn by clicks on the whole history, whose plot shows the
            // prices the last day went on to.
            stage.Click(workspace.ToolButton(kind));
            Point to = OnTheWindow(stage, toBar, toPrice);
            stage.Click(OnTheWindow(stage, fromBar, fromPrice));
            stage.Move(to);
            stage.Click(to);
            Assert.Single(stage.Session.Drawings.Placements());
            IReadOnlyList<Pt> ends = stage.Session.Drawings.Placements()[0].Points;
            Assert.True(Math.Abs(ends.Max(end => end.Y) - toPrice) < 0.0004f && Math.Abs(ends.Min(end => end.Y) - fromPrice) < 0.0004f);

            bool taken = false;
            float top = float.NaN;
            for (int bar = 0; bar < 45; bar++)
            {
                stage.Click(workspace.ReplayStepButton);
                Assert.True(stage.Session.Replay.IsActive);
                RectF limit = view.DisplayLimit;
                RectF window = view.DrawingSpaceWindow();
                Assert.True(toPrice > limit.Top, "the drawing's end is among the prices played");
                Assert.True(
                    window.Top <= limit.Top + 0.00002f && window.Y >= limit.Y - 0.00002f,
                    $"bar {bar}: the plot shows {window.Y:0.0000} to {window.Top:0.0000} and the chart has bars for {limit.Y:0.0000} to {limit.Top:0.0000}");
                if (bar > 0)
                {
                    Assert.True(
                        Math.Abs(window.Top - top) <= MostTheTopMovesInABar,
                        $"bar {bar}: the plot's highest price went from {top:0.0000} to {window.Top:0.0000}");
                }

                int first = (int)(window.X / view.Pitch);
                Assert.True(ChartScale.TryPriceRange(stage.Session.Bars, first, stage.Session.Bars.Count, out _, out float high));
                taken = taken || window.Top > high + 0.0001f;
                top = window.Top;
                if (bar % 15 == 0 || bar == 44)
                {
                    AssertTheLadderRunsThePlot(stage, $"bar {bar}");
                }

                if (bar == 30)
                {
                    stage.Shot("thirty-bars-played");
                }
            }

            Assert.True(taken, "the drawing never widened the prices in view");
        }, width, height);
    }
}
