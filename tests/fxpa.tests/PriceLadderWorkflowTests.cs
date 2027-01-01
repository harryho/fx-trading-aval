using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The grid and the price labels of the price plot as the trader works
/// the chart in the window: after the wheel has zoomed the prices out
/// past the bars', after a drag with the limit off has left the bars
/// behind, and through a replay with a drawing that climbs over every
/// price played. What is read back is what the trader would see: level lines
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
        => OnTheWindow(stage, new Pt(bar * stage.Session.View.Pitch, price));

    private static Point OnTheWindow(WindowStage stage, Pt place)
    {
        Pt pixel = stage.Session.View.PixelAt(place);
        Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
        return new Point(Math.Round(origin.X + pixel.X), Math.Round(origin.Y + pixel.Y));
    }

    private static void AssertTheFrameIsAWholePaints(WindowStage stage, string when)
    {
        Rect chart = stage.Placed(stage.Chart);
        int[] shown = stage.Snapshot(chart);
        stage.Chart.Refresh();
        Assert.True(shown.AsSpan().SequenceEqual(stage.Snapshot(chart)), $"{when}: the frame shown is not the one a whole paint gives");
    }

    private static void AssertThePricesStand(RectF set, RectF now, string when)
        => Assert.True(
            Math.Abs(now.Y - set.Y) <= 0.00002f && Math.Abs(now.Top - set.Top) <= 0.00002f,
            $"{when}: the prices went from {set.Y:0.00000}-{set.Top:0.00000} to {now.Y:0.00000}-{now.Top:0.00000}");

    private static void ZoomThePricesOut(WindowStage stage, int notches) => ZoomThePrices(stage, -notches);

    /// <summary>Shift and the wheel over the plot's middle: so many notches in, or out when fewer than none.</summary>
    private static void ZoomThePrices(WindowStage stage, int notches)
    {
        Point over = stage.InPlot(0.5, 0.5);
        stage.Move(over);
        for (int i = 0; i < Math.Abs(notches); i++)
        {
            stage.Window.MouseWheel(over, new Vector(0, Math.Sign(notches)), RawInputModifiers.Shift);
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

        AssertTheFrameIsAWholePaints(stage, when);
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
            RectF fitted = view.DrawingSpaceWindow();

            // About the plot's middle: more prices over the bars and
            // more under them.
            ZoomThePricesOut(stage, 6);
            RectF window = view.DrawingSpaceWindow();
            Assert.True(
                window.Y < limit.Y - limit.Height * 0.2f && window.Top > limit.Top + limit.Height * 0.2f,
                $"the plot shows {window.Y:0.0000} to {window.Top:0.0000} and the bars have {limit.Y:0.0000} to {limit.Top:0.0000}");
            Assert.Equal(fitted.Y + (fitted.Height / 2f), window.Y + (window.Height / 2f), 4);
            AssertTheLadderRunsThePlot(stage, "zoomed out");
            AssertThePricesStand(window, view.DrawingSpaceWindow(), "painted again");
            stage.Shot("zoomed-out");

            // The prices the bars have keep labels on the ladder's rungs.
            float[] after = stage.Chart.Surface!.Panes[0].YLabels.Select(label => label.Value).ToArray();
            Assert.Contains(after, value => before.Any(was => Math.Abs(was - value) < 0.00001f));
            Assert.Contains(after, value => value < limit.Y);
            Assert.Contains(after, value => value > limit.Top);

            // Sixty notches out the zoom has long stopped, where the grid
            // and the labels still run the whole plot: level lines within
            // a step of its top and of its bottom, and a label at least
            // every fifty pixels.
            ZoomThePricesOut(stage, 54);
            RectF far = view.DrawingSpaceWindow();
            (float low, float high) = ChartSurfaceBuilder.LadderEnds(limit);
            Assert.True(
                far.Y >= low && far.Top <= high && far.Height > limit.Height * 10f,
                $"the plot shows {far.Y} to {far.Top} and the ladder reaches {low} to {high}");
            PaneSurface pane = stage.Chart.Surface!.Panes[0];
            Assert.True(pane.YLabels.Count >= pane.PlotArea.Height / 50f, $"{pane.YLabels.Count} labels in a plot {pane.PlotArea.Height} high");
            Assert.All(pane.YLabels, label => Assert.True(label.Value >= 0f && !label.Text.Contains('-'), $"a label reads{label.Text}"));
            AssertTheLadderRunsThePlot(stage, "sixty notches out", barsInView: false);
            stage.Shot("sixty-notches-out");

            // A notch more moves nothing.
            int[] stopped = stage.Snapshot(stage.Placed(stage.Chart));
            ZoomThePricesOut(stage, 1);
            RectF more = view.DrawingSpaceWindow();
            Assert.True(more.Y == far.Y && more.Top == far.Top, $"a notch more moved the prices to {more.Y}-{more.Top}");
            Assert.True(stopped.AsSpan().SequenceEqual(stage.Snapshot(stage.Placed(stage.Chart))), "a notch more changed the frame");

            // A replay that starts is a new view, fitted to its bars.
            // In it the bars played are fewer, and so are their prices.
            stage.Click(stage.Workspace.ReplayStepButton);
            Assert.True(stage.Session.Replay.IsActive);
            limit = view.DisplayLimit;
            window = view.DrawingSpaceWindow();
            Assert.True(window.Top <= limit.Top + 0.00002f && window.Y >= limit.Y - 0.00002f);
            AssertTheLadderRunsThePlot(stage, "a replay begun");
            ZoomThePricesOut(stage, 10);
            window = view.DrawingSpaceWindow();
            Assert.True(window.Y < limit.Y - limit.Height * 0.2f && window.Top > limit.Top + limit.Height * 0.2f);
            AssertTheLadderRunsThePlot(stage, "zoomed out in a replay");
            stage.Shot("zoomed-out-replay");

            // A bar played is followed across, and the prices stay
            // where the trader put them.
            stage.Click(stage.Workspace.ReplayStepButton);
            RectF played = view.DrawingSpaceWindow();
            Assert.True(played.Right > window.Right, "the view did not follow the bar played");
            AssertThePricesStand(window, played, "a bar played");
            AssertTheLadderRunsThePlot(stage, "a bar played");

            // A drag across keeps the prices where the trader put them; Fit
            // screen gives them back to the bars.
            stage.Drag(stage.InPlot(0.5, 0.5), stage.InPlot(0.5, 0.5) + new Vector(40, 0));
            AssertThePricesStand(played, view.DrawingSpaceWindow(), "a drag across");
            stage.ChooseFromMenu("Chart", "Fit screen");
            window = view.DrawingSpaceWindow();
            limit = view.DisplayLimit;
            Assert.True(window.Top <= limit.Top + 0.00002f && window.Y >= limit.Y - 0.00002f, "Fit screen left the prices zoomed out");
        }, width, height);
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(2540, 1300)]
    public void A_lines_end_over_every_price_played_comes_into_the_plot_as_the_prices_are_zoomed_out_and_is_dragged_from_there(int width, int height)
    {
        WindowStage.Run($"line-end-{width}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            ChartViewState view = stage.Session.View;

            // Drawn on the whole history: from the day before the last
            // up to a price the last day reaches hours on.
            stage.Click(workspace.ToolButton(DrawingKind.Segment));
            Point to = OnTheWindow(stage, 2630, 1.5700f);
            stage.Click(OnTheWindow(stage, 2600, 1.5430f));
            stage.Move(to);
            stage.Click(to);
            Assert.Single(stage.Session.Drawings.Placements());
            Pt Upper() => stage.Session.Drawings.Placements()[0].Points.MaxBy(point => point.Y);
            Pt Lower() => stage.Session.Drawings.Placements()[0].Points.MinBy(point => point.Y);
            Pt upper = Upper();
            Pt lower = Lower();

            // A replay paused at its first bar. The prices are held to
            // the ones played, so the line's upper end is over the plot.
            stage.Click(workspace.ReplayStepButton);
            Assert.True(stage.Session.Replay.IsActive && !stage.Session.Replay.IsPlaying);
            Assert.True(upper.Y > view.DisplayLimit.Top + 0.01f, "the line ends among the prices played");
            Pt pixel = view.PixelAt(upper);
            Assert.True(pixel.Y < view.PlotArea.Y, "the line's end is in the plot before the prices are zoomed");
            Assert.True(pixel.X > view.PlotArea.X + 20f && pixel.X < view.PlotArea.Right - 20f, "the line's end is not in view across");
            stage.Shot("end-over-the-plot");

            // Shift and the wheel, a notch at a time, until the end is
            // well inside the plot.
            int notches = 0;
            while (view.PixelAt(upper).Y < view.PlotArea.Y + 30f && notches < 16)
            {
                ZoomThePricesOut(stage, 1);
                notches++;
            }

            Assert.InRange(notches, 1, 15);
            RectF zoomed = view.DrawingSpaceWindow();
            Assert.True(zoomed.Top > upper.Y && zoomed.Top > view.DisplayLimit.Top);
            AssertTheLadderRunsThePlot(stage, "the end zoomed into view");
            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "painted again");
            stage.Shot("end-in-the-plot");

            // The end is grabbed there and dragged down and back.
            Point grab = OnTheWindow(stage, upper);
            stage.Drag(grab, grab + new Vector(-30, 50));
            Pt moved = Upper();
            Assert.True(moved.Y < upper.Y - 0.0005f && moved.X < upper.X - view.Pitch, $"the end is at {moved.X:0},{moved.Y:0.0000} and was at {upper.X:0},{upper.Y:0.0000}");
            Assert.Equal(lower, Lower());
            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "the end dragged");
            stage.Shot("end-dragged");

            // A bar played leaves the prices as they were set.
            stage.Click(workspace.ReplayStepButton);
            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "a bar played");
            Assert.True(view.EndsAtTheLimit, "the view let the newest bar go");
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

    [Theory]
    [InlineData(3)]
    [InlineData(-60)]
    public void A_replay_restarted_after_the_prices_were_zoomed_shows_its_first_bars_inside_the_plot(int notches)
    {
        WindowStage.Run($"restart-zoomed-{(notches > 0 ? "in" : "out")}", stage =>
        {
            AnalysisSession session = stage.Session;
            ChartViewState view = session.View;

            // A replay played to its end, where the bars lie well over
            // the ones it began with, and the prices zoomed there.
            stage.Click(stage.Workspace.ReplayStepButton);
            while (!session.Replay.AtEnd)
            {
                Assert.True(session.Replay.StepBar());
            }

            stage.Settle();
            ZoomThePrices(stage, notches);
            RectF zoomed = view.DrawingSpaceWindow();
            stage.Shot("zoomed");

            stage.ChooseFromMenu("Chart", "Replay", "Restart");
            stage.Settle();
            Assert.True(session.Replay.IsActive && !session.Replay.IsPlaying);

            // The prices are the first bars' own, and every bar in view
            // is inside the plot from its high to its low.
            RectF window = view.DrawingSpaceWindow();
            RectF limit = view.DisplayLimit;
            Assert.True(
                window.Y >= limit.Y - 0.00002f && window.Top <= limit.Top + 0.00002f,
                $"the plot shows {window.Y:0.00000} to {window.Top:0.00000} and the bars have {limit.Y:0.00000} to {limit.Top:0.00000}");
            Assert.False(Math.Abs(window.Y - zoomed.Y) <= 0.00002f && Math.Abs(window.Top - zoomed.Top) <= 0.00002f, "the prices are still the ones the trader zoomed to");
            int first = Math.Max(0, (int)(window.X / view.Pitch));
            int end = Math.Min(session.Bars.Count, (int)(window.Right / view.Pitch));
            Assert.True(end > first, "no bar is in view");
            for (int bar = first; bar < end; bar++)
            {
                float x = (bar + 0.5f) * view.Pitch;
                Assert.True(
                    view.PixelAt(new Pt(x, (float)session.Bars[bar].High)).Y >= view.PlotArea.Y - 0.5f
                    && view.PixelAt(new Pt(x, (float)session.Bars[bar].Low)).Y <= view.PlotArea.Bottom + 0.5f,
                    $"bar {bar} is not inside the plot");
            }

            AssertTheLadderRunsThePlot(stage, "restarted");
            stage.Shot("after-restart");
        }, 1280, 760);
    }

    [Fact]
    public void A_press_that_wobbles_within_the_slop_is_no_drag_and_leaves_the_prices_the_trader_zoomed_to()
    {
        WindowStage.Run("wobble", stage =>
        {
            ChartViewState view = stage.Session.View;
            ZoomThePricesOut(stage, 6);
            RectF zoomed = view.DrawingSpaceWindow();
            Point at = stage.InPlot(0.4, 0.3);

            stage.Click(at);
            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "a click");
            stage.Drag(at, at + new Vector(0, 1));
            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "a press that moved a pixel");
            stage.Drag(at, at + new Vector(4, -4));
            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "a press that moved four pixels");
            Assert.Equal(zoomed.X, view.DrawingSpaceWindow().X);

            // Past the slop it is a drag, by the whole way from the
            // press: the bars move across and the prices stay the trader's.
            stage.Drag(at, at + new Vector(40, 0));
            RectF dragged = view.DrawingSpaceWindow();
            Assert.Equal(40f, (zoomed.X - dragged.X) * view.ViewZoom, 0);
            AssertThePricesStand(zoomed, dragged, "a drag across");
        }, 1280, 760);
    }

    [Fact]
    public void Another_symbol_looked_at_and_left_again_leaves_the_prices_the_trader_zoomed_to()
    {
        WindowStage.Run("symbol-turn", stage =>
        {
            ChartViewState view = stage.Session.View;
            ZoomThePricesOut(stage, 6);
            RectF zoomed = view.DrawingSpaceWindow();

            stage.ChooseSymbol(Symbol.EURUSD);
            Assert.NotSame(stage.Session, stage.Workspace.Editor.Session);
            stage.ChooseSymbol(Symbol.GBPUSD);
            Assert.Same(stage.Session, stage.Workspace.Editor.Session);
            stage.Settle();

            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "the symbol shown again");
            AssertTheLadderRunsThePlot(stage, "the symbol shown again");
        }, 1280, 760);
    }
}
