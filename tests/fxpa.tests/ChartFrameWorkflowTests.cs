using System;
using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// What a frame of the chart costs in the window. The bars, the
/// indicators, the grid, the drawings and the order marks are painted
/// when they change and kept while only the pointer moves; a frame
/// that follows the pointer paints the crosshair, its tags, the times
/// and the titles over what was kept, takes little from the managed
/// heap, and is to the pixel the frame a whole paint gives. Pixels
/// are native memory the heap's count cannot see: that no picture
/// made of them is on the chart's way to the window is read from
/// the compiled code, in the guard's facts.
/// </summary>
public class ChartFrameWorkflowTests
{
    /// <summary>
    /// What a pointer's move and the frame it asks for may take from
    /// the managed heap. One frame of the smaller chart's pixels is
    /// eight times this, and one of the larger chart's thirty-seven.
    /// </summary>
    private const long PointerFrameBudget = 256 * 1024;

    /// <summary>
    /// What a paint of the whole chart may take: the geometry of
    /// 3,300 bars and three indicators is built again for it.
    /// </summary>
    private const long WholeFrameBudget = 2 * 1024 * 1024;

    private static void OnTheChart(string shots, Action<WindowStage> work, int width, int height)
        => WindowStage.Run("frames-" + shots, stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "MACD");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Cci");
            stage.Settle();
            work(stage);
        }, width, height);

    /// <summary>
    /// A pointer's move as the window takes it and the frame it asks
    /// for, without the reading back of that frame a test's own look
    /// at the window costs.
    /// </summary>
    private static void MoveAndPaint(WindowStage stage, Point to)
    {
        stage.Window.MouseMove(to);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static void PaintTheWhole(WindowStage stage)
    {
        stage.Chart.Refresh();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static Pt OnTheChart(WindowStage stage, Point onTheWindow)
    {
        Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
        return new Pt((float)(onTheWindow.X - origin.X), (float)(onTheWindow.Y - origin.Y));
    }

    /// <summary>What the chart reads of the pointed bar: the titles, and the data box while it shows.</summary>
    private static string Readout(WindowStage stage)
        => string.Join(" | ", stage.Chart.Surface!.Panes.Select(pane => string.Concat(pane.TitleDrawn.Select(run => run.Text))))
           + (stage.Chart.Surface.DataBox is { } box ? " | " + string.Join(" ", box.Rows.SelectMany(row => row).Select(run => run.Text)) : string.Empty);

    /// <summary>The places a pointer is taken through: every pane, the time axis and a bar between two panes.</summary>
    private static Point[] Places(WindowStage stage)
    {
        Rect price = stage.PanePlot(0);
        Rect rsi = stage.PanePlot(1);
        Rect cci = stage.PanePlot(3);
        return new[]
        {
            stage.InPlot(0.31, 0.42),
            stage.InPlot(0.74, 0.18),
            new Point(Math.Round(price.X + price.Width * 0.5), Math.Round(price.Bottom + 6)),
            new Point(Math.Round(rsi.X + rsi.Width * 0.22), Math.Round(rsi.Y + rsi.Height * 0.5)),
            new Point(Math.Round(rsi.X + rsi.Width * 0.6), Math.Round(rsi.Y - 3)),
            new Point(Math.Round(cci.X + cci.Width * 0.9), Math.Round(cci.Y + cci.Height * 0.7)),
            stage.InPlot(0.05, 0.9),
        };
    }

    /// <summary>
    /// The chart as the window shows it must be the chart a whole paint
    /// gives: the frame is read, the whole chart is painted again, and
    /// the two are compared pixel for pixel.
    /// </summary>
    private static void AssertTheFrameIsTheWholePaints(WindowStage stage, string when)
    {
        Rect chart = stage.Placed(stage.Chart);
        int[] shown = stage.Snapshot(chart);
        int still = stage.Chart.StillPaints;
        stage.Chart.Refresh();
        int[] whole = stage.Snapshot(chart);
        Assert.Equal(still + 1, stage.Chart.StillPaints);
        Assert.True(shown.AsSpan().SequenceEqual(whole), $"{when}: the frame shown is not the one a whole paint gives");
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(2540, 1300)]
    public void A_pointer_that_moves_with_the_crosshair_on_paints_the_still_part_no_more_and_its_frame_is_the_whole_paints(
        int width, int height)
    {
        OnTheChart($"crosshair-{width}", stage =>
        {
            FxpaChart chart = stage.Chart;
            stage.Click(stage.Workspace.CrosshairButton);
            Point[] places = Places(stage);
            stage.Move(places[0]);
            string first = Readout(stage);
            int still = chart.StillPaints;
            Assert.True(still > 0);

            var read = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < places.Length; i++)
            {
                stage.Move(places[i]);
                Assert.Equal(still, chart.StillPaints);
                Assert.Equal(OnTheChart(stage, places[i]), chart.Surface!.Crosshair!.Pixel);
                read.Add(Readout(stage));
                if (i == 1 || i == 2 || i == 5)
                {
                    stage.Shot($"at-place-{i}");
                    AssertTheFrameIsTheWholePaints(stage, $"place {i}");
                    still = chart.StillPaints;
                }
            }

            // The box reads the bar under the pointer, so it changed as it went.
            Assert.True(read.Count >= 4, "the readout did not follow the pointer");
            Assert.Contains(first, read);
        }, width, height);
    }

    [Fact]
    public void With_the_crosshair_off_the_titles_follow_the_pointer_and_the_still_part_is_kept()
    {
        OnTheChart("titles", stage =>
        {
            FxpaChart chart = stage.Chart;
            stage.Move(stage.InPlot(0.2, 0.5));
            string before = Readout(stage);
            int still = chart.StillPaints;

            stage.Move(stage.InPlot(0.7, 0.3));
            Assert.Null(chart.Surface!.Crosshair);
            Assert.NotEqual(before, Readout(stage));
            Assert.Equal(still, chart.StillPaints);
            AssertTheFrameIsTheWholePaints(stage, "titles on another bar");

            // A pointer that moves within one bar changes nothing the chart shows, and asks for no paint at all.
            still = chart.StillPaints;
            Point within = stage.InPlot(0.7, 0.3);
            stage.Move(new Point(within.X, within.Y + 7));
            Assert.Equal(still, chart.StillPaints);
        }, 1280, 760);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, null)]
    [InlineData(true, DrawingKind.Segment)]
    [InlineData(false, DrawingKind.Text)]
    public void A_pointer_that_leaves_the_chart_with_no_preview_shown_takes_the_crosshair_and_keeps_the_still_part(
        bool crosshair, DrawingKind? armed)
    {
        OnTheChart("leaving", stage =>
        {
            FxpaChart chart = stage.Chart;
            WorkspaceControl workspace = stage.Workspace;
            if (crosshair)
            {
                stage.Click(workspace.CrosshairButton);
            }

            if (armed is { } tool)
            {
                stage.Click(workspace.ToolButton(tool));
            }

            stage.Move(stage.InPlot(0.4, 0.4));
            stage.Move(stage.InPlot(0.45, 0.45));
            Assert.Equal(crosshair, chart.Surface!.Crosshair is not null);
            string pointed = Readout(stage);
            int still = chart.StillPaints;

            // To a button of the tool row, as a hand goes for the next click.
            stage.Move(stage.Centre(workspace.ZoomInButton));

            Assert.Equal(still, chart.StillPaints);
            Assert.Null(chart.Surface!.Crosshair);
            Assert.NotEqual(pointed, Readout(stage));
            AssertTheFrameIsTheWholePaints(stage, "the pointer gone");

            // And back on the chart the still part is the one kept.
            still = chart.StillPaints;
            stage.Move(stage.InPlot(0.6, 0.5));
            Assert.Equal(still, chart.StillPaints);
            AssertTheFrameIsTheWholePaints(stage, "the pointer back");
        }, 1280, 760);
    }

    [Fact]
    public void An_armed_tool_paints_the_still_part_again_only_while_a_preview_follows_the_pointer()
    {
        OnTheChart("armed", stage =>
        {
            FxpaChart chart = stage.Chart;
            WorkspaceControl workspace = stage.Workspace;
            DrawingSet drawings = chart.Session!.Drawings;

            // Two points to place and none placed: there is nothing to
            // show at the pointer, whichever pane it crosses.
            stage.Click(workspace.ToolButton(DrawingKind.Segment));
            stage.Move(stage.InPlot(0.2, 0.3));
            int still = chart.StillPaints;
            foreach (Point place in Places(stage))
            {
                stage.Move(place);
                Assert.Empty(drawings.Placements());
                Assert.Equal(still, chart.StillPaints);
            }

            AssertTheFrameIsTheWholePaints(stage, "armed and nothing placed");

            // From the first point on, the preview follows every move.
            stage.Click(stage.InPlot(0.3, 0.3));
            still = chart.StillPaints;
            stage.Move(stage.InPlot(0.5, 0.6));
            Assert.True(chart.StillPaints > still, "the preview came and the still part was kept");
            still = chart.StillPaints;
            stage.Move(stage.InPlot(0.55, 0.5));
            Assert.True(chart.StillPaints > still, "the preview moved and the still part was kept");
            AssertTheFrameIsTheWholePaints(stage, "a preview at the pointer");
            stage.Key(PhysicalKey.Escape);
            Assert.Null(drawings.ArmedTool);

            // One point to place: the line is under the pointer at once,
            // goes at the plot's edge and stays gone beyond it.
            stage.Click(workspace.ToolButton(DrawingKind.HorizontalLine));
            stage.Move(stage.InPlot(0.4, 0.4));
            still = chart.StillPaints;
            stage.Move(stage.InPlot(0.42, 0.5));
            Assert.True(chart.StillPaints > still, "the line moved and the still part was kept");
            Rect price = stage.PanePlot(0);
            still = chart.StillPaints;
            stage.Move(new Point(Math.Round(price.X - 20), Math.Round(price.Y + price.Height * 0.5)));
            Assert.True(chart.StillPaints > still, "the line went and the still part was kept");
            Assert.Empty(drawings.Placements());
            still = chart.StillPaints;
            stage.Move(new Point(Math.Round(price.X - 20), Math.Round(price.Y + price.Height * 0.3)));
            Assert.Equal(still, chart.StillPaints);
            AssertTheFrameIsTheWholePaints(stage, "a preview gone at the plot's edge");
        }, 1280, 760);
    }

    public static TheoryData<string> Changes() => new()
    {
        "zoom", "wheel", "pan", "scheme", "indicator", "size", "a drawing being built", "a drawing placed",
        "a replay's bar", "an order", "the crosshair's switch", "the pointer leaving with a preview shown",
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void What_changes_the_chart_under_the_pointer_paints_the_still_part_again_and_no_frame_is_stale(string change)
    {
        OnTheChart("changes", stage =>
        {
            FxpaChart chart = stage.Chart;
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.CrosshairButton);
            stage.Move(stage.InPlot(0.4, 0.4));
            stage.Move(stage.InPlot(0.45, 0.45));
            if (change is "a replay's bar" or "an order")
            {
                stage.Click(workspace.ReplayPlayButton);
                stage.Move(stage.InPlot(0.45, 0.45));
            }

            int still = chart.StillPaints;
            bool again = true;
            switch (change)
            {
                case "zoom":
                    chart.RunMenu(ChartContextMenu.ZoomInItem);
                    break;
                case "wheel":
                    stage.Wheel(stage.InPlot(0.45, 0.45), 1);
                    break;
                case "pan":
                    stage.Drag(stage.InPlot(0.45, 0.45), stage.InPlot(0.3, 0.45));
                    break;
                case "scheme":
                    chart.RunScheme(chart.Session!.View.Scheme == AppearanceScheme.LightNatural ? "Dark" : "LightNatural");
                    break;
                case "indicator":
                    IndicatorPickerDriver.Add(stage.Window, workspace, "Atr");
                    break;
                case "size":
                    stage.Resize(1180, 720);
                    break;
                case "a drawing being built":
                    stage.Click(workspace.ToolButton(DrawingKind.Segment));
                    stage.Click(stage.InPlot(0.3, 0.3));
                    still = chart.StillPaints;
                    stage.Move(stage.InPlot(0.5, 0.6));
                    break;
                case "a drawing placed":
                    stage.Click(workspace.ToolButton(DrawingKind.HorizontalLine));
                    still = chart.StillPaints;
                    stage.Click(stage.InPlot(0.5, 0.25));
                    break;
                case "a replay's bar":
                    Assert.True(stage.Pulse() > 0);
                    break;
                case "an order":
                    stage.Click(workspace.BuyButton);
                    break;
                case "the crosshair's switch":
                    chart.RunMenu(ChartContextMenu.CrossHairItem);
                    break;
                case "the pointer leaving with a preview shown":
                    stage.Click(workspace.ToolButton(DrawingKind.Segment));
                    stage.Click(stage.InPlot(0.3, 0.3));
                    stage.Move(stage.InPlot(0.5, 0.6));
                    Assert.Contains(chart.Session!.Drawings.Placements(), placement => placement.Building);
                    still = chart.StillPaints;
                    stage.Move(stage.Centre(workspace.CrosshairButton));
                    Assert.DoesNotContain(chart.Session!.Drawings.Placements(), placement => placement.Building);
                    break;
                default:
                    again = false;
                    break;
            }

            Assert.True(again, "no such change: " + change);
            stage.Settle();
            Assert.True(chart.StillPaints > still, change + " left the still part as it was");
            AssertTheFrameIsTheWholePaints(stage, change);

            // And the pointer's next move keeps what was just painted.
            still = chart.StillPaints;
            stage.Move(stage.InPlot(0.62, 0.52));
            stage.Move(stage.InPlot(0.64, 0.5));
            if (change is not ("a drawing being built" or "the pointer leaving with a preview shown"))
            {
                Assert.Equal(still, chart.StillPaints);
            }

            AssertTheFrameIsTheWholePaints(stage, "the move after " + change);
        }, 1280, 760);
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(2540, 1300)]
    public void A_pointers_move_and_its_frame_take_little_from_the_heap_and_a_whole_paint_takes_less_than_a_frames_pixels(
        int width, int height)
    {
        OnTheChart($"budget-{width}", stage =>
        {
            FxpaChart chart = stage.Chart;
            stage.Click(stage.Workspace.CrosshairButton);
            Point[] places = Places(stage);
            for (int warm = 0; warm < 3; warm++)
            {
                foreach (Point place in places)
                {
                    MoveAndPaint(stage, place);
                }
            }

            const int moves = 42;
            int still = chart.StillPaints;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < moves; i++)
            {
                MoveAndPaint(stage, places[i % places.Length]);
            }

            long aMove = (GC.GetAllocatedBytesForCurrentThread() - before) / moves;

            // The frames were painted: the crosshair is where the last move left the pointer.
            Assert.Equal(OnTheChart(stage, places[(moves - 1) % places.Length]), chart.Surface!.Crosshair!.Pixel);
            Assert.Equal(still, chart.StillPaints);
            Assert.True(
                aMove < PointerFrameBudget,
                $"a pointer's move and its frame took {aMove:N0} bytes at {width}x{height}; the budget is {PointerFrameBudget:N0}");

            // With the crosshair off the titles still follow the pointer, at the same price.
            stage.Click(stage.Workspace.CrosshairButton);
            foreach (Point place in places)
            {
                MoveAndPaint(stage, place);
            }

            still = chart.StillPaints;
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < moves; i++)
            {
                MoveAndPaint(stage, places[i % 2]);
            }

            aMove = (GC.GetAllocatedBytesForCurrentThread() - before) / moves;
            Assert.Equal(still, chart.StillPaints);
            Assert.True(
                aMove < PointerFrameBudget,
                $"a pointer's move under the titles took {aMove:N0} bytes at {width}x{height}; the budget is {PointerFrameBudget:N0}");

            // A whole paint builds the chart's geometry again on the managed heap.
            PaintTheWhole(stage);
            const int paints = 12;
            still = chart.StillPaints;
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < paints; i++)
            {
                PaintTheWhole(stage);
            }

            long aPaint = (GC.GetAllocatedBytesForCurrentThread() - before) / paints;
            Assert.Equal(still + paints, chart.StillPaints);
            Assert.True(
                aPaint < WholeFrameBudget,
                $"a whole paint took {aPaint:N0} bytes at {width}x{height}; the budget is {WholeFrameBudget:N0}");
        }, width, height);
    }
}
