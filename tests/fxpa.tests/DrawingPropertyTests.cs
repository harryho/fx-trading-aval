using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The property surface's one subject and the workspace's drawing facts:
/// what the editing surface offers while a drawing is selected, what a
/// write changes, and what the diagnostics say the drawing state is.
/// </summary>
public class DrawingPropertyTests
{
    private static readonly Pt From = new(100f, 300f);
    private static readonly Pt To = new(200f, 200f);
    private static readonly Pt Middle = new(150f, 250f);

    private static WorkspaceEditor Editor(out AnalysisSession session)
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(120));
        session.View.PlotArea = DrawingFixture.Plot;
        session.View.DisplayLimit = new RectF(0f, 1.0f, 800f, 0.4f);
        return editor;
    }

    private static Drawing SelectedSegment(AnalysisSession session)
    {
        Drawing segment = DrawingFixture.Build(session, DrawingKind.Segment, From, To);
        DrawingFixture.Click(session, Middle);
        return segment;
    }

    private static Drawing SelectedText(AnalysisSession session)
    {
        Drawing text = DrawingFixture.Text(session, new Pt(400f, 100f), "note");
        DrawingFixture.Click(session, new Pt(410f, 106f));
        return text;
    }

    [Fact]
    public void One_selected_drawing_takes_the_property_surface_from_the_selected_indicator()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        editor.Add(IndicatorPicker.Create("Sma"));
        Assert.Same(session.Indicators[0].Properties, editor.Properties);

        Drawing segment = SelectedSegment(session);

        // Exactly the drawing's kind and colour: no indicator property
        // and no other drawing property.
        Assert.Same(segment.Properties, editor.Properties);
        Assert.Equal(new[] { "Kind", "Colour" }, editor.Properties.Select(property => property.Label));
        Assert.Equal(
            new[] { IndicatorPropertyKind.ReadOnly, IndicatorPropertyKind.Colour },
            editor.Properties.Select(property => property.Kind));
        Assert.Equal("Segment", editor.Properties[0].Value);
        Assert.Equal("#E9967A", editor.Properties[1].Value);

        // The indicator stays the list's selected row; it only lost the surface.
        Assert.Equal(0, editor.SelectedIndex);

        // Adding an indicator is not choosing one: the drawing keeps its
        // selection and the surface.
        editor.Add(IndicatorPicker.Create("MovingAverage"));
        Assert.True(segment.Selected);
        Assert.Same(segment.Properties, editor.Properties);
    }

    [Fact]
    public void A_selected_text_also_offers_its_wording()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);

        Drawing text = SelectedText(session);
        Assert.True(text.Selected);

        Assert.Equal(new[] { "Kind", "Colour", "Text" }, editor.Properties.Select(property => property.Label));
        Assert.Equal(IndicatorPropertyKind.Text, editor.Properties[2].Kind);
        Assert.Equal("Text", editor.Properties[0].Value);
        Assert.Equal("note", editor.Properties[2].Value);

        editor.WriteProperty(2, "target 1.56");

        Assert.Equal("target 1.56", text.Text);
        Assert.Equal("target 1.56", session.Drawings.Placements()[0].Text);
    }

    [Fact]
    public void An_emptied_wording_is_not_written_and_the_text_can_still_be_picked()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        Drawing text = SelectedText(session);
        int announced = 0;
        editor.Changed += _ => announced++;

        editor.WriteProperty(2, "");
        editor.WriteProperty(2, null);

        Assert.Equal("note", text.Text);
        Assert.Equal(0, announced);

        // Deselected, it is picked again inside its rectangle: it was
        // never left with nothing to paint and nothing to hit.
        DrawingFixture.Click(session, new Pt(700f, 50f));
        Assert.False(text.Selected);
        DrawingFixture.Click(session, new Pt(410f, 106f));
        Assert.True(text.Selected);

        // The first character typed after the field was cleared is a
        // wording again, and is written.
        editor.WriteProperty(2, "n");
        Assert.Equal("n", text.Text);
    }

    [Fact]
    public void The_kind_is_shown_and_is_not_written()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        Drawing segment = SelectedSegment(session);
        int announced = 0;
        editor.Changed += _ => announced++;

        editor.WriteProperty(0, "Line");

        Assert.Equal(DrawingKind.Segment, segment.Kind);
        Assert.Equal("Segment", editor.Properties[0].Value);
        Assert.Equal(0, announced);
    }

    [Fact]
    public void Editing_the_colour_changes_the_drawing_at_once_and_the_pixels_with_it()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars().GetRange(1000, 100));
        DrawingFixture.Paint(session, out _).Dispose();
        session.View.FitToScreen(horizontal: true, vertical: true);
        DrawingFixture.Paint(session, out _).Dispose();

        PixelRect plot = session.View.PlotArea;
        var onTheLine = new Pt(plot.X + 300f, plot.Y + 80f);
        Drawing line = DrawingFixture.Build(session, DrawingKind.HorizontalLine, onTheLine);
        DrawingFixture.Click(session, new Pt(plot.X + 500f, plot.Y + 80f));
        int announced = 0;
        editor.Changed += _ => announced++;

        editor.WriteProperty(1, "#00FF7F");

        Assert.Equal("#00FF7F", line.Colour);
        Assert.Equal(1, announced);

        using SKBitmap image = DrawingFixture.Paint(session, out _);
        Assert.True(
            DrawingFixture.Count(image, "#00FF7F", plot.X, plot.Y, plot.Right, plot.Bottom) >= plot.Width - 2);
        Assert.Equal(0, DrawingFixture.Count(image, "#E9967A", 0, 0, image.Width, image.Height));
    }

    [Fact]
    public void A_colour_the_painter_cannot_read_is_not_written()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        Drawing segment = SelectedSegment(session);

        editor.WriteProperty(1, "salmon");
        editor.WriteProperty(1, "#12345");
        editor.WriteProperty(1, null);

        Assert.Equal("#E9967A", segment.Colour);
    }

    [Fact]
    public void With_no_drawing_selected_the_surface_is_the_selected_indicators_as_before()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        editor.Add(IndicatorPicker.Create("Sma"));
        DrawingFixture.Build(session, DrawingKind.Segment, From, To);

        Assert.Same(session.Indicators[0].Properties, editor.Properties);

        editor.WriteProperty(0, 20);

        Assert.Equal(20, session.Indicators[0].Properties[0].Value);
    }

    [Fact]
    public void With_two_drawings_selected_the_surface_offers_nothing()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        editor.Add(IndicatorPicker.Create("Sma"));
        Drawing segment = SelectedSegment(session);
        Drawing level = DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(600f, 380f));
        DrawingFixture.Click(session, new Pt(700f, 380f), keepSelection: true);
        Assert.Equal(2, session.Drawings.SelectedCount);

        Assert.Empty(editor.Properties);

        // Nothing is offered, so nothing is written - to either drawing
        // or to the indicator behind them.
        object? period = session.Indicators[0].Properties[0].Value;
        editor.WriteProperty(0, 99);
        editor.WriteProperty(1, "#00FF7F");

        Assert.Equal("#E9967A", segment.Colour);
        Assert.Equal("#E9967A", level.Colour);
        Assert.Equal(period, session.Indicators[0].Properties[0].Value);
    }

    [Fact]
    public void The_diagnostics_report_the_armed_tool_and_the_two_counts()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        WorkspaceSnapshot Published() => new WorkspaceDiagnostics(session).Publish();

        Assert.Null(Published().ArmedTool);
        Assert.Equal("none", Published().ArmedToolText);
        Assert.Equal(0, Published().Drawings);
        Assert.Equal(0, Published().SelectedDrawings);

        Assert.True(editor.ArmTool(DrawingKind.FibonacciRetracement));
        Assert.Equal(DrawingKind.FibonacciRetracement, editor.ArmedTool);
        Assert.Equal(DrawingKind.FibonacciRetracement, Published().ArmedTool);
        Assert.Equal("FibonacciRetracement", Published().ArmedToolText);

        // A second tool takes over at once.
        Assert.True(editor.ArmTool(DrawingKind.Segment));
        Assert.Equal("Segment", Published().ArmedToolText);

        session.Drawings.PointerPressed(From, 1);
        session.Drawings.PointerPressed(To, 1);
        Assert.Equal("none", Published().ArmedToolText);
        Assert.Equal(1, Published().Drawings);
        Assert.Equal(0, Published().SelectedDrawings);

        DrawingFixture.Click(session, Middle);
        Assert.Equal(1, Published().SelectedDrawings);

        session.Drawings.KeyPressed(DrawingKey.Delete);
        Assert.Equal(0, Published().Drawings);
        Assert.Equal(0, Published().SelectedDrawings);
    }

    [Fact]
    public void A_refused_tool_is_visible_in_the_armed_tool_fact()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession empty = editor.Bind(Symbol.USDJPY);
        empty.LoadBars(Array.Empty<Bar>());

        Assert.False(editor.ArmTool(DrawingKind.Segment));

        WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(empty).Publish();
        Assert.Null(snapshot.ArmedTool);
        Assert.Equal("none (refused: the session holds no bars)", snapshot.ArmedToolText);
        Assert.Equal(0, snapshot.Drawings);
    }

    [Fact]
    public void The_bound_sessions_drawing_changes_are_announced_by_the_editing_surface()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        int announced = 0;
        editor.Changed += _ => announced++;

        // The chart host drives the session directly; the workspace
        // hears of it through the surface it already listens to.
        session.Drawings.Arm(DrawingKind.Segment);
        session.Drawings.PointerPressed(From, 1);
        session.Drawings.PointerPressed(To, 1);
        Assert.Equal(3, announced);

        DrawingFixture.Click(session, Middle);
        Assert.Equal(4, announced);

        // A session that is no longer bound is no longer heard.
        editor.Bind(Symbol.EURUSD);
        int afterBind = announced;
        session.Drawings.KeyPressed(DrawingKey.Delete);
        Assert.Equal(afterBind, announced);
    }

    [Fact]
    public void A_press_on_a_tool_arms_it_at_once_whatever_was_armed_and_a_press_on_the_armed_one_puts_it_down()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);

        Assert.True(editor.ChooseTool(DrawingKind.Text));
        Assert.Equal(DrawingKind.Text, editor.ArmedTool);

        // With the text's point already placed, the next tool still takes
        // over: the unfinished text is abandoned.
        session.Drawings.PointerPressed(From, 1);
        Assert.True(editor.ChooseTool(DrawingKind.Segment));
        Assert.Equal(DrawingKind.Segment, editor.ArmedTool);
        Assert.Null(session.Drawings.TextEntry);

        Assert.False(editor.ChooseTool(DrawingKind.Segment));
        Assert.Null(editor.ArmedTool);
        Assert.Equal(0, session.Drawings.Count);

        // The cursor puts a half-built drawing down too.
        editor.ChooseTool(DrawingKind.Line);
        session.Drawings.PointerPressed(From, 1);
        editor.ChooseCursor();
        Assert.Null(editor.ArmedTool);
        Assert.Equal(0, session.Drawings.Count);
        Assert.Empty(session.Drawings.Placements());
    }

    [Fact]
    public void Leaving_a_session_puts_its_tool_down()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        editor.ChooseTool(DrawingKind.FibonacciRetracement);

        editor.Bind(Symbol.EURUSD);
        Assert.Null(editor.ArmedTool);

        Assert.Same(session, editor.Bind(Symbol.GBPUSD));
        Assert.Null(editor.ArmedTool);
    }

    [Fact]
    public void The_hint_says_the_next_step_of_each_tool_and_what_the_cursor_can_do()
    {
        WorkspaceEditor editor = Editor(out AnalysisSession session);
        Assert.Equal("Cursor: pick a tool to draw; drag the chart to pan", editor.ToolHint);

        var steps = new Dictionary<DrawingKind, string[]>
        {
            [DrawingKind.Segment] = new[]
            {
                "Segment: click the start point (Esc cancels)",
                "Segment: click the end point (Esc cancels)",
            },
            [DrawingKind.Line] = new[]
            {
                "Line: click a first point on the line (Esc cancels)",
                "Line: click a second point on the line (Esc cancels)",
            },
            [DrawingKind.HorizontalLine] = new[] { "Horizontal line: click the price level (Esc cancels)" },
            [DrawingKind.VerticalLine] = new[] { "Vertical line: click the bar (Esc cancels)" },
            [DrawingKind.FibonacciRetracement] = new[]
            {
                "Fibonacci retracement: click where the move starts (Esc cancels)",
                "Fibonacci retracement: click where the move ends (Esc cancels)",
            },
            [DrawingKind.Text] = new[]
            {
                "Text: click where the note goes (Esc cancels)",
                "Text: type the note, then press Enter (Esc cancels)",
            },
        };

        foreach (KeyValuePair<DrawingKind, string[]> tool in steps)
        {
            editor.ChooseTool(tool.Key);
            Assert.Equal(tool.Value[0], editor.ToolHint);
            if (tool.Value.Length == 2)
            {
                session.Drawings.PointerPressed(From, 1);
                Assert.Equal(tool.Value[1], editor.ToolHint);
            }

            editor.ChooseCursor();
        }

        DrawingFixture.Build(session, DrawingKind.Segment, From, To);
        Assert.Equal("Cursor: click a drawing to select it; drag the chart to pan", editor.ToolHint);

        DrawingFixture.Click(session, Middle);
        Assert.Equal("1 drawing selected: drag to move it, Delete removes it", editor.ToolHint);

        DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(600f, 380f));
        DrawingFixture.Click(session, new Pt(700f, 380f), keepSelection: true);
        Assert.Equal("2 drawings selected: drag to move them, Delete removes them", editor.ToolHint);
    }

    [Fact]
    public void A_refused_tool_is_said_in_the_hint()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession empty = editor.Bind(Symbol.USDJPY);
        empty.LoadBars(Array.Empty<Bar>());

        Assert.False(editor.ChooseTool(DrawingKind.Segment));

        Assert.Equal("Nothing to draw on: the session holds no bars", editor.ToolHint);
    }
}
