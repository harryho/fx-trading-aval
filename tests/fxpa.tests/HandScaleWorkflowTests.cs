using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// A scale the trader fixed by hand, in the window: Shift and the wheel
/// fix it, a drag across keeps it, the status bar and the Chart menu
/// say it is fixed, and Auto-fit prices lets it go. In a replay the bar
/// the trader is watching form is never left off the plot. The grid's upright
/// lines run on past the newest bar to the plot's right edge.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class HandScaleWorkflowTests
{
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

    private static void AssertThePricesStand(RectF set, RectF now, string when)
        => Assert.True(
            Math.Abs(now.Y - set.Y) <= 0.00002f && Math.Abs(now.Top - set.Top) <= 0.00002f,
            $"{when}: the prices went from {set.Y:0.00000}-{set.Top:0.00000} to {now.Y:0.00000}-{now.Top:0.00000}");

    private static bool AutoFitIsChecked(WindowStage stage)
    {
        MenuItem item = stage.ChooseFromMenu("Chart");
        MenuItem autoFit = item.Items.OfType<MenuItem>().Single(entry => (entry.Header as string) == "_Auto-fit prices");
        bool shown = autoFit.IsChecked;
        stage.Key(PhysicalKey.Escape);
        stage.Key(PhysicalKey.Escape);
        return shown;
    }

    [Fact]
    public void A_scale_fixed_by_hand_stays_through_a_drag_across_is_told_and_auto_fit_lets_it_go()
    {
        WindowStage.Run("hand-scale", stage =>
        {
            ChartViewState view = stage.Session.View;
            Assert.DoesNotContain("scale fixed", stage.Workspace.SummaryText);
            Assert.True(AutoFitIsChecked(stage));

            ZoomThePrices(stage, 3);
            RectF zoomed = view.DrawingSpaceWindow();
            Assert.EndsWith(" · scale fixed", stage.Workspace.SummaryText);
            Assert.False(AutoFitIsChecked(stage));
            stage.Shot("fixed");

            stage.Drag(stage.InPlot(0.5, 0.5), stage.InPlot(0.8, 0.5));
            RectF dragged = view.DrawingSpaceWindow();
            Assert.True(dragged.X < zoomed.X, "the drag moved no bar");
            AssertThePricesStand(zoomed, dragged, "a drag across");
            Assert.EndsWith(" · scale fixed", stage.Workspace.SummaryText);
            stage.Shot("dragged");

            stage.ChooseFromMenu("Chart", "Auto-fit prices");
            RectF fitted = view.DrawingSpaceWindow();
            RectF limit = view.DisplayLimit;
            Assert.True(fitted.Y >= limit.Y - 0.00002f && fitted.Top <= limit.Top + 0.00002f, "the prices are not the bars' own");
            Assert.False(Math.Abs(fitted.Y - zoomed.Y) <= 0.00002f && Math.Abs(fitted.Top - zoomed.Top) <= 0.00002f, "the prices are still the fixed ones");
            Assert.DoesNotContain("scale fixed", stage.Workspace.SummaryText);
            Assert.True(AutoFitIsChecked(stage));
            stage.Shot("auto-fit");
        });
    }

    [Fact]
    public void In_a_replay_the_newest_bar_leaving_a_scale_fixed_by_hand_lets_it_go_and_is_wholly_in_the_plot()
    {
        WindowStage.Run("hand-scale-replay", stage =>
        {
            AnalysisSession session = stage.Session;
            ChartViewState view = session.View;
            stage.Click(stage.Workspace.ReplayStepButton);
            Assert.True(session.Replay.IsActive);
            ZoomThePrices(stage, 3);
            RectF zoomed = view.DrawingSpaceWindow();
            Assert.False(session.PricesFollowTheBars);
            stage.Shot("fixed-in-replay");

            int played = 0;
            while (!session.PricesFollowTheBars && played < 600 && !session.Replay.AtEnd)
            {
                Assert.True(session.Replay.StepBar());
                stage.Settle();
                played++;
                if (!session.PricesFollowTheBars)
                {
                    Bar newest = session.Bars[^1];
                    Assert.True((float)newest.High <= zoomed.Top && (float)newest.Low >= zoomed.Y, $"bar {played} was left off the fixed prices");
                    AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), $"bar {played}");
                }
            }

            Assert.True(session.PricesFollowTheBars, $"the scale stayed fixed through {played} bars");
            Bar left = session.Bars[^1];
            Assert.True((float)left.High > zoomed.Top || (float)left.Low < zoomed.Y, "the scale went with the bar still inside it");
            RectF window = view.DrawingSpaceWindow();
            Assert.True((float)left.High <= window.Top + 0.00002f && (float)left.Low >= window.Y - 0.00002f, "the newest bar is not wholly in the plot");
            Assert.DoesNotContain("scale fixed", stage.Workspace.SummaryText);
            stage.Shot("let-go");
        });
    }

    [Fact]
    public void In_a_replay_a_scale_fixed_by_hand_on_older_bars_stays_while_the_newest_bar_is_out_of_view()
    {
        WindowStage.Run("hand-scale-replay-back", stage =>
        {
            AnalysisSession session = stage.Session;
            ChartViewState view = session.View;
            stage.Click(stage.Workspace.ReplayStepButton);
            stage.Drag(stage.InPlot(0.2, 0.5), stage.InPlot(0.95, 0.5));
            stage.Drag(stage.InPlot(0.2, 0.5), stage.InPlot(0.95, 0.5));
            Assert.True(view.DrawingSpaceWindow().Right < session.Bars.Count * view.Pitch, "the newest bar is still in view");
            ZoomThePrices(stage, 10);
            RectF zoomed = view.DrawingSpaceWindow();

            for (int bar = 0; bar < 120; bar++)
            {
                Assert.True(session.Replay.StepBar());
            }

            stage.Settle();
            Assert.False(session.PricesFollowTheBars);
            AssertThePricesStand(zoomed, view.DrawingSpaceWindow(), "bars played out of view");
        });
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(2540, 1300)]
    public void The_grids_upright_lines_run_on_past_the_newest_bar_to_the_plots_right_edge(int width, int height)
    {
        WindowStage.Run($"grid-room-{width}", stage =>
        {
            ChartViewState view = stage.Session.View;
            stage.ChooseFromMenu("Chart", "Limit view");
            Rect plot = stage.PanePlot(0);
            stage.Drag(stage.InPlot(0.8, 0.5), stage.InPlot(0.8, 0.5) - new Vector(plot.Width * 0.5, 0));
            stage.Settle();

            RectF limit = view.DisplayLimit;
            RectF window = view.DrawingSpaceWindow();
            Assert.True(window.Right > limit.Right + (window.Width * 0.3f), "the plot shows too little past the bars");

            PaneSurface pane = stage.Chart.Surface!.Panes[0];
            float[] upright = pane.GridLines.Where(line => line.X1 == line.X2).Select(line => line.X1).OrderBy(x => x).ToArray();
            float[] past = upright.Where(x => x > limit.Right).ToArray();
            Assert.True(past.Length >= 2, $"{past.Length} upright lines past the newest bar");
            float step = upright[1] - upright[0];
            Assert.All(Enumerable.Range(1, upright.Length - 1), i => Assert.Equal(step, upright[i] - upright[i - 1], 1));
            Assert.True(window.Right - past[^1] <= step * 1.01f, $"the last upright line is at {past[^1]} and the plot ends at {window.Right}");

            string grid = view.Appearance.Palette.GridColour;
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            foreach (float x in past.Where(x => x < window.Right))
            {
                double column = origin.X + view.PixelAt(new Pt(x, window.Y)).X;
                int inked = stage.Pixels(new Rect(Math.Floor(column) - 1, plot.Y, 3, plot.Height), grid);
                Assert.True(inked >= plot.Height * 0.5, $"the upright line at {x} has {inked} pixels of grid in a plot {plot.Height} high");
            }

            stage.Shot("room");
        }, width, height);
    }
}
