using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The end of the chart as the trader meets it in the window: the room
/// right of the newest bar, the way back to that bar, and the switch
/// that lets a drag go past it.
/// </summary>
public class ViewEndWorkflowTests
{
    private static void OnThePlatform(string shots, Action<WindowStage> work, int width = 1280, int height = 760)
        => WindowStage.Run("view-end-" + shots, work, width, height);

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 760)]
    public void The_newest_bar_stands_clear_of_the_charts_edge_at_every_period_with_no_replay(int width, int height)
    {
        OnThePlatform($"room-{width}", stage =>
        {
            foreach (Interval period in new[] { Interval.MIN1, Interval.MIN15, Interval.MIN60, Interval.DAY1 })
            {
                stage.Workspace.Editor.ChoosePeriod(period);
                stage.Settle();
                stage.Settle();
                ChartViewState view = stage.Session.View;
                Fxpa.Core.Charting.PixelRect plot = view.PlotArea;

                Assert.False(stage.Session.Replay.IsActive);
                Assert.Equal(48f, stage.Room, 1);

                // The room is empty of candles, and the oldest bar of a
                // series the plot can hold whole is not pushed off its
                // left edge to make it.
                float first = view.PixelAt(new Pt(0f, 0f)).X;
                Assert.True(
                    first <= plot.X + 0.5f || stage.Session.Bars.Count * view.Pitch * view.ViewZoom <= plot.Width - 48f + 0.5f,
                    $"at {period} the first bar is at {first} and the plot starts at {plot.X}");
                if (stage.Session.Bars.Count < plot.Width - 48f)
                {
                    Assert.InRange(first, plot.X - 0.5f, plot.X + 0.5f);
                }

                stage.Shot($"{period}");
            }
        }, width, height);
    }

    [Fact]
    public void End_and_the_chart_menu_bring_the_newest_bar_back_and_a_box_keeps_the_key_to_itself()
    {
        OnThePlatform("newest", stage =>
        {
            ChartViewState view = stage.Session.View;
            Assert.True(view.EndsAtTheLimit);

            // Six notches toward the older bars.
            stage.Wheel(stage.InPlot(0.5, 0.5), -6);
            Assert.False(view.EndsAtTheLimit);
            Assert.True(stage.Room < -500f, "the wheel did not leave the newest bars");
            stage.Shot("among-the-older-bars");

            stage.Key(PhysicalKey.End);
            Assert.True(view.EndsAtTheLimit);
            Assert.Equal(48f, stage.Room, 1);
            stage.Shot("end-pressed");

            // In a box of the ticket End is the caret's key, and the
            // chart stays where it is.
            stage.Wheel(stage.InPlot(0.5, 0.5), -6);
            float left = view.DrawingSpaceWindow().X;
            stage.Click(stage.Workspace.TicketLots);
            Assert.True(stage.Workspace.TicketLots.IsFocused);
            stage.Key(PhysicalKey.End);
            Assert.Equal(left, view.DrawingSpaceWindow().X);
            Assert.False(view.EndsAtTheLimit);

            // The menu's item does what the key does, and says the key.
            MenuItem item = stage.ChooseFromMenu("Chart", "Go to newest bar");
            Assert.Equal(new KeyGesture(Avalonia.Input.Key.End), item.InputGesture);
            Assert.True(view.EndsAtTheLimit);
            Assert.Equal(48f, stage.Room, 1);
        });
    }

    [Fact]
    public void End_in_the_indicator_list_goes_to_the_lists_last_row_and_the_chart_stays()
    {
        OnThePlatform("newest-and-a-list", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            ListBox list = stage.Workspace.IndicatorList;
            ChartViewState view = stage.Session.View;
            stage.Wheel(stage.InPlot(0.5, 0.5), -6);
            float left = view.DrawingSpaceWindow().X;

            stage.Click((Control)list.ContainerFromIndex(0)!);
            Assert.Equal(0, list.SelectedIndex);
            Assert.True(list.IsKeyboardFocusWithin);
            stage.Key(PhysicalKey.End);

            Assert.Equal(1, list.SelectedIndex);
            Assert.Equal(left, view.DrawingSpaceWindow().X);
            Assert.False(view.EndsAtTheLimit);
        });
    }

    [Fact]
    public void A_replay_left_behind_is_followed_again_from_the_newest_bar()
    {
        OnThePlatform("newest-in-a-replay", stage =>
        {
            stage.Click(stage.Workspace.ReplayPlayButton);
            stage.Pulse(3);
            Assert.Equal(48f, stage.Room, 1);

            // The trader goes back to look at older bars: the replay
            // goes on and the chart stays with them.
            stage.Wheel(stage.InPlot(0.5, 0.5), -4);
            float left = stage.Session.View.DrawingSpaceWindow().X;
            stage.Pulse(3);
            Assert.Equal(left, stage.Session.View.DrawingSpaceWindow().X, 1);
            Assert.True(stage.Room < -100f, "the chart went back to the newest bar by itself");

            stage.Key(PhysicalKey.End);
            Assert.Equal(48f, stage.Room, 1);
            stage.Pulse(3);
            Assert.Equal(48f, stage.Room, 1);
            stage.Shot("followed-again");
        });
    }

    [Fact]
    public void Limit_view_holds_a_drag_at_the_newest_bar_until_the_chart_menu_lets_it_go()
    {
        OnThePlatform("limit", stage =>
        {
            ChartViewState view = stage.Session.View;
            Point from = stage.InPlot(0.7, 0.5);
            var to = new Point(from.X - 300, from.Y);

            // Ticked from the start: a drag toward the future moves nothing.
            Assert.True(stage.Workspace.Editor.LimitView);
            stage.Drag(from, to);
            Assert.Equal(48f, stage.Room, 1);

            MenuItem item = stage.ChooseFromMenu("Chart", "Limit view");
            Assert.False(item.IsChecked);
            Assert.False(stage.Workspace.Editor.LimitView);

            // Unticked, the same drag carries the newest bar 300 columns
            // left, and leaves the plot empty behind it.
            stage.Drag(from, to);
            Assert.Equal(348f, stage.Room, 1);
            stage.Shot("past-the-newest-bar");

            // The wheel is free the same way.
            stage.Wheel(stage.InPlot(0.5, 0.5), 2);
            Assert.True(stage.Room > 348f, "the wheel was held at the newest bar with the limit off");

            // Ticked again, the chart comes back to its bars at once.
            item = stage.ChooseFromMenu("Chart", "Limit view");
            Assert.True(item.IsChecked);
            Assert.Equal(48f, stage.Room, 1);
            stage.Shot("held-again");

            // A drag with Control held goes past the bars whatever the
            // switch says, as it always did.
            stage.Move(from);
            stage.Window.MouseDown(from, MouseButton.Left, RawInputModifiers.Control);
            stage.Window.MouseMove(new Point(from.X - 150, from.Y), RawInputModifiers.Control | RawInputModifiers.LeftMouseButton);
            stage.Window.MouseMove(to, RawInputModifiers.Control | RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(to, MouseButton.Left, RawInputModifiers.Control);
            stage.Settle();
            Assert.True(stage.Room > 300f, "a drag with Control held was held at the newest bar");
        });
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1024, 640)]
    [InlineData(1280, 760)]
    public void No_time_is_cut_by_the_charts_right_edge(int width, int height)
    {
        OnThePlatform($"times-{width}", stage =>
        {
            // The chart carried toward the older bars twenty pixels at
            // a time: each time on the axis comes to the right edge.
            int leftOut = 0;
            for (int step = 0; step < 12; step++)
            {
                Point from = stage.InPlot(0.3, 0.5);
                stage.Drag(from, new Point(from.X + 20, from.Y));

                PaneSurface pane = stage.Chart.Surface!.Panes[0];
                using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, stage.Session.View.Appearance.AxisLabelFontSize);
                Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
                foreach (XAxisTick tick in pane.XTicks)
                {
                    float end = tick.PixelX + font.MeasureText(tick.Label);
                    if (tick.PixelX < pane.PlotArea.X || tick.PixelX > pane.PlotArea.Right - 4f || end <= pane.PlotArea.Right)
                    {
                        continue;
                    }

                    leftOut++;
                    var under = new Rect(origin.X + tick.PixelX + 2, origin.Y + tick.TickBottomY + 1, pane.PlotArea.Right - tick.PixelX - 2, 12);
                    string label = stage.Session.View.Appearance.Palette.AxisLabelColour;
                    Assert.True(
                        stage.Pixels(under, label) == 0,
                        $"{width} wide, step {step}: the time at column {tick.PixelX} is written though it ends at {end}, past {pane.PlotArea.Right}");
                    if (leftOut == 1)
                    {
                        stage.Shot("a-time-left-out");
                    }
                }
            }

            Assert.True(leftOut >= 2, $"only {leftOut} of the steps put a time at the chart's right edge");
            stage.Shot("times");
        }, width, height);
    }
}
