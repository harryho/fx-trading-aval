using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Fxpa.Render;
using Xunit;

// The framework's name for this one stays reachable under its qualified
// name; the file's plain name is the rewrite's own.
using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace fxpa.tests;

/// <summary>
/// The chart control and the tool row as adapters: pointer, key and text
/// events delivered to the shown window reach the session's drawing
/// rules, and with no tool armed and no drawing under the pointer the
/// chart behaves as it did before it could be drawn on.
/// </summary>
public class DrawingAdapterTests
{
    private sealed class Stage
    {
        public Stage(Window window, WorkspaceControl workspace, AnalysisSession session)
        {
            Window = window;
            Workspace = workspace;
            Session = session;
        }

        public Window Window { get; }

        public WorkspaceControl Workspace { get; }

        public AnalysisSession Session { get; }

        public FxpaChart Chart => Workspace.Chart;

        /// <summary>A window point inside the price plot, by fractions of its size.</summary>
        public Point InPlot(double across, double down)
        {
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            PixelRect plot = Session.View.PlotArea;
            return new Point(
                Math.Round(origin.X + plot.X + plot.Width * across),
                Math.Round(origin.Y + plot.Y + plot.Height * down));
        }

        public Point Centre(Control control)
            => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

        public void Click(Point at, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.MouseDown(at, MouseButton.Left, modifiers);
            Window.MouseUp(at, MouseButton.Left, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void Key(PhysicalKey key)
        {
            Window.KeyPressQwerty(key, RawInputModifiers.None);
            Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        public void Arm(DrawingKind kind) => Click(Centre(Workspace.ToolButton(kind)));
    }

    private static List<Bar> MinuteBars(int count)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + i * 0.0010d;
            bars.Add(new Bar(start.AddMinutes(i), open, open + 0.0005d, open - 0.0005d, open + 0.0002d, 0d));
        }

        return bars;
    }

    /// <summary>
    /// The workspace shown in the gate's window and painted once, so the
    /// view carries the plot area the chart was painted with.
    /// </summary>
    private static Stage Shown()
    {
        AppConst.InitAppSettings();
        var workspace = new WorkspaceControl();
        AnalysisSession session = workspace.Open(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(120));

        var window = new Window { Width = 640, Height = 480, Content = workspace };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        using var target = new RenderTargetBitmap(new PixelSize(640, 480), new Vector(96, 96));
        target.Render(window);
        return new Stage(window, workspace, session);
    }

    private static void OnThePlatform(Action<Stage> work)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() => work(Shown()));
    }

    [Fact]
    public void A_click_at_the_centre_of_a_tool_arms_it_presses_only_it_in_and_focuses_the_chart()
    {
        OnThePlatform(stage =>
        {
            foreach (DrawingKind kind in DrawingKinds.All)
            {
                Assert.True(stage.Workspace.ToolButton(kind).Bounds.Height >= 20, $"{kind} has no face to click");
            }

            stage.Arm(DrawingKind.Line);

            Assert.Equal(DrawingKind.Line, stage.Session.Drawings.ArmedTool);
            Assert.True(stage.Chart.IsFocused);
            foreach (DrawingKind kind in DrawingKinds.All)
            {
                Assert.Equal(kind == DrawingKind.Line, stage.Workspace.ToolButton(kind).IsChecked);
            }

            Assert.Contains("tool: Line", stage.Workspace.StatusText);

            // One build at a time: the second tool is refused and does
            // not stay pressed in.
            stage.Arm(DrawingKind.Segment);

            Assert.Equal(DrawingKind.Line, stage.Session.Drawings.ArmedTool);
            Assert.True(stage.Workspace.ToolButton(DrawingKind.Line).IsChecked);
            Assert.False(stage.Workspace.ToolButton(DrawingKind.Segment).IsChecked);
        });
    }

    [Fact]
    public void Delivered_presses_in_the_plot_build_the_drawing_where_they_land_and_start_no_pan()
    {
        OnThePlatform(stage =>
        {
            Point first = stage.InPlot(0.2, 0.3);
            Point second = stage.InPlot(0.7, 0.6);
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            float pan = stage.Session.View.ViewPan;

            stage.Arm(DrawingKind.Segment);

            // Control is held: without a tool armed this drag would pan.
            stage.Window.MouseDown(first, MouseButton.Left, RawInputModifiers.Control);
            stage.Window.MouseMove(second, RawInputModifiers.Control);
            stage.Window.MouseUp(second, MouseButton.Left, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();

            // One point placed, the pointer carrying the preview.
            Assert.Equal(0, stage.Session.Drawings.Count);
            DrawingPlacement preview = Assert.Single(stage.Session.Drawings.Placements());
            Assert.True(preview.Building);
            Assert.Equal(2, preview.Points.Count);

            stage.Click(second);

            Assert.Equal(pan, stage.Session.View.ViewPan);
            Assert.Null(stage.Session.Drawings.ArmedTool);
            Assert.False(stage.Workspace.ToolButton(DrawingKind.Segment).IsChecked);
            Assert.Contains("drawings: 1 (0 selected)", stage.Workspace.StatusText);

            DrawingPlacement built = Assert.Single(stage.Session.Drawings.Placements());
            Assert.Equal(DrawingKind.Segment, built.Kind);
            Pt expected = stage.Session.View.DrawingPointAt(
                new Pt((float)(first.X - origin.X), (float)(first.Y - origin.Y)));
            Assert.Equal(expected.X, built.Points[0].X, 2);
            Assert.Equal(expected.Y, built.Points[0].Y, 5);
        });
    }

    [Fact]
    public void A_delivered_escape_reaches_the_build_without_a_click_on_the_chart()
    {
        OnThePlatform(stage =>
        {
            stage.Arm(DrawingKind.FibonacciRetracement);

            stage.Key(PhysicalKey.Escape);

            Assert.Null(stage.Session.Drawings.ArmedTool);
            Assert.False(stage.Workspace.ToolButton(DrawingKind.FibonacciRetracement).IsChecked);

            // With one point placed and the pointer moved, Escape leaves
            // nothing behind.
            stage.Arm(DrawingKind.Segment);
            stage.Click(stage.InPlot(0.3, 0.3));
            stage.Window.MouseMove(stage.InPlot(0.5, 0.5));
            stage.Key(PhysicalKey.Escape);

            Assert.Equal(0, stage.Session.Drawings.Count);
            Assert.Null(stage.Session.Drawings.ArmedTool);
        });
    }

    [Fact]
    public void Typed_text_backspace_and_enter_reach_the_text_tool_through_the_chart()
    {
        OnThePlatform(stage =>
        {
            stage.Arm(DrawingKind.Text);
            stage.Click(stage.InPlot(0.4, 0.4));

            stage.Window.KeyTextInput("+50 ok");
            stage.Window.KeyTextInput("\t");
            stage.Key(PhysicalKey.Backspace);
            stage.Key(PhysicalKey.Enter);

            Drawing text = Assert.Single(stage.Session.Drawings.Items);
            Assert.Equal(DrawingKind.Text, text.Kind);
            Assert.Equal("+50 o", text.Text);
            Assert.Null(stage.Session.Drawings.ArmedTool);
        });
    }

    [Fact]
    public void A_pointer_move_over_the_chart_takes_the_focus_back_only_while_a_tool_is_armed()
    {
        OnThePlatform(stage =>
        {
            stage.Workspace.AddButton.Focus();
            Dispatcher.UIThread.RunJobs();
            stage.Window.MouseMove(stage.InPlot(0.5, 0.5));
            Dispatcher.UIThread.RunJobs();
            Assert.False(stage.Chart.IsFocused);

            stage.Arm(DrawingKind.Segment);
            stage.Workspace.AddButton.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.False(stage.Chart.IsFocused);

            stage.Window.MouseMove(stage.InPlot(0.6, 0.6));
            Dispatcher.UIThread.RunJobs();

            Assert.True(stage.Chart.IsFocused);
        });
    }

    [Fact]
    public void A_delivered_double_click_selects_the_drawing_shows_its_properties_and_delete_removes_it()
    {
        OnThePlatform(stage =>
        {
            stage.Arm(DrawingKind.HorizontalLine);
            stage.Click(stage.InPlot(0.2, 0.3));
            Assert.Equal(1, stage.Session.Drawings.Count);

            Point onTheLine = stage.InPlot(0.8, 0.3);
            stage.Click(onTheLine);
            stage.Click(onTheLine);

            Assert.Equal(1, stage.Session.Drawings.SelectedCount);
            Assert.False(stage.Session.View.CrosshairVisible);
            Assert.Contains("drawings: 1 (1 selected)", stage.Workspace.StatusText);

            // The property surface shows the drawing: its kind as plain
            // text and its colour in a field.
            Assert.Equal(2, stage.Workspace.PropertyRows.Children.Count);
            string[] kindRow = ((Panel)stage.Workspace.PropertyRows.Children[0]).Children
                .OfType<TextBlock>()
                .Select(text => text.Text ?? string.Empty)
                .ToArray();
            Assert.Equal(new[] { "Kind: ", "HorizontalLine" }, kindRow);
            TextBox colour = ((Panel)stage.Workspace.PropertyRows.Children[1]).Children.OfType<TextBox>().Single();
            Assert.Equal("#E9967A", colour.Text);

            // The double-click's own presses left the keys with the chart.
            stage.Key(PhysicalKey.Delete);

            Assert.Equal(0, stage.Session.Drawings.Count);
            Assert.Empty(stage.Workspace.PropertyRows.Children);
        });
    }

    [Fact]
    public void A_selected_drawing_is_dragged_by_delivered_events_and_the_view_does_not_pan()
    {
        OnThePlatform(stage =>
        {
            stage.Arm(DrawingKind.HorizontalLine);
            stage.Click(stage.InPlot(0.2, 0.3));
            Point onTheLine = stage.InPlot(0.8, 0.3);
            stage.Click(onTheLine);
            stage.Click(onTheLine);
            float pan = stage.Session.View.ViewPan;
            float panY = stage.Session.View.ViewPanY;
            float price = stage.Session.Drawings.Placements()[0].Points[0].Y;

            // Away from the last click, so this press opens a pair of its own.
            Point grab = stage.InPlot(0.5, 0.3);
            stage.Window.MouseDown(grab, MouseButton.Left, RawInputModifiers.Control);
            stage.Window.MouseMove(grab + new Vector(25, 40), RawInputModifiers.Control);
            stage.Window.MouseUp(grab + new Vector(25, 40), MouseButton.Left, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();

            Assert.True(stage.Session.Drawings.Placements()[0].Points[0].Y < price, "the line did not move down");
            Assert.Equal(pan, stage.Session.View.ViewPan);
            Assert.Equal(panY, stage.Session.View.ViewPanY);
        });
    }

    [Fact]
    public void With_no_tool_armed_and_no_drawing_under_the_pointer_the_chart_behaves_as_before()
    {
        OnThePlatform(stage =>
        {
            Point centre = stage.InPlot(0.5, 0.5);

            // A double-click toggles the crosshair.
            stage.Click(centre);
            stage.Click(centre);
            Assert.True(stage.Session.View.CrosshairVisible);

            // A Control-held drag pans by the drag's own pixels.
            Point from = stage.InPlot(0.3, 0.7);
            float pan = stage.Session.View.ViewPan;
            stage.Window.MouseDown(from, MouseButton.Left, RawInputModifiers.Control);
            stage.Window.MouseMove(from + new Vector(40, 0), RawInputModifiers.Control);
            stage.Window.MouseUp(from + new Vector(40, 0), MouseButton.Left, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(pan + 40f, stage.Session.View.ViewPan);

            Assert.Equal(0, stage.Session.Drawings.Count);
            Assert.Contains("tool: none", stage.Workspace.StatusText);
        });
    }

    [Fact]
    public void The_bound_sessions_hit_rule_measures_a_text_with_the_painters_own_font()
    {
        OnThePlatform(stage =>
        {
            Assert.Equal(
                HeadlessChartRenderer.MeasureDrawingText("note"),
                stage.Session.Drawings.MeasureText("note"));
            Assert.NotEqual(DrawingText.Estimate("note"), stage.Session.Drawings.MeasureText("note"));
        });
    }
}
