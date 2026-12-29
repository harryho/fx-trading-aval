using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Selection, move and delete: which double-click selects which drawing,
/// what a press on a selected drawing moves, and what Delete removes. The
/// view is the hand-set one, so every pixel below can be worked by hand.
/// </summary>
public class DrawingSelectionTests
{
    // A stroke sloped forty-five degrees on screen: a hundred pixels
    // across and a hundred up.
    private static readonly Pt SlopedFrom = new(100f, 300f);
    private static readonly Pt SlopedTo = new(200f, 200f);
    private static readonly Pt SlopedMiddle = new(150f, 250f);

    /// <summary>A pixel that many pixels off the sloped stroke's middle, along its perpendicular.</summary>
    private static Pt OffTheSlope(float pixels)
    {
        float step = pixels / MathF.Sqrt(2f);
        return new Pt(SlopedMiddle.X + step, SlopedMiddle.Y + step);
    }

    private static Drawing Sloped(AnalysisSession session, DrawingKind kind = DrawingKind.Segment)
        => DrawingFixture.Build(session, kind, SlopedFrom, SlopedTo);

    private static Drawing Text(AnalysisSession session, Pt anchor, string wording)
    {
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.TextTyped(wording);
        session.Drawings.PointerPressed(anchor, 1);
        session.Drawings.PointerReleased();
        session.Drawings.KeyPressed(DrawingKey.Enter);
        return session.Drawings.Items[session.Drawings.Count - 1];
    }

    private static Pt Placed(AnalysisSession session, int drawing, int point)
        => session.View.PixelAt(session.Drawings.Placements()[drawing].Points[point]);

    private static void AssertPixel(float x, float y, Pt actual)
    {
        Assert.Equal(x, actual.X, 1);
        Assert.Equal(y, actual.Y, 1);
    }

    [Fact]
    public void A_single_click_never_selects()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing segment = Sloped(session);

        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(SlopedMiddle, 1));
        session.Drawings.PointerReleased();

        Assert.False(segment.Selected);
        Assert.Equal(0, session.Drawings.SelectedCount);
    }

    [Fact]
    public void The_margin_is_seven_pixels_measured_along_the_perpendicular_on_screen()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing segment = Sloped(session);

        // Seven pixels is not a whole number of floats on a diagonal, so
        // the edge is probed a tenth of a pixel inside it and half a
        // pixel outside.
        DrawingFixture.DoubleClick(session, OffTheSlope(6.9f));
        Assert.True(segment.Selected);
        Assert.Empty(segment.HitPoints);

        DrawingFixture.DoubleClick(session, OffTheSlope(7.5f));
        Assert.False(segment.Selected);

        // Six pixels off a sloped stroke is inside the margin at any
        // slope: measured the source's way - the foot found in the
        // drawing space - a stroke this steep would already be missed.
        DrawingFixture.DoubleClick(session, OffTheSlope(-6f));
        Assert.True(segment.Selected);
    }

    [Fact]
    public void A_point_past_a_segments_end_selects_a_line_and_not_the_segment()
    {
        var onTheExtension = new Pt(230f, 170f);

        AnalysisSession withSegment = DrawingFixture.Session();
        Drawing segment = Sloped(withSegment);
        DrawingFixture.DoubleClick(withSegment, onTheExtension);
        Assert.False(segment.Selected);

        AnalysisSession withLine = DrawingFixture.Session();
        Drawing line = Sloped(withLine, DrawingKind.Line);
        DrawingFixture.DoubleClick(withLine, onTheExtension);
        Assert.True(line.Selected);
    }

    [Fact]
    public void A_horizontal_and_a_vertical_line_are_hit_anywhere_along_their_extent()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing level = DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(100f, 150f));
        Drawing moment = DrawingFixture.Build(session, DrawingKind.VerticalLine, new Pt(300f, 350f));

        DrawingFixture.DoubleClick(session, new Pt(700f, 156.9f));
        Assert.True(level.Selected);
        Assert.False(moment.Selected);

        DrawingFixture.DoubleClick(session, new Pt(700f, 157.5f));
        Assert.False(level.Selected);

        DrawingFixture.DoubleClick(session, new Pt(306.9f, 20f));
        Assert.True(moment.Selected);

        DrawingFixture.DoubleClick(session, new Pt(307.5f, 20f));
        Assert.False(moment.Selected);
    }

    [Fact]
    public void Outside_the_price_plot_no_drawing_is_hit_a_double_click_toggles_the_crosshair_and_a_press_pans()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing level = DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(100f, 150f));
        Drawing moment = DrawingFixture.Build(session, DrawingKind.VerticalLine, new Pt(300f, 350f));

        // The plot's rows end at 410 and its columns start at 40. Below
        // it, where an indicator pane lies, straight under the vertical
        // line; the first row past the plot; and the price axis margin,
        // on the horizontal line's own row.
        var underTheMoment = new Pt(300f, 430f);
        var outside = new[] { underTheMoment, new Pt(300f, 410f), new Pt(20f, 150f) };

        foreach (Pt pixel in outside)
        {
            bool crosshair = session.View.CrosshairVisible;
            DrawingFixture.DoubleClick(session, pixel);

            Assert.Equal(0, session.Drawings.SelectedCount);
            Assert.NotEqual(crosshair, session.View.CrosshairVisible);
        }

        // The plot's own last row is inside it.
        DrawingFixture.DoubleClick(session, new Pt(300f, 409f));
        Assert.True(moment.Selected);

        // A selected line is not grabbed from outside the plot either:
        // the press pans and the pointer then moves no drawing.
        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(underTheMoment, 1));
        Assert.False(session.Drawings.PointerMoved(new Pt(340f, 430f)));
        session.Drawings.PointerReleased();
        AssertPixel(300f, 350f, Placed(session, 1, 0));

        // A double-click out there hits nothing, so it drops the selection
        // as one on empty plot does - unless Control keeps it.
        DrawingFixture.DoubleClick(session, underTheMoment, keepSelection: true);
        Assert.True(moment.Selected);
        DrawingFixture.DoubleClick(session, underTheMoment);
        Assert.False(moment.Selected);
        Assert.False(level.Selected);
    }

    [Fact]
    public void A_control_point_within_the_margin_is_hit_and_remembered()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing segment = Sloped(session);

        // Just past the stroke's end, where only the end point is near.
        DrawingFixture.DoubleClick(session, new Pt(204f, 196f));

        Assert.True(segment.Selected);
        Assert.Equal(new[] { 1 }, segment.HitPoints);
        Assert.Equal(new[] { 1 }, session.Drawings.Placements()[0].HitPoints);
        Assert.True(session.Drawings.Placements()[0].Selected);
    }

    [Fact]
    public void A_retracement_is_hit_on_its_baseline_and_its_points_and_not_on_a_level_stroke()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing retracement = DrawingFixture.Build(
            session, DrawingKind.FibonacciRetracement, new Pt(300f, 100f), new Pt(500f, 300f));

        // The fifty per cent level runs along y = 200 from x = 300 to 500;
        // at x = 480 the baseline is eighty pixels below it.
        DrawingFixture.DoubleClick(session, new Pt(480f, 200f));
        Assert.False(retracement.Selected);

        DrawingFixture.DoubleClick(session, new Pt(400f, 204f));
        Assert.True(retracement.Selected);

        DrawingFixture.DoubleClick(session, new Pt(700f, 380f));
        Assert.False(retracement.Selected);

        DrawingFixture.DoubleClick(session, new Pt(303f, 98f));
        Assert.True(retracement.Selected);
        Assert.Equal(new[] { 0 }, retracement.HitPoints);

        // The baseline is hit only between its end points. Dead on its
        // extension, forty pixels across and forty down past its second
        // point, an endless line through the same two points is picked
        // and the retracement is not.
        Drawing through = DrawingFixture.Build(
            session, DrawingKind.Line, new Pt(300f, 100f), new Pt(500f, 300f));
        DrawingFixture.DoubleClick(session, new Pt(540f, 340f));
        Assert.False(retracement.Selected);
        Assert.True(through.Selected);
    }

    [Fact]
    public void A_text_is_hit_only_inside_its_rectangle()
    {
        AnalysisSession session = DrawingFixture.Session();

        // Four characters under the stand-in measurement are 24 by 12,
        // hanging from the anchor at (400, 200).
        Drawing text = Text(session, new Pt(400f, 200f), "note");

        DrawingFixture.DoubleClick(session, new Pt(410f, 206f));
        Assert.True(text.Selected);
        Assert.Empty(text.HitPoints);

        // The first two are also within seven pixels of the anchor - 5.4
        // and 5.0 - where any other kind's control point would be hit.
        var fivePixelsOutside = new[]
        {
            new Pt(395f, 202f),  // left of it
            new Pt(400f, 195f),  // above it, straight over the anchor
            new Pt(429f, 206f),  // right of it
            new Pt(410f, 217f),  // below it
        };

        foreach (Pt pixel in fivePixelsOutside)
        {
            DrawingFixture.DoubleClick(session, new Pt(410f, 206f));
            Assert.True(text.Selected);

            DrawingFixture.DoubleClick(session, pixel);
            Assert.False(text.Selected);
        }
    }

    [Fact]
    public void Two_overlapping_drawings_yield_one_selection_the_earlier_created()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing earlier = Sloped(session);
        Drawing later = DrawingFixture.Build(
            session, DrawingKind.Segment, new Pt(100f, 200f), new Pt(200f, 300f));

        // The two cross at the first one's middle.
        DrawingFixture.DoubleClick(session, SlopedMiddle);

        Assert.True(earlier.Selected);
        Assert.False(later.Selected);
        Assert.Equal(1, session.Drawings.SelectedCount);

        // A later drawing that was hit and not chosen loses its selection
        // even while Control keeps the others'.
        DrawingFixture.DoubleClick(session, new Pt(110f, 210f));
        Assert.True(later.Selected);
        DrawingFixture.DoubleClick(session, SlopedMiddle, keepSelection: true);
        Assert.True(earlier.Selected);
        Assert.False(later.Selected);
    }

    [Fact]
    public void Control_keeps_the_earlier_selection_and_a_plain_double_click_drops_it()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing sloped = Sloped(session);
        Drawing level = DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(600f, 380f));

        DrawingFixture.DoubleClick(session, SlopedMiddle);
        DrawingFixture.DoubleClick(session, new Pt(700f, 380f), keepSelection: true);

        Assert.True(sloped.Selected);
        Assert.True(level.Selected);
        Assert.Equal(2, session.Drawings.SelectedCount);

        DrawingFixture.DoubleClick(session, new Pt(700f, 380f));

        Assert.False(sloped.Selected);
        Assert.True(level.Selected);
    }

    [Fact]
    public void A_selecting_double_click_leaves_the_crosshair_and_one_that_hits_nothing_toggles_it()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing segment = Sloped(session);

        DrawingFixture.DoubleClick(session, SlopedMiddle);
        Assert.True(segment.Selected);
        Assert.False(session.View.CrosshairVisible);

        DrawingFixture.DoubleClick(session, new Pt(700f, 50f));
        Assert.False(segment.Selected);
        Assert.True(session.View.CrosshairVisible);

        DrawingFixture.DoubleClick(session, new Pt(700f, 50f));
        Assert.False(session.View.CrosshairVisible);
    }

    [Fact]
    public void Choosing_an_indicator_deselects_every_drawing()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(120));
        session.View.PlotArea = DrawingFixture.Plot;
        session.View.DisplayLimit = new RectF(0f, 1.0f, 800f, 0.4f);
        editor.Add(IndicatorPicker.Create("Sma"));
        Drawing segment = Sloped(session);
        DrawingFixture.DoubleClick(session, SlopedMiddle);
        Assert.True(segment.Selected);

        editor.Select(0);

        Assert.False(segment.Selected);
        Assert.Equal(0, session.Drawings.SelectedCount);
    }

    [Fact]
    public void A_press_on_an_end_point_moves_that_point_only_by_the_drags_vector()
    {
        AnalysisSession session = DrawingFixture.Session();
        Drawing segment = Sloped(session);
        DrawingFixture.DoubleClick(session, SlopedMiddle);

        Assert.Equal(PressOutcome.Move, session.Drawings.PointerPressed(new Pt(102f, 298f), 1));
        Assert.Equal(new[] { 0 }, segment.HitPoints);
        Assert.True(session.Drawings.PointerMoved(new Pt(132f, 278f)));
        session.Drawings.PointerReleased();

        // Thirty pixels across and twenty up, from where the point was.
        AssertPixel(130f, 280f, Placed(session, 0, 0));
        AssertPixel(200f, 200f, Placed(session, 0, 1));

        // The moved point's moment was captured again: slot 11.25.
        Assert.Equal(session.Bars[11].Time.AddSeconds(15), segment.Anchors[0].Time);

        // The release ended the move.
        Assert.False(session.Drawings.PointerMoved(new Pt(400f, 100f)));
        AssertPixel(130f, 280f, Placed(session, 0, 0));
    }

    [Fact]
    public void A_press_mid_stroke_moves_the_whole_drawing()
    {
        AnalysisSession session = DrawingFixture.Session();
        Sloped(session);
        DrawingFixture.DoubleClick(session, SlopedMiddle);

        Assert.Equal(PressOutcome.Move, session.Drawings.PointerPressed(SlopedMiddle, 1));
        session.Drawings.PointerMoved(new Pt(160f, 260f));
        session.Drawings.PointerMoved(new Pt(190f, 240f));
        session.Drawings.PointerReleased();

        AssertPixel(140f, 290f, Placed(session, 0, 0));
        AssertPixel(240f, 190f, Placed(session, 0, 1));
    }

    [Fact]
    public void A_move_begun_inside_the_plot_goes_on_when_the_pointer_leaves_it()
    {
        AnalysisSession session = DrawingFixture.Session();
        Sloped(session);
        DrawingFixture.DoubleClick(session, SlopedMiddle);

        Assert.Equal(PressOutcome.Move, session.Drawings.PointerPressed(SlopedMiddle, 1));

        // The plot's rows end at 410. Below them, with the button still
        // down, the stroke follows: a hundred and ninety pixels down.
        Assert.True(session.Drawings.PointerMoved(new Pt(150f, 440f)));
        AssertPixel(100f, 490f, Placed(session, 0, 0));
        AssertPixel(200f, 390f, Placed(session, 0, 1));

        // The plot's columns end at 840. Past them, back on the row of the
        // press: seven hundred and twenty pixels across, and none down.
        Assert.True(session.Drawings.PointerMoved(new Pt(870f, 250f)));
        session.Drawings.PointerReleased();
        AssertPixel(820f, 300f, Placed(session, 0, 0));
        AssertPixel(920f, 200f, Placed(session, 0, 1));
    }

    [Fact]
    public void With_two_selected_the_pressed_one_moves_by_its_point_and_the_other_whole()
    {
        foreach (bool pressTheLaterOne in new[] { false, true })
        {
            AnalysisSession session = DrawingFixture.Session();
            Sloped(session);
            DrawingFixture.Build(session, DrawingKind.Segment, new Pt(500f, 300f), new Pt(600f, 200f));

            // Both are selected by their end points, so each remembers a
            // hit point of its own from its selection.
            DrawingFixture.DoubleClick(session, new Pt(100f, 300f));
            DrawingFixture.DoubleClick(session, new Pt(500f, 300f), keepSelection: true);
            Assert.Equal(2, session.Drawings.SelectedCount);

            int pressed = pressTheLaterOne ? 1 : 0;
            int other = 1 - pressed;
            float left = pressTheLaterOne ? 500f : 100f;

            // The press lands on the pressed drawing's second end point.
            session.Drawings.PointerPressed(new Pt(left + 100f, 200f), 1);
            session.Drawings.PointerMoved(new Pt(left + 110f, 240f));
            session.Drawings.PointerReleased();

            float otherLeft = pressTheLaterOne ? 100f : 500f;
            AssertPixel(left, 300f, Placed(session, pressed, 0));
            AssertPixel(left + 110f, 240f, Placed(session, pressed, 1));
            AssertPixel(otherLeft + 10f, 340f, Placed(session, other, 0));
            AssertPixel(otherLeft + 110f, 240f, Placed(session, other, 1));
        }
    }

    [Fact]
    public void A_press_on_no_selected_drawing_pans_as_it_always_has()
    {
        AnalysisSession session = DrawingFixture.Session();
        Sloped(session);
        Drawing level = DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(600f, 380f));
        DrawingFixture.DoubleClick(session, new Pt(700f, 380f));
        Assert.True(level.Selected);

        // On empty plot, and on a drawing that is not selected.
        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(new Pt(700f, 50f), 1));
        Assert.Equal(PressOutcome.Pan, session.Drawings.PointerPressed(SlopedMiddle, 1));
        Assert.False(session.Drawings.PointerMoved(new Pt(160f, 260f)));

        AssertPixel(100f, 300f, Placed(session, 0, 0));
    }

    [Fact]
    public void Delete_removes_exactly_the_selected_drawings()
    {
        AnalysisSession session = DrawingFixture.Session();
        Sloped(session);
        Drawing kept = DrawingFixture.Build(session, DrawingKind.VerticalLine, new Pt(450f, 100f));
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(600f, 380f));

        // Nothing is selected: Delete is not the drawings' key.
        Assert.False(session.Drawings.KeyPressed(DrawingKey.Delete));
        Assert.Equal(3, session.Drawings.Count);

        DrawingFixture.DoubleClick(session, SlopedMiddle);
        DrawingFixture.DoubleClick(session, new Pt(700f, 380f), keepSelection: true);

        // A tool armed meanwhile does not shield the selection.
        session.Drawings.Arm(DrawingKind.Segment);

        Assert.True(session.Drawings.KeyPressed(DrawingKey.Delete));

        Assert.Same(kept, Assert.Single(session.Drawings.Items));
        Assert.Equal(0, session.Drawings.SelectedCount);
        Assert.Equal(DrawingKind.Segment, session.Drawings.ArmedTool);
    }
}
