using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

// The framework's name for this one stays reachable under its qualified
// name; the file's plain name is the rewrite's own.
using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace fxpa.tests;

/// <summary>
/// The drawing tools as a trader works them: every step is a click on a
/// real button of the tool row, or a pointer or key event delivered to
/// the shown window, on the bundled history. Nothing here calls a drawing
/// rule - what is read back is what the trader would see: which button is
/// pressed in, what the hint says, what the pointer looks like, and what
/// is then on the chart.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class DrawingWorkflowTests
{
    private const string CursorHint = "Cursor: pick a tool to draw; drag the chart to pan";
    private const string CursorHintWithDrawings = "Cursor: click a drawing to select it; drag the chart to pan";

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

        public FxpaChart Chart => Workspace.Chart;

        public DrawingSet Drawings => Session.Drawings;

        public string Hint => Workspace.HintText;

        /// <summary>The tool whose button is pressed in, or none when it is the cursor's.</summary>
        public DrawingKind? Pressed
        {
            get
            {
                DrawingKind[] pressed = DrawingKinds.All
                    .Where(kind => Workspace.ToolButton(kind).IsChecked == true)
                    .ToArray();
                Assert.True(
                    pressed.Length + (Workspace.CursorButton.IsChecked == true ? 1 : 0) == 1,
                    "exactly one button of the tool row is pressed in at any time");
                return pressed.Length == 0 ? null : pressed[0];
            }
        }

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

        /// <summary>The window point half-way along a two-point drawing as it is now painted.</summary>
        public Point MiddleOf(int drawing)
        {
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            DrawingPlacement placement = Drawings.Placements()[drawing];
            Fxpa.Core.Charting.Pt from = Session.View.PixelAt(placement.Points[0]);
            Fxpa.Core.Charting.Pt to = Session.View.PixelAt(placement.Points[1]);
            return new Point(
                Math.Round(origin.X + (from.X + to.X) / 2), Math.Round(origin.Y + (from.Y + to.Y) / 2));
        }

        public void Move(Point to, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.MouseMove(to, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>A click as a hand makes it: the pointer arrives, then the button goes down and up.</summary>
        public void Click(Point at, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Move(at, modifiers);
            Window.MouseDown(at, MouseButton.Left, modifiers);
            Window.MouseUp(at, MouseButton.Left, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void RightClick(Point at)
        {
            Move(at);
            Window.MouseDown(at, MouseButton.Right);
            Window.MouseUp(at, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
        }

        public void Drag(Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Move(from, modifiers);
            Window.MouseDown(from, MouseButton.Left, modifiers);
            Window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2), modifiers);
            Window.MouseMove(to, modifiers);
            Window.MouseUp(to, MouseButton.Left, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void Key(PhysicalKey key)
        {
            Window.KeyPressQwerty(key, RawInputModifiers.None);
            Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        public void Type(string text)
        {
            Window.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        public void ClickTool(DrawingKind kind) => Click(Centre(Workspace.ToolButton(kind)));

        public void ClickCursor() => Click(Centre(Workspace.CursorButton));

        /// <summary>
        /// Runs the platform's own render pass, so the view carries the
        /// plot area of the chart as it now stands, and saves the frame
        /// the window then shows when pictures are asked for.
        /// </summary>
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

    /// <summary>
    /// The workspace on the bundled history, in a window the size the
    /// trader's own is when restored, shown and painted once.
    /// </summary>
    private static void OnThePlatform(string shots, Action<Stage> work)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl();
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);

            var window = new Window { Width = 1280, Height = 760, Content = workspace };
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
    public void The_cursor_is_pressed_in_until_a_tool_is_and_a_drawn_segment_hands_back_to_it()
    {
        OnThePlatform("segment", stage =>
        {
            Assert.Null(stage.Pressed);
            Assert.Null(stage.Drawings.ArmedTool);
            Assert.Equal(CursorHint, stage.Hint);
            // One row holds the cursor and the tools, the cursor first.
            var row = Assert.IsAssignableFrom<Panel>(stage.Workspace.CursorButton.Parent);
            int cursor = row.Children.IndexOf(stage.Workspace.CursorButton);
            foreach (DrawingKind kind in DrawingKinds.All)
            {
                Assert.True(
                    row.Children.IndexOf(stage.Workspace.ToolButton(kind)) > cursor,
                    $"{kind} does not follow the cursor in its row");
            }

            stage.ClickTool(DrawingKind.Segment);

            Assert.Equal(DrawingKind.Segment, stage.Pressed);
            Assert.Equal("Segment: click the start point (Esc cancels)", stage.Hint);

            // Over the plot the pointer is a crosshair; over the price
            // axis beside it a click would place nothing, and it is not.
            Point start = stage.InPlot(0.25, 0.30);
            stage.Move(start);
            Assert.Equal(DrawingPointer.Crosshair, stage.Chart.Pointer);
            Assert.NotNull(stage.Chart.Cursor);
            stage.Shot("armed");

            stage.Click(start);

            Assert.Equal(DrawingKind.Segment, stage.Pressed);
            Assert.Equal("Segment: click the end point (Esc cancels)", stage.Hint);
            Assert.Equal(0, stage.Drawings.Count);

            // The segment so far follows the pointer.
            Point end = stage.InPlot(0.60, 0.65);
            stage.Move(end);
            DrawingPlacement preview = Assert.Single(stage.Drawings.Placements());
            Assert.True(preview.Building);
            stage.Shot("start-placed");

            stage.Click(end);

            Assert.Null(stage.Pressed);
            Assert.Null(stage.Drawings.ArmedTool);
            Assert.Equal(1, stage.Drawings.Count);
            Assert.Equal(DrawingKind.Segment, stage.Drawings.Items[0].Kind);
            Assert.Equal(0, stage.Drawings.SelectedCount);
            Assert.Equal(CursorHintWithDrawings, stage.Hint);

            // Back at the cursor the pointer is the arrow on empty plot.
            stage.Move(stage.InPlot(0.80, 0.20));
            Assert.Equal(DrawingPointer.Arrow, stage.Chart.Pointer);
            Assert.Null(stage.Chart.Cursor);
            stage.Shot("drawn");
        });
    }

    [Fact]
    public void A_click_on_another_tool_arms_it_at_once_and_the_first_is_no_longer_armed()
    {
        OnThePlatform("switch", stage =>
        {
            stage.ClickTool(DrawingKind.Text);
            Assert.Equal(DrawingKind.Text, stage.Pressed);
            Assert.Equal(DrawingKind.Text, stage.Drawings.ArmedTool);
            stage.Shot("text-armed");

            stage.ClickTool(DrawingKind.Segment);

            Assert.Equal(DrawingKind.Segment, stage.Pressed);
            Assert.Equal(DrawingKind.Segment, stage.Drawings.ArmedTool);
            Assert.False(stage.Workspace.ToolButton(DrawingKind.Text).IsChecked);
            Assert.Equal("Segment: click the start point (Esc cancels)", stage.Hint);
            stage.Shot("segment-armed-instead");

            // Every tool takes over from every other, a half-drawn one
            // included: its one placed point is abandoned.
            stage.Click(stage.InPlot(0.30, 0.40));
            foreach (DrawingKind kind in DrawingKinds.All.Reverse())
            {
                stage.ClickTool(kind);

                Assert.Equal(kind, stage.Pressed);
                Assert.Equal(kind, stage.Drawings.ArmedTool);
                Assert.Equal(0, stage.Drawings.Count);
            }

            // The segment armed last starts from nothing: two clicks, and
            // it runs between those two and not from the abandoned point.
            stage.Click(stage.InPlot(0.50, 0.50));
            stage.Click(stage.InPlot(0.70, 0.60));

            Drawing segment = Assert.Single(stage.Drawings.Items);
            Assert.Equal(DrawingKind.Segment, segment.Kind);
            Assert.Null(stage.Pressed);
        });
    }

    [Fact]
    public void A_second_click_on_the_armed_tool_returns_to_the_cursor_and_so_does_the_cursor_button()
    {
        OnThePlatform("toggle", stage =>
        {
            stage.ClickTool(DrawingKind.Line);
            Assert.Equal(DrawingKind.Line, stage.Pressed);
            stage.Shot("line-armed");

            // The pointer leaves the button and comes back, as a hand
            // does: the second click is a click of its own.
            stage.Move(stage.InPlot(0.5, 0.5));
            stage.ClickTool(DrawingKind.Line);

            Assert.Null(stage.Pressed);
            Assert.Null(stage.Drawings.ArmedTool);
            Assert.Equal(CursorHint, stage.Hint);
            stage.Shot("line-clicked-twice");

            // With a point already placed the cursor's own button puts
            // the tool down and leaves nothing behind.
            stage.ClickTool(DrawingKind.Line);
            stage.Click(stage.InPlot(0.30, 0.30));
            stage.Move(stage.InPlot(0.50, 0.60));
            stage.ClickCursor();

            Assert.Null(stage.Pressed);
            Assert.Null(stage.Drawings.ArmedTool);
            Assert.Equal(0, stage.Drawings.Count);
            Assert.Empty(stage.Drawings.Placements());

            // A click on the cursor while it is already the one pressed
            // in leaves it pressed in.
            stage.Move(stage.InPlot(0.5, 0.5));
            stage.ClickCursor();
            Assert.Null(stage.Pressed);
        });
    }

    [Fact]
    public void Escape_cancels_the_armed_tool_and_leaves_no_drawing()
    {
        OnThePlatform("escape", stage =>
        {
            stage.ClickTool(DrawingKind.FibonacciRetracement);
            Assert.Equal("Fibonacci retracement: click where the move starts (Esc cancels)", stage.Hint);

            stage.Key(PhysicalKey.Escape);

            Assert.Null(stage.Pressed);
            Assert.Null(stage.Drawings.ArmedTool);
            Assert.Equal(0, stage.Drawings.Count);
            Assert.Equal(CursorHint, stage.Hint);

            // With the first point placed and the retracement following
            // the pointer, Escape leaves nothing on the chart.
            stage.ClickTool(DrawingKind.FibonacciRetracement);
            stage.Click(stage.InPlot(0.30, 0.30));
            Assert.Equal("Fibonacci retracement: click where the move ends (Esc cancels)", stage.Hint);
            stage.Move(stage.InPlot(0.60, 0.70));
            Assert.Single(stage.Drawings.Placements());
            stage.Shot("fib-start-placed");

            stage.Key(PhysicalKey.Escape);

            Assert.Null(stage.Pressed);
            Assert.Equal(0, stage.Drawings.Count);
            Assert.Empty(stage.Drawings.Placements());
            stage.Shot("fib-escaped");

            // Escape finds the armed tool wherever in the workspace the
            // keys are: here they are parked on the period chooser.
            stage.ClickTool(DrawingKind.FibonacciRetracement);
            Assert.True(stage.Workspace.PeriodChooser.Focus());
            Dispatcher.UIThread.RunJobs();
            Assert.False(stage.Chart.IsFocused);

            stage.Key(PhysicalKey.Escape);

            Assert.Null(stage.Pressed);
            Assert.Null(stage.Drawings.ArmedTool);
        });
    }

    [Fact]
    public void A_right_click_with_a_tool_armed_cancels_it_and_opens_no_menu()
    {
        OnThePlatform("right-click", stage =>
        {
            ContextMenu menu = Assert.IsType<ContextMenu>(stage.Chart.ContextMenu);

            stage.ClickTool(DrawingKind.Segment);
            stage.Click(stage.InPlot(0.30, 0.30));
            stage.Move(stage.InPlot(0.50, 0.50));
            stage.Shot("segment-half-drawn");

            stage.RightClick(stage.InPlot(0.55, 0.55));

            Assert.Null(stage.Pressed);
            Assert.Null(stage.Drawings.ArmedTool);
            Assert.Equal(0, stage.Drawings.Count);
            Assert.Empty(stage.Drawings.Placements());
            Assert.False(menu.IsOpen, "the right click that cancelled the tool also opened the menu");
            stage.Shot("cancelled-no-menu");

            // The next right click, with no tool armed, is the menu's.
            stage.RightClick(stage.InPlot(0.60, 0.60));

            Assert.True(menu.IsOpen, "with no tool armed a right click opens the chart's menu");
            stage.Shot("next-right-click-opens-the-menu");
            menu.Close();
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact]
    public void Shift_held_on_the_finishing_click_keeps_the_tool_armed_for_another()
    {
        OnThePlatform("shift", stage =>
        {
            stage.ClickTool(DrawingKind.HorizontalLine);
            Assert.Equal("Horizontal line: click the price level (Esc cancels)", stage.Hint);

            stage.Click(stage.InPlot(0.30, 0.20), RawInputModifiers.Shift);

            Assert.Equal(1, stage.Drawings.Count);
            Assert.Equal(DrawingKind.HorizontalLine, stage.Pressed);
            Assert.Equal(DrawingKind.HorizontalLine, stage.Drawings.ArmedTool);
            Assert.Equal("Horizontal line: click the price level (Esc cancels)", stage.Hint);

            stage.Click(stage.InPlot(0.40, 0.45), RawInputModifiers.Shift);
            Assert.Equal(2, stage.Drawings.Count);
            Assert.Equal(DrawingKind.HorizontalLine, stage.Pressed);
            stage.Shot("two-levels-tool-kept");

            // Without Shift the next one is the last.
            stage.Click(stage.InPlot(0.50, 0.70));

            Assert.Equal(3, stage.Drawings.Count);
            Assert.Null(stage.Pressed);
            Assert.All(stage.Drawings.Items, drawing => Assert.Equal(DrawingKind.HorizontalLine, drawing.Kind));

            // On a two-point tool it is the second click's Shift that
            // counts: held on the first alone, it keeps nothing.
            stage.ClickTool(DrawingKind.Segment);
            stage.Click(stage.InPlot(0.20, 0.30), RawInputModifiers.Shift);
            stage.Click(stage.InPlot(0.30, 0.40));
            Assert.Equal(4, stage.Drawings.Count);
            Assert.Null(stage.Pressed);

            stage.ClickTool(DrawingKind.Segment);
            stage.Click(stage.InPlot(0.60, 0.30));
            stage.Click(stage.InPlot(0.70, 0.40), RawInputModifiers.Shift);
            Assert.Equal(5, stage.Drawings.Count);
            Assert.Equal(DrawingKind.Segment, stage.Pressed);
            Assert.Equal("Segment: click the start point (Esc cancels)", stage.Hint);
        });
    }

    [Fact]
    public void The_text_tool_opens_a_visible_focused_field_at_the_click_and_enter_places_what_was_typed()
    {
        OnThePlatform("text", stage =>
        {
            TextBox field = stage.Chart.TextEntry;
            Assert.False(field.IsVisible);

            stage.ClickTool(DrawingKind.Text);
            Assert.Equal("Text: click where the note goes (Esc cancels)", stage.Hint);
            Assert.False(field.IsVisible);

            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            Point at = stage.InPlot(0.40, 0.30);
            stage.Click(at);

            // The field stands on the chart at the click, takes the keys
            // and says what to do.
            Assert.True(field.IsVisible);
            Assert.True(field.IsFocused);
            Assert.Equal(DrawingKind.Text, stage.Pressed);
            Assert.Equal("Text: type the note, then press Enter (Esc cancels)", stage.Hint);
            Point placed = field.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            Assert.InRange(placed.X, at.X - 8, at.X);
            Assert.InRange(placed.Y, at.Y - 8, at.Y);
            Assert.True(field.Bounds.Width >= 150 && field.Bounds.Height >= 16, "the field is too small to type in");
            Assert.Equal(0, stage.Drawings.Count);
            stage.Shot("field-open");

            // Moving the pointer over the chart does not take the keys
            // away from the field.
            stage.Move(stage.InPlot(0.70, 0.70));
            Assert.True(field.IsFocused);

            // The wheel moves the bars, and the field goes with its bar.
            stage.Window.MouseWheel(stage.InPlot(0.70, 0.70), new Vector(0, -1));
            Dispatcher.UIThread.RunJobs();
            Fxpa.Core.Charting.Pt bar = stage.Drawings.TextEntry!.Value;
            Point wheeled = field.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            Assert.True(Math.Abs(bar.X - (at.X - origin.X)) > 20, "the wheel did not move the bars");
            Assert.Equal(bar.X - (at.X - origin.X), wheeled.X - placed.X, 0);
            Assert.Equal(bar.Y - (at.Y - origin.Y), wheeled.Y - placed.Y, 0);
            Assert.True(field.IsFocused);
            stage.Window.MouseWheel(stage.InPlot(0.70, 0.70), new Vector(0, 1));
            Dispatcher.UIThread.RunJobs();

            stage.Type("Break of 1.566");
            Assert.Equal("Break of 1.566", field.Text);
            stage.Key(PhysicalKey.Backspace);
            Assert.Equal("Break of 1.56", field.Text);
            stage.Shot("typed");

            stage.Key(PhysicalKey.Enter);

            Drawing text = Assert.Single(stage.Drawings.Items);
            Assert.Equal(DrawingKind.Text, text.Kind);
            Assert.Equal("Break of 1.56", text.Text);
            Assert.False(field.IsVisible);
            Assert.Null(stage.Pressed);
            Assert.True(stage.Chart.IsFocused, "the keys did not come back to the chart");
            stage.Shot("placed");

            // The text stands where the field stood.
            DrawingPlacement placement = Assert.Single(stage.Drawings.Placements());
            Fxpa.Core.Charting.Pt pixel = stage.Session.View.PixelAt(placement.Points[0]);
            Assert.Equal(at.X - origin.X, pixel.X, 0);
            Assert.Equal(at.Y - origin.Y, pixel.Y, 0);
        });
    }

    [Fact]
    public void A_note_typed_over_in_the_properties_reads_the_new_words_on_the_chart()
    {
        OnThePlatform("text-edited", stage =>
        {
            stage.ClickTool(DrawingKind.Text);
            Point at = stage.InPlot(0.40, 0.30);
            stage.Click(at);
            stage.Type("Break");
            stage.Key(PhysicalKey.Enter);
            Drawing note = Assert.Single(stage.Drawings.Items);

            stage.Click(at + new Vector(4, 4));
            Assert.True(note.Selected);
            TextBox row = Assert.Single(
                stage.Workspace.PropertyRows.GetVisualDescendants().OfType<TextBox>(),
                box => box.Text == "Break");

            stage.Click(stage.Centre(row));
            Assert.True(row.IsFocused, "the click did not put the caret in the row");
            stage.Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
            stage.Window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.Control);
            stage.Type("Breakout");

            Assert.Equal("Breakout", note.Text);
            stage.Shot("typed-over");
        });
    }

    [Fact]
    public void Escape_cancels_a_text_and_an_empty_one_places_nothing()
    {
        OnThePlatform("text-cancel", stage =>
        {
            TextBox field = stage.Chart.TextEntry;

            stage.ClickTool(DrawingKind.Text);
            stage.Click(stage.InPlot(0.40, 0.30));
            stage.Type("never mind");
            Assert.True(field.IsVisible);
            stage.Shot("typed");

            stage.Key(PhysicalKey.Escape);

            Assert.False(field.IsVisible);
            Assert.Equal(0, stage.Drawings.Count);
            Assert.Null(stage.Pressed);
            Assert.True(stage.Chart.IsFocused);
            stage.Shot("escaped-nothing-placed");

            // Enter on an empty field, and on one holding only spaces.
            foreach (string nothing in new[] { string.Empty, "   " })
            {
                stage.ClickTool(DrawingKind.Text);
                stage.Click(stage.InPlot(0.50, 0.50));
                Assert.True(field.IsVisible);
                Assert.Equal(string.Empty, field.Text);
                stage.Type(nothing);

                stage.Key(PhysicalKey.Enter);

                Assert.False(field.IsVisible);
                Assert.Equal(0, stage.Drawings.Count);
                Assert.Null(stage.Pressed);

                // Away from the tool's button before the next click on it.
                stage.Move(stage.InPlot(0.2, 0.8));
            }

            // A right click on the chart cancels it too, with no menu.
            stage.ClickTool(DrawingKind.Text);
            stage.Click(stage.InPlot(0.60, 0.40));
            stage.Type("nor this");
            stage.RightClick(stage.InPlot(0.30, 0.70));

            Assert.False(field.IsVisible);
            Assert.Equal(0, stage.Drawings.Count);
            Assert.Null(stage.Pressed);
            Assert.False(stage.Chart.ContextMenu!.IsOpen);
        });
    }

    [Fact]
    public void A_click_elsewhere_places_the_typed_text()
    {
        OnThePlatform("text-click-away", stage =>
        {
            TextBox field = stage.Chart.TextEntry;

            // A click on empty plot.
            stage.ClickTool(DrawingKind.Text);
            stage.Click(stage.InPlot(0.40, 0.30));
            stage.Type("support");
            stage.Click(stage.InPlot(0.75, 0.75));

            Assert.Equal("support", Assert.Single(stage.Drawings.Items).Text);
            Assert.False(field.IsVisible);
            Assert.Null(stage.Pressed);
            stage.Shot("placed-by-a-click-elsewhere");

            // A click on another tool: what was typed is kept, and the
            // tool clicked is the one armed.
            stage.ClickTool(DrawingKind.Text);
            stage.Click(stage.InPlot(0.30, 0.60));
            stage.Type("resistance");
            stage.ClickTool(DrawingKind.Segment);

            Assert.Equal(2, stage.Drawings.Count);
            Assert.Equal("resistance", stage.Drawings.Items[1].Text);
            Assert.False(field.IsVisible);
            Assert.Equal(DrawingKind.Segment, stage.Pressed);
            stage.Shot("placed-by-a-click-on-segment");

            // With Shift held on the placing click the text tool stays
            // armed, and the click that places one note opens the next.
            stage.ClickTool(DrawingKind.Text);
            stage.Click(stage.InPlot(0.20, 0.20), RawInputModifiers.Shift);
            stage.Type("one");
            stage.Click(stage.InPlot(0.60, 0.20));

            Assert.Equal(3, stage.Drawings.Count);
            Assert.Equal("one", stage.Drawings.Items[2].Text);
            Assert.Equal(DrawingKind.Text, stage.Pressed);
            Assert.True(field.IsVisible);
            Assert.True(field.IsFocused);
            Assert.Equal(string.Empty, field.Text);
            stage.Shot("shift-kept-the-tool-next-field-open");

            stage.Type("two");
            stage.Key(PhysicalKey.Enter);

            Assert.Equal(4, stage.Drawings.Count);
            Assert.Equal("two", stage.Drawings.Items[3].Text);
            Assert.Null(stage.Pressed);
        });
    }

    [Fact]
    public void A_click_selects_a_drawing_control_click_adds_one_a_drag_moves_them_and_delete_removes_them()
    {
        OnThePlatform("select", stage =>
        {
            stage.ClickTool(DrawingKind.HorizontalLine);
            stage.Click(stage.InPlot(0.20, 0.30));
            stage.ClickTool(DrawingKind.VerticalLine);
            stage.Click(stage.InPlot(0.40, 0.60));
            Assert.Equal(2, stage.Drawings.Count);
            Assert.Equal(0, stage.Drawings.SelectedCount);
            Assert.Equal(CursorHintWithDrawings, stage.Hint);

            // Over a drawing the pointer is a hand; off it, the arrow.
            Point onTheLevel = stage.InPlot(0.80, 0.30);
            stage.Move(stage.InPlot(0.80, 0.50));
            Assert.Equal(DrawingPointer.Arrow, stage.Chart.Pointer);
            stage.Move(onTheLevel);
            Assert.Equal(DrawingPointer.Hand, stage.Chart.Pointer);

            // One click selects: no double-click, and the crosshair is
            // left alone.
            stage.Click(onTheLevel);

            Assert.True(stage.Drawings.Items[0].Selected);
            Assert.Equal(1, stage.Drawings.SelectedCount);
            Assert.False(stage.Session.View.CrosshairVisible);
            Assert.Equal("1 drawing selected: drag to move it, Delete removes it", stage.Hint);
            Assert.Equal(2, stage.Workspace.PropertyRows.Children.Count);
            stage.Shot("one-selected");

            stage.Click(stage.InPlot(0.40, 0.85), RawInputModifiers.Control);

            Assert.Equal(2, stage.Drawings.SelectedCount);
            Assert.Equal("2 drawings selected: drag to move them, Delete removes them", stage.Hint);
            stage.Shot("two-selected");

            // A drag begun on one of them moves both, and the view stays.
            float pan = stage.Session.View.ViewPan;
            float level = stage.Drawings.Placements()[0].Points[0].Y;
            float moment = stage.Drawings.Placements()[1].Points[0].X;
            Point grab = stage.InPlot(0.60, 0.30);
            stage.Drag(grab, grab + new Vector(60, 50));

            Assert.True(stage.Drawings.Placements()[0].Points[0].Y < level, "the level did not move down");
            Assert.True(stage.Drawings.Placements()[1].Points[0].X > moment, "the moment did not move right");
            Assert.Equal(pan, stage.Session.View.ViewPan);
            Assert.Equal(2, stage.Drawings.SelectedCount);
            stage.Shot("both-dragged");

            stage.Key(PhysicalKey.Delete);

            Assert.Equal(0, stage.Drawings.Count);
            Assert.Empty(stage.Workspace.PropertyRows.Children);
            Assert.Equal(CursorHint, stage.Hint);
        });
    }

    [Fact]
    public void A_drawing_is_selected_and_dragged_in_one_gesture_and_a_click_on_empty_plot_clears_the_selection()
    {
        OnThePlatform("drag", stage =>
        {
            stage.ClickTool(DrawingKind.Segment);
            stage.Click(stage.InPlot(0.30, 0.30));
            stage.Click(stage.InPlot(0.50, 0.50));
            Drawing segment = Assert.Single(stage.Drawings.Items);
            DrawingAnchor[] drawn = segment.Anchors.ToArray();

            // Press on the unselected segment's middle and drag: it is
            // selected by the press and moves whole.
            Point middle = stage.InPlot(0.40, 0.40);
            stage.Drag(middle, middle + new Vector(80, -40));

            Assert.True(segment.Selected);
            Assert.True(segment.Anchors[0].Time > drawn[0].Time && segment.Anchors[1].Time > drawn[1].Time);
            Assert.True(segment.Anchors[0].Price > drawn[0].Price && segment.Anchors[1].Price > drawn[1].Price);

            // Dragged by an end, only that end moves.
            DrawingAnchor[] moved = segment.Anchors.ToArray();
            Point end = stage.InPlot(0.50, 0.50) + new Vector(80, -40);
            stage.Drag(end, end + new Vector(40, 60));

            Assert.Equal(moved[0], segment.Anchors[0]);
            Assert.NotEqual(moved[1], segment.Anchors[1]);
            stage.Shot("end-dragged");

            // A drag on empty plot pans, or tries to, and keeps the
            // selection; a click there clears it.
            Point empty = stage.InPlot(0.15, 0.85);
            stage.Drag(empty, empty + new Vector(50, 0));
            Assert.True(segment.Selected);

            stage.Click(stage.InPlot(0.85, 0.90));

            Assert.False(segment.Selected);
            Assert.Equal(0, stage.Drawings.SelectedCount);
            Assert.Equal(CursorHintWithDrawings, stage.Hint);
            Assert.Equal(1, stage.Drawings.Count);

            // Escape clears a selection as well.
            stage.Shot("deselected");
            stage.Click(stage.MiddleOf(0));
            Assert.True(segment.Selected);
            stage.Key(PhysicalKey.Escape);
            Assert.False(segment.Selected);
            Assert.Equal(1, stage.Drawings.Count);
        });
    }

    [Fact]
    public void A_double_click_made_while_drawing_or_on_a_drawing_leaves_the_crosshair_alone()
    {
        OnThePlatform("double-click", stage =>
        {
            // A double-click with a two-point tool places the start and
            // no more: an end on top of it would leave nothing to see.
            Point twice = stage.InPlot(0.30, 0.30);
            stage.ClickTool(DrawingKind.Segment);
            stage.Click(twice);
            stage.Click(twice);

            Assert.Equal(0, stage.Drawings.Count);
            Assert.Equal(DrawingKind.Segment, stage.Pressed);
            Assert.Equal("Segment: click the end point (Esc cancels)", stage.Hint);
            Assert.False(stage.Session.View.CrosshairVisible);

            stage.Click(stage.InPlot(0.45, 0.40));

            Assert.Equal(1, stage.Drawings.Count);
            Assert.Null(stage.Pressed);
            Assert.False(stage.Session.View.CrosshairVisible);

            // A one-point tool takes the first; the second, landing on the
            // new line, neither selects it nor toggles anything.
            Point level = stage.InPlot(0.60, 0.60);
            stage.ClickTool(DrawingKind.HorizontalLine);
            stage.Click(level);
            stage.Click(level);

            Assert.Equal(2, stage.Drawings.Count);
            Assert.Equal(0, stage.Drawings.SelectedCount);
            Assert.False(stage.Session.View.CrosshairVisible);

            // With the cursor, a double-click on a drawing selects it and
            // toggles nothing.
            Point onTheLevel = stage.InPlot(0.80, 0.60);
            stage.Click(onTheLevel);
            stage.Click(onTheLevel);

            Assert.Equal(1, stage.Drawings.SelectedCount);
            Assert.False(stage.Session.View.CrosshairVisible);

            // On empty plot it toggles the crosshair, as it always has.
            Point empty = stage.InPlot(0.85, 0.15);
            stage.Click(empty);
            stage.Click(empty);

            Assert.True(stage.Session.View.CrosshairVisible);
            Assert.Equal(0, stage.Drawings.SelectedCount);
            stage.Move(stage.InPlot(0.75, 0.25));
            stage.Shot("crosshair-on");
        });
    }

    [Fact]
    public void The_hint_says_each_tools_next_step_and_each_button_says_how_to_cancel()
    {
        OnThePlatform("hints", stage =>
        {
            var steps = new (DrawingKind Kind, string Name, string First, string? Second)[]
            {
                (DrawingKind.Segment, "Segment", "click the start point", "click the end point"),
                (DrawingKind.Line, "Line", "click a first point on the line", "click a second point on the line"),
                (DrawingKind.HorizontalLine, "Horizontal line", "click the price level", null),
                (DrawingKind.VerticalLine, "Vertical line", "click the bar", null),
                (DrawingKind.FibonacciRetracement, "Fibonacci retracement", "click where the move starts", "click where the move ends"),
                (DrawingKind.Text, "Text", "click where the note goes", "type the note, then press Enter"),
            };

            Assert.Contains("select", Assert.IsType<string>(ToolTip.GetTip(stage.Workspace.CursorButton)));

            double across = 0.15;
            foreach ((DrawingKind kind, string name, string first, string? second) in steps)
            {
                ToggleButton button = stage.Workspace.ToolButton(kind);
                string tip = Assert.IsType<string>(ToolTip.GetTip(button));
                Assert.Contains("Esc", tip);
                Assert.Contains("right click", tip);
                Assert.Contains("Shift", tip);

                stage.ClickTool(kind);
                Assert.Equal($"{name}: {first} (Esc cancels)", stage.Hint);

                if (second is not null)
                {
                    stage.Click(stage.InPlot(across, 0.35));
                    Assert.Equal($"{name}: {second} (Esc cancels)", stage.Hint);
                }

                stage.Shot(kind.ToString());
                stage.Key(PhysicalKey.Escape);
                Assert.Equal(CursorHint, stage.Hint);
                across += 0.12;
            }

            Assert.Equal(0, stage.Drawings.Count);
        });
    }

    [Fact]
    public void An_armed_tool_shows_a_crosshair_over_the_plot_only_and_a_level_follows_the_pointer_before_its_click()
    {
        OnThePlatform("pointer", stage =>
        {
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            PixelRect plot = stage.Session.View.PlotArea;
            var onThePriceAxis = new Point(origin.X + plot.X / 2, origin.Y + plot.Y + plot.Height / 2);

            stage.Move(stage.InPlot(0.5, 0.5));
            Assert.Equal(DrawingPointer.Arrow, stage.Chart.Pointer);

            stage.ClickTool(DrawingKind.HorizontalLine);
            stage.Move(stage.InPlot(0.5, 0.4));

            Assert.Equal(DrawingPointer.Crosshair, stage.Chart.Pointer);
            DrawingPlacement preview = Assert.Single(stage.Drawings.Placements());
            Assert.True(preview.Building);
            Assert.Equal(DrawingKind.HorizontalLine, preview.Kind);
            stage.Shot("level-follows-the-pointer");

            // On the price axis a click would place nothing.
            stage.Move(onThePriceAxis);
            Assert.Equal(DrawingPointer.Arrow, stage.Chart.Pointer);
            Assert.Empty(stage.Drawings.Placements());

            stage.Click(onThePriceAxis);
            Assert.Equal(0, stage.Drawings.Count);
            Assert.Equal(DrawingKind.HorizontalLine, stage.Pressed);

            // Escape with the pointer still over the plot gives the arrow
            // back without waiting for the pointer to move.
            stage.Move(stage.InPlot(0.5, 0.4));
            Assert.Equal(DrawingPointer.Crosshair, stage.Chart.Pointer);
            stage.Key(PhysicalKey.Escape);
            Assert.Equal(DrawingPointer.Arrow, stage.Chart.Pointer);
            Assert.Empty(stage.Drawings.Placements());
        });
    }

    [Fact]
    public void A_tool_clicked_on_a_symbol_with_no_history_is_not_pressed_in_and_the_hint_says_why()
    {
        OnThePlatform("refused", stage =>
        {
            ComboBox symbols = stage.Workspace.SessionChooser;
            stage.Click(stage.Centre(symbols));
            stage.Click(stage.Centre(symbols.ContainerFromIndex(
                stage.Workspace.Editor.Symbols.ToList().IndexOf(Symbol.USDJPY))!));
            Assert.Equal(Symbol.USDJPY, stage.Workspace.Editor.Session!.Symbol);
            Assert.Empty(stage.Workspace.Editor.Session.Bars);

            stage.ClickTool(DrawingKind.Line);

            Assert.Null(stage.Pressed);
            Assert.Null(stage.Workspace.Editor.ArmedTool);
            Assert.Equal("Nothing to draw on: " + DrawingSet.NoBarsRefusal, stage.Hint);
            stage.Shot("refused");
        });
    }
}
