using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The build protocol: how a tool is armed, how its presses become a
/// drawing, how a text is typed, and how long a session keeps what was
/// drawn. Every rule is the session's own, driven without a chart host.
/// </summary>
public class DrawingBuildTests
{
    private static readonly Pt First = DrawingFixture.Pixel(10f, 1.30f);
    private static readonly Pt Second = DrawingFixture.Pixel(30.5f, 1.15f);

    private static void AssertNear(Pt expected, Pt actual)
    {
        Assert.Equal(expected.X, actual.X, 2);
        Assert.Equal(expected.Y, actual.Y, 5);
    }

    [Fact]
    public void A_new_session_holds_no_drawings_and_no_armed_tool()
    {
        AnalysisSession session = DrawingFixture.Session();

        Assert.Equal(0, session.Drawings.Count);
        Assert.Null(session.Drawings.ArmedTool);
        Assert.Empty(session.Drawings.Placements());
        Assert.Equal(
            new[]
            {
                DrawingKind.Segment, DrawingKind.Line, DrawingKind.HorizontalLine,
                DrawingKind.VerticalLine, DrawingKind.FibonacciRetracement, DrawingKind.Text,
            },
            DrawingKinds.All);
    }

    [Fact]
    public void Each_stroke_tool_completes_on_its_own_point_count_and_disarms()
    {
        var needed = new Dictionary<DrawingKind, int>
        {
            [DrawingKind.Segment] = 2,
            [DrawingKind.Line] = 2,
            [DrawingKind.HorizontalLine] = 1,
            [DrawingKind.VerticalLine] = 1,
            [DrawingKind.FibonacciRetracement] = 2,
        };

        foreach (KeyValuePair<DrawingKind, int> tool in needed)
        {
            AnalysisSession session = DrawingFixture.Session();
            Assert.True(session.Drawings.Arm(tool.Key));
            Assert.Equal(tool.Key, session.Drawings.ArmedTool);

            session.Drawings.PointerPressed(First, 1);
            if (tool.Value == 2)
            {
                // One point of two: still armed, nothing built yet.
                Assert.Equal(0, session.Drawings.Count);
                Assert.Equal(tool.Key, session.Drawings.ArmedTool);
                session.Drawings.PointerPressed(Second, 1);
            }

            Assert.Equal(1, session.Drawings.Count);
            Assert.Null(session.Drawings.ArmedTool);
            Assert.Equal(tool.Key, session.Drawings.Items[0].Kind);
            Assert.Equal(tool.Value, session.Drawings.Items[0].Anchors.Count);
        }
    }

    [Fact]
    public void A_new_drawing_takes_the_dark_salmon_colour_and_keeps_a_moment_and_a_price()
    {
        AnalysisSession session = DrawingFixture.Session();

        Drawing segment = DrawingFixture.Build(session, DrawingKind.Segment, First, Second);

        Assert.Equal("#E9967A", segment.Colour);

        // Slot 10 is the eleventh bar; slot 30.5 is half a minute into
        // the thirty-first.
        Assert.Equal(session.Bars[10].Time, segment.Anchors[0].Time);
        Assert.Equal(session.Bars[30].Time.AddSeconds(30), segment.Anchors[1].Time);
        Assert.Equal(1.30d, segment.Anchors[0].Price, 5);
        Assert.Equal(1.15d, segment.Anchors[1].Price, 5);

        // The place it is painted at is the place it was pressed at.
        DrawingPlacement placement = session.Drawings.Placements()[0];
        AssertNear(session.View.DrawingPointAt(First), placement.Points[0]);
        AssertNear(session.View.DrawingPointAt(Second), placement.Points[1]);
        Assert.False(placement.Building);
    }

    [Fact]
    public void Choosing_a_tool_while_another_is_armed_is_refused_and_the_first_stays_armed()
    {
        AnalysisSession session = DrawingFixture.Session();
        Assert.True(session.Drawings.Arm(DrawingKind.Line));

        Assert.False(session.Drawings.Arm(DrawingKind.Segment));

        Assert.Equal(DrawingKind.Line, session.Drawings.ArmedTool);
    }

    [Fact]
    public void An_armed_press_is_the_builds_and_an_unarmed_one_pans()
    {
        AnalysisSession session = DrawingFixture.Session();

        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(First, 1));

        session.Drawings.Arm(DrawingKind.Segment);
        Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(First, 1));
        Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(Second, 1));

        // The build is over, so the next press pans again.
        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(First, 1));
    }

    [Fact]
    public void An_armed_press_outside_the_price_plot_adds_nothing_pans_nothing_and_leaves_the_tool_armed()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.HorizontalLine);

        var outside = new[]
        {
            new Pt(20f, 200f),   // the left axis margin
            new Pt(400f, 5f),    // above the plot
            new Pt(400f, 430f),  // below it, where an indicator pane lies
            new Pt(840f, 200f),  // the plot's right edge is not inside it
        };

        foreach (Pt pixel in outside)
        {
            Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(pixel, 1));
            Assert.Equal(0, session.Drawings.Count);
            Assert.Equal(DrawingKind.HorizontalLine, session.Drawings.ArmedTool);
        }

        // The plot's own first pixel is inside it.
        session.Drawings.PointerPressed(new Pt(40f, 10f), 1);
        Assert.Equal(1, session.Drawings.Count);
    }

    [Fact]
    public void The_preview_runs_from_the_placed_point_to_the_pointer()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Segment);

        // Nothing is placed yet, so there is nothing to preview.
        Assert.True(session.Drawings.PointerMoved(Second));
        Assert.Empty(session.Drawings.Placements());

        session.Drawings.PointerPressed(First, 1);
        Assert.True(session.Drawings.PointerMoved(Second));

        DrawingPlacement preview = Assert.Single(session.Drawings.Placements());
        Assert.True(preview.Building);
        Assert.Equal(DrawingKind.Segment, preview.Kind);
        AssertNear(session.View.DrawingPointAt(First), preview.Points[0]);
        AssertNear(session.View.DrawingPointAt(Second), preview.Points[1]);
        Assert.Equal(0, session.Drawings.Count);

        // With no tool armed a pointer move changes nothing.
        session.Drawings.PointerPressed(Second, 1);
        Assert.False(session.Drawings.PointerMoved(First));
    }

    [Fact]
    public void Escape_cancels_the_build_and_leaves_no_drawing_behind()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Segment);
        session.Drawings.PointerPressed(First, 1);
        session.Drawings.PointerMoved(Second);

        Assert.True(session.Drawings.KeyPressed(DrawingKey.Escape));

        Assert.Equal(0, session.Drawings.Count);
        Assert.Null(session.Drawings.ArmedTool);
        Assert.Empty(session.Drawings.Placements());

        // With nothing armed Escape is not the drawings' key.
        Assert.False(session.Drawings.KeyPressed(DrawingKey.Escape));
    }

    [Fact]
    public void An_armed_double_click_adds_its_two_points_selects_nothing_and_leaves_the_crosshair()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Segment);

        DrawingFixture.DoubleClick(session, First);

        Drawing segment = Assert.Single(session.Drawings.Items);
        Assert.Equal(2, segment.Anchors.Count);
        Assert.Equal(segment.Anchors[0], segment.Anchors[1]);
        Assert.False(segment.Selected);
        Assert.False(session.View.CrosshairVisible);
        Assert.Null(session.Drawings.ArmedTool);
    }

    [Fact]
    public void A_double_click_whose_first_press_completed_a_one_point_tool_is_the_builds_to_its_end()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.HorizontalLine);

        // The first press completes the line and disarms the tool; the
        // second press and the double-click arrive with nothing armed,
        // right on the new line.
        DrawingFixture.DoubleClick(session, First);

        Drawing line = Assert.Single(session.Drawings.Items);
        Assert.False(line.Selected);
        Assert.False(session.View.CrosshairVisible);

        // The next double-click is its own pair: away from any drawing it
        // toggles the crosshair, as it always has.
        DrawingFixture.DoubleClick(session, DrawingFixture.Pixel(60f, 1.05f));
        Assert.True(session.View.CrosshairVisible);
    }

    [Fact]
    public void A_second_press_on_a_placed_text_keeps_its_point_and_leaves_the_tool_armed()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.TextTyped("note");
        session.Drawings.PointerPressed(First, 1);

        Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(Second, 1));

        Assert.Equal(DrawingKind.Text, session.Drawings.ArmedTool);
        DrawingPlacement typing = Assert.Single(session.Drawings.Placements());
        Assert.Single(typing.Points);
        AssertNear(session.View.DrawingPointAt(First), typing.Points[0]);
    }

    [Fact]
    public void A_text_keeps_symbols_drops_the_tab_and_loses_its_last_character_to_backspace()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.PointerPressed(First, 1);

        Assert.True(session.Drawings.TextTyped("+50 ok"));
        Assert.True(session.Drawings.TextTyped("\t"));

        // The text is shown as it is typed.
        DrawingPlacement typing = Assert.Single(session.Drawings.Placements());
        Assert.Equal("+50 ok", typing.Text);
        Assert.True(typing.Building);

        Assert.True(session.Drawings.KeyPressed(DrawingKey.Backspace));
        Assert.Equal(0, session.Drawings.Count);
        Assert.True(session.Drawings.KeyPressed(DrawingKey.Enter));

        Drawing text = Assert.Single(session.Drawings.Items);
        Assert.Equal(DrawingKind.Text, text.Kind);
        Assert.Equal("+50 o", text.Text);
        Assert.Equal(session.Bars[10].Time, text.Anchors[0].Time);
        Assert.Null(session.Drawings.ArmedTool);
    }

    [Fact]
    public void A_text_typed_and_confirmed_before_its_point_is_placed_completes_on_the_press()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);

        session.Drawings.TextTyped("+50 ok");
        session.Drawings.TextTyped("\t");
        session.Drawings.KeyPressed(DrawingKey.Backspace);

        // Before its point is placed the text follows the pointer.
        session.Drawings.PointerMoved(Second);
        AssertNear(
            session.View.DrawingPointAt(Second),
            Assert.Single(session.Drawings.Placements()).Points[0]);

        session.Drawings.KeyPressed(DrawingKey.Enter);
        Assert.Equal(0, session.Drawings.Count);
        Assert.Equal(DrawingKind.Text, session.Drawings.ArmedTool);

        // A confirmed wording is not typed into any more.
        session.Drawings.TextTyped("zzz");
        session.Drawings.KeyPressed(DrawingKey.Backspace);

        session.Drawings.PointerPressed(First, 1);

        Drawing text = Assert.Single(session.Drawings.Items);
        Assert.Equal("+50 o", text.Text);
        Assert.Equal(session.Bars[10].Time, text.Anchors[0].Time);
        Assert.Null(session.Drawings.ArmedTool);
    }

    [Fact]
    public void Enter_on_an_empty_text_cancels_the_build()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.PointerPressed(First, 1);

        Assert.True(session.Drawings.KeyPressed(DrawingKey.Enter));

        Assert.Equal(0, session.Drawings.Count);
        Assert.Null(session.Drawings.ArmedTool);
    }

    [Fact]
    public void Typing_reaches_only_the_text_tool()
    {
        AnalysisSession session = DrawingFixture.Session();

        Assert.False(session.Drawings.TextTyped("a"));
        Assert.False(session.Drawings.KeyPressed(DrawingKey.Enter));
        Assert.False(session.Drawings.KeyPressed(DrawingKey.Backspace));

        session.Drawings.Arm(DrawingKind.Segment);
        Assert.False(session.Drawings.TextTyped("a"));
        Assert.False(session.Drawings.KeyPressed(DrawingKey.Enter));
    }

    [Fact]
    public void A_session_keeps_its_drawings_across_a_switch_to_another_session_and_back()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());

        AnalysisSession first = editor.Bind(Symbol.GBPUSD);
        first.LoadBars(DrawingFixture.MinuteBars(120));
        first.View.PlotArea = DrawingFixture.Plot;
        first.View.DisplayLimit = new RectF(0f, 1.0f, 800f, 0.4f);
        Drawing drawn = DrawingFixture.Build(first, DrawingKind.Segment, First, Second);
        DrawingAnchor[] kept = { drawn.Anchors[0], drawn.Anchors[1] };

        // A newly opened session holds no drawings.
        AnalysisSession second = editor.Bind(Symbol.EURUSD);
        Assert.Equal(0, second.Drawings.Count);
        second.LoadBars(DrawingFixture.MinuteBars(120));
        second.View.PlotArea = DrawingFixture.Plot;
        second.View.DisplayLimit = new RectF(0f, 1.0f, 800f, 0.4f);
        DrawingFixture.Build(second, DrawingKind.VerticalLine, Second);

        AnalysisSession back = editor.Bind(Symbol.GBPUSD);

        Assert.Same(first, back);
        Assert.Same(drawn, Assert.Single(back.Drawings.Items));
        Assert.Equal(kept, new[] { drawn.Anchors[0], drawn.Anchors[1] });
        Assert.Equal(DrawingKind.VerticalLine, Assert.Single(second.Drawings.Items).Kind);
    }

    [Fact]
    public void A_drawing_change_is_announced_and_a_preview_is_not()
    {
        AnalysisSession session = DrawingFixture.Session();
        int announced = 0;
        session.Drawings.Changed += _ => announced++;

        session.Drawings.Arm(DrawingKind.Segment);
        Assert.Equal(1, announced);

        session.Drawings.PointerPressed(First, 1);
        session.Drawings.PointerMoved(Second);
        Assert.Equal(1, announced);

        session.Drawings.PointerPressed(Second, 1);
        Assert.Equal(2, announced);

        session.Drawings.Arm(DrawingKind.Line);
        session.Drawings.KeyPressed(DrawingKey.Escape);
        Assert.Equal(4, announced);
    }
}
