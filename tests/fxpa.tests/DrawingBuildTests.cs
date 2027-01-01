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
/// The build protocol: how a tool is armed and put down, how its presses
/// become a drawing, how a text takes its wording, and how long a session
/// keeps what was drawn. Every rule is the session's own, driven without
/// a chart host.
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

    private static void AssertPixel(Pt expected, Pt actual)
    {
        Assert.Equal(expected.X, actual.X, 1);
        Assert.Equal(expected.Y, actual.Y, 1);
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
    public void Choosing_a_tool_while_another_is_armed_arms_it_at_once_and_abandons_the_unfinished_drawing()
    {
        AnalysisSession session = DrawingFixture.Session();
        Assert.True(session.Drawings.Arm(DrawingKind.Line));
        session.Drawings.PointerPressed(First, 1);
        session.Drawings.PointerMoved(Second);
        Assert.Single(session.Drawings.Placements());

        Assert.True(session.Drawings.Arm(DrawingKind.Segment));

        Assert.Equal(DrawingKind.Segment, session.Drawings.ArmedTool);
        Assert.Empty(session.Drawings.Placements());

        // The new tool starts from nothing: its first press is its first
        // point, not the abandoned line's second.
        session.Drawings.PointerPressed(Second, 1);
        Assert.Equal(0, session.Drawings.Count);
        session.Drawings.PointerPressed(First, 1);
        Drawing segment = Assert.Single(session.Drawings.Items);
        Assert.Equal(DrawingKind.Segment, segment.Kind);
        Assert.Equal(1.15d, segment.Anchors[0].Price, 5);
    }

    [Fact]
    public void Disarming_returns_to_the_cursor_and_says_whether_a_tool_was_armed()
    {
        AnalysisSession session = DrawingFixture.Session();
        Assert.False(session.Drawings.Disarm());

        session.Drawings.Arm(DrawingKind.FibonacciRetracement);
        session.Drawings.PointerPressed(First, 1);

        Assert.True(session.Drawings.Disarm());
        Assert.Null(session.Drawings.ArmedTool);
        Assert.Equal(0, session.Drawings.Count);
        Assert.Empty(session.Drawings.Placements());
        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(First, 1));
    }

    [Fact]
    public void The_finishing_press_returns_to_the_cursor_unless_the_tool_is_kept_for_another()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Segment);

        // Keeping the tool is asked on the press that finishes: on the
        // first of two it means nothing yet.
        session.Drawings.PointerPressed(First, 1, keepTool: true);
        Assert.Equal(0, session.Drawings.Count);
        session.Drawings.PointerPressed(Second, 1, keepTool: true);

        Assert.Equal(1, session.Drawings.Count);
        Assert.Equal(DrawingKind.Segment, session.Drawings.ArmedTool);

        // The kept tool builds a drawing of its own, from its own points.
        session.Drawings.PointerPressed(Second, 1);
        session.Drawings.PointerPressed(First, 1);

        Assert.Equal(2, session.Drawings.Count);
        Assert.Null(session.Drawings.ArmedTool);
        Assert.NotSame(session.Drawings.Items[0], session.Drawings.Items[1]);
        Assert.Equal(session.Drawings.Items[0].Anchors[0], session.Drawings.Items[1].Anchors[1]);

        session.Drawings.Arm(DrawingKind.HorizontalLine);
        session.Drawings.PointerPressed(First, 1, keepTool: true);
        Assert.Equal(3, session.Drawings.Count);
        Assert.Equal(DrawingKind.HorizontalLine, session.Drawings.ArmedTool);
    }

    [Fact]
    public void An_armed_press_is_the_builds_and_an_unarmed_one_on_empty_plot_pans()
    {
        AnalysisSession session = DrawingFixture.Session();
        Pt empty = DrawingFixture.Pixel(60f, 1.05f);

        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(First, 1));

        session.Drawings.Arm(DrawingKind.Segment);
        Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(First, 1));
        Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(Second, 1));

        // The build is over: the next press pans again, unless it lands
        // on the drawing, which it then picks up.
        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(empty, 1));
        Assert.Equal(PressOutcome.Move, session.Drawings.PointerPressed(First, 1));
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
        Assert.False(session.Drawings.PointerMoved(First));
        Assert.Empty(session.Drawings.Placements());

        session.Drawings.PointerPressed(First, 1);
        Assert.True(session.Drawings.PointerMoved(Second));

        DrawingPlacement preview = Assert.Single(session.Drawings.Placements());
        Assert.True(preview.Building);
        Assert.Equal(DrawingKind.Segment, preview.Kind);
        AssertNear(session.View.DrawingPointAt(First), preview.Points[0]);
        AssertNear(session.View.DrawingPointAt(Second), preview.Points[1]);
        Assert.Equal(0, session.Drawings.Count);

        // Outside the plot a click would place nothing, so the preview
        // has no open end there; nor has it once the pointer has left.
        session.Drawings.PointerMoved(new Pt(20f, 200f));
        Assert.Empty(session.Drawings.Placements());
        session.Drawings.PointerMoved(Second);
        Assert.Single(session.Drawings.Placements());
        session.Drawings.PointerLeft();
        Assert.Empty(session.Drawings.Placements());

        // With no tool armed a pointer move changes nothing.
        session.Drawings.PointerPressed(Second, 1);
        Assert.False(session.Drawings.PointerMoved(First));
    }

    [Fact]
    public void A_pointers_move_changes_what_is_painted_only_where_a_preview_comes_goes_or_follows_it()
    {
        AnalysisSession session = DrawingFixture.Session();
        var margin = new Pt(20f, 200f);
        var third = new Pt(Second.X + 40f, Second.Y);

        // Two points to place and none placed: nothing is shown, so no
        // move is a change, and the pointer takes nothing with it as
        // it leaves.
        session.Drawings.Arm(DrawingKind.Segment);
        Assert.False(session.Drawings.PointerMoved(First));
        Assert.False(session.Drawings.PointerMoved(Second));
        Assert.False(session.Drawings.PointerLeft());

        // With the first placed the preview follows the pointer, goes
        // at the plot's edge and within a click's reach of the start,
        // and comes back.
        session.Drawings.PointerPressed(First, 1);
        Assert.True(session.Drawings.PointerMoved(Second));
        Assert.False(session.Drawings.PointerMoved(Second));
        Assert.True(session.Drawings.PointerMoved(third));
        Assert.True(session.Drawings.PointerMoved(margin));
        Assert.False(session.Drawings.PointerMoved(new Pt(margin.X, margin.Y + 30f)));
        Assert.True(session.Drawings.PointerMoved(third));
        Assert.True(session.Drawings.PointerMoved(new Pt(First.X + 2f, First.Y)));
        Assert.False(session.Drawings.PointerMoved(new Pt(First.X + 1f, First.Y + 2f)));
        Assert.True(session.Drawings.PointerMoved(third));

        // The pointer leaves with the preview's open end, once.
        Assert.True(session.Drawings.PointerLeft());
        Assert.Empty(session.Drawings.Placements());
        Assert.False(session.Drawings.PointerLeft());
        session.Drawings.Disarm();

        // One point to place: the preview is under the pointer from the start.
        session.Drawings.Arm(DrawingKind.VerticalLine);
        Assert.True(session.Drawings.PointerMoved(Second));
        Assert.True(session.Drawings.PointerMoved(third));
        Assert.True(session.Drawings.PointerLeft());
        session.Drawings.Disarm();

        // A text has no preview: its field is the host's.
        session.Drawings.Arm(DrawingKind.Text);
        Assert.False(session.Drawings.PointerMoved(Second));
        Assert.False(session.Drawings.PointerMoved(third));
        Assert.False(session.Drawings.PointerLeft());
    }

    [Fact]
    public void A_one_point_tool_is_previewed_under_the_pointer_before_its_click()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.HorizontalLine);
        Assert.Empty(session.Drawings.Placements());

        session.Drawings.PointerMoved(Second);

        DrawingPlacement preview = Assert.Single(session.Drawings.Placements());
        Assert.True(preview.Building);
        Assert.Equal(DrawingKind.HorizontalLine, preview.Kind);
        AssertNear(session.View.DrawingPointAt(Second), Assert.Single(preview.Points));
        Assert.Equal(0, session.Drawings.Count);

        session.Drawings.PointerPressed(Second, 1);
        DrawingPlacement placed = Assert.Single(session.Drawings.Placements());
        Assert.False(placed.Building);
    }

    [Fact]
    public void The_pointer_is_a_crosshair_where_a_click_would_place_a_point_and_a_hand_over_a_drawing()
    {
        AnalysisSession session = DrawingFixture.Session();
        var margin = new Pt(20f, 200f);
        Assert.Equal(DrawingPointer.Arrow, session.Drawings.PointerOver(First));

        session.Drawings.Arm(DrawingKind.Segment);
        Assert.Equal(DrawingPointer.Crosshair, session.Drawings.PointerOver(First));
        Assert.Equal(DrawingPointer.Arrow, session.Drawings.PointerOver(margin));

        session.Drawings.PointerPressed(First, 1);
        session.Drawings.PointerPressed(Second, 1);

        // Back at the cursor: a hand over the segment, the arrow off it.
        Assert.Equal(DrawingPointer.Hand, session.Drawings.PointerOver(First));
        Assert.Equal(DrawingPointer.Arrow, session.Drawings.PointerOver(DrawingFixture.Pixel(60f, 1.05f)));

        // While a text is being worded the next click places nothing.
        session.Drawings.Arm(DrawingKind.Text);
        Assert.Equal(DrawingPointer.Crosshair, session.Drawings.PointerOver(Second));
        session.Drawings.PointerPressed(DrawingFixture.Pixel(60f, 1.05f), 1);
        Assert.Equal(DrawingPointer.Arrow, session.Drawings.PointerOver(Second));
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
    public void An_armed_double_click_places_the_start_alone_and_the_end_is_taken_only_clear_of_it()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Segment);

        DrawingFixture.DoubleClick(session, First);

        Assert.Equal(0, session.Drawings.Count);
        Assert.Equal(DrawingKind.Segment, session.Drawings.ArmedTool);
        Assert.Equal("Segment: click the end point (Esc cancels)", session.Drawings.Hint);
        Assert.False(session.View.CrosshairVisible);

        // Two pixels off is still the start; five is an end. The preview
        // says so before the click does.
        session.Drawings.PointerMoved(new Pt(First.X + 2f, First.Y));
        Assert.Empty(session.Drawings.Placements());
        session.Drawings.PointerMoved(new Pt(First.X + 5f, First.Y));
        Assert.True(Assert.Single(session.Drawings.Placements()).Building);

        session.Drawings.PointerPressed(new Pt(First.X + 2f, First.Y), 1);
        session.Drawings.PointerReleased();
        Assert.Equal(0, session.Drawings.Count);
        Assert.Equal(DrawingKind.Segment, session.Drawings.ArmedTool);

        session.Drawings.PointerPressed(new Pt(First.X + 5f, First.Y), 1);
        session.Drawings.PointerReleased();

        Drawing segment = Assert.Single(session.Drawings.Items);
        Assert.NotEqual(segment.Anchors[0], segment.Anchors[1]);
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
    public void The_text_tools_press_opens_the_wording_where_it_landed_and_adds_nothing_yet()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);
        Assert.Null(session.Drawings.TextEntry);

        Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(First, 1));

        Assert.Equal(DrawingKind.Text, session.Drawings.ArmedTool);
        Assert.Equal(0, session.Drawings.Count);
        AssertPixel(First, session.Drawings.TextEntry!.Value);

        // A text being worded is shown by the host's field, not painted.
        Assert.Empty(session.Drawings.Placements());

        // A second press keeps the point where it is.
        Assert.Equal(PressOutcome.Build, session.Drawings.PointerPressed(Second, 1));
        AssertPixel(First, session.Drawings.TextEntry!.Value);
        Assert.Equal(DrawingKind.Text, session.Drawings.ArmedTool);
    }

    [Fact]
    public void A_committed_wording_becomes_the_text_keeps_its_symbols_and_drops_control_characters()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.PointerPressed(First, 1);

        Assert.True(session.Drawings.CommitText("+50\t ok\r\n"));

        Drawing text = Assert.Single(session.Drawings.Items);
        Assert.Equal(DrawingKind.Text, text.Kind);
        Assert.Equal("+50 ok", text.Text);
        Assert.Equal(session.Bars[10].Time, text.Anchors[0].Time);
        Assert.Null(session.Drawings.ArmedTool);
        Assert.Null(session.Drawings.TextEntry);
    }

    [Fact]
    public void A_wording_with_nothing_to_read_adds_no_drawing_and_returns_to_the_cursor()
    {
        foreach (string nothing in new[] { string.Empty, "   ", "\t" })
        {
            AnalysisSession session = DrawingFixture.Session();
            session.Drawings.Arm(DrawingKind.Text);
            session.Drawings.PointerPressed(First, 1);

            Assert.True(session.Drawings.CommitText(nothing));

            Assert.Equal(0, session.Drawings.Count);
            Assert.Null(session.Drawings.ArmedTool);
        }
    }

    [Fact]
    public void A_wording_is_taken_only_while_a_text_is_being_worded()
    {
        AnalysisSession session = DrawingFixture.Session();
        Assert.False(session.Drawings.CommitText("note"));

        // Armed, but its point not yet placed.
        session.Drawings.Arm(DrawingKind.Text);
        Assert.False(session.Drawings.CommitText("note"));

        session.Drawings.Arm(DrawingKind.Segment);
        session.Drawings.PointerPressed(First, 1);
        Assert.False(session.Drawings.CommitText("note"));

        Assert.Equal(0, session.Drawings.Count);
        Assert.Equal(DrawingKind.Segment, session.Drawings.ArmedTool);
    }

    [Fact]
    public void A_text_placed_with_the_tool_kept_leaves_it_armed_after_the_wording()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.PointerPressed(First, 1, keepTool: true);

        session.Drawings.CommitText("first");

        Assert.Equal(1, session.Drawings.Count);
        Assert.Equal(DrawingKind.Text, session.Drawings.ArmedTool);
        Assert.Null(session.Drawings.TextEntry);

        // The next text is placed without the tool kept.
        session.Drawings.PointerPressed(Second, 1);
        session.Drawings.CommitText("second");

        Assert.Equal(2, session.Drawings.Count);
        Assert.Equal("second", session.Drawings.Items[1].Text);
        Assert.Null(session.Drawings.ArmedTool);
    }

    [Fact]
    public void Escape_abandons_a_text_being_worded()
    {
        AnalysisSession session = DrawingFixture.Session();
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.PointerPressed(First, 1);

        Assert.True(session.Drawings.KeyPressed(DrawingKey.Escape));

        Assert.Null(session.Drawings.TextEntry);
        Assert.Null(session.Drawings.ArmedTool);
        Assert.False(session.Drawings.CommitText("note"));
        Assert.Equal(0, session.Drawings.Count);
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

        // A placed point moves the trader on a step, and is announced.
        session.Drawings.PointerPressed(First, 1);
        Assert.Equal(2, announced);
        session.Drawings.PointerMoved(Second);
        Assert.Equal(2, announced);

        session.Drawings.PointerPressed(Second, 1);
        Assert.Equal(3, announced);

        session.Drawings.Arm(DrawingKind.Line);
        session.Drawings.KeyPressed(DrawingKey.Escape);
        Assert.Equal(5, announced);

        // A press outside the plot places nothing and announces nothing.
        session.Drawings.Arm(DrawingKind.Line);
        session.Drawings.PointerPressed(new Pt(20f, 200f), 1);
        Assert.Equal(6, announced);
    }
}
