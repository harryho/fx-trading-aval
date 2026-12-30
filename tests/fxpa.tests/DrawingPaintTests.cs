using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// What each kind of drawing is on screen: the strokes the geometry rule
/// gives it and the pixels the one painter puts down for them, over a
/// hundred bars of the bundled history at the fit view.
/// </summary>
public class DrawingPaintTests
{
    private const string Salmon = DrawingSet.DefaultColour;
    private static readonly string CandleFill = DirectionColours.Down.Line;

    /// <summary>A pixel of the price plot, as fractions of its width and height.</summary>
    private static Pt InPlot(AnalysisSession session, float across, float down)
    {
        PixelRect plot = session.View.PlotArea;
        return new Pt(
            MathF.Round(plot.X + plot.Width * across),
            MathF.Round(plot.Y + plot.Height * down));
    }

    private static int CountInPlot(SKBitmap bitmap, AnalysisSession session, string hex)
    {
        PixelRect plot = session.View.PlotArea;
        return DrawingFixture.Count(bitmap, hex, plot.X, plot.Y, plot.Right, plot.Bottom);
    }

    /// <summary>How many pixels of the rectangle differ between two images.</summary>
    private static int Differing(SKBitmap one, SKBitmap other, float left, float top, float right, float bottom)
    {
        int count = 0;
        for (int y = (int)top; y < (int)bottom; y++)
        {
            for (int x = (int)left; x < (int)right; x++)
            {
                if (one.GetPixel(x, y) != other.GetPixel(x, y))
                {
                    count++;
                }
            }
        }

        return count;
    }

    [Fact]
    public void A_segment_is_a_stroke_between_its_two_points_and_no_further()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        Pt from = InPlot(session, 0.20f, 0.30f);
        Pt to = InPlot(session, 0.60f, 0.70f);
        DrawingFixture.Build(session, DrawingKind.Segment, from, to);

        using SKBitmap image = DrawingFixture.Paint(session, out ChartSurface surface);

        DrawingShape shape = Assert.Single(surface.Panes[0].Drawings);
        DrawingStroke stroke = Assert.Single(shape.Strokes);
        Assert.True(shape.UnderSeries);
        Assert.False(stroke.Dashed);
        Assert.Equal(from.X, stroke.From.X, 1);
        Assert.Equal(from.Y, stroke.From.Y, 1);
        Assert.Equal(to.X, stroke.To.X, 1);
        Assert.Equal(to.Y, stroke.To.Y, 1);

        // The candles hide part of a stroke painted under them, never
        // most of it; and no pixel of it lies outside its two points.
        int inside = DrawingFixture.Count(image, Salmon, from.X - 1, from.Y - 1, to.X + 1, to.Y + 1);
        Assert.True(inside > (to.X - from.X) / 2, $"only {inside} pixels of the segment are painted");
        Assert.Equal(inside, DrawingFixture.Count(image, Salmon, 0, 0, image.Width, image.Height));
    }

    [Fact]
    public void A_retracement_has_six_levels_at_the_stated_fractions_each_labelled_from_the_first_points_x()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        using SKBitmap bare = DrawingFixture.Paint(session, out _);
        Pt first = InPlot(session, 0.25f, 0.20f);
        Pt second = InPlot(session, 0.75f, 0.80f);
        DrawingFixture.Build(session, DrawingKind.FibonacciRetracement, first, second);

        using SKBitmap image = DrawingFixture.Paint(session, out ChartSurface surface);

        DrawingShape shape = Assert.Single(surface.Panes[0].Drawings);
        Assert.False(shape.UnderSeries);
        Assert.Equal(7, shape.Strokes.Count);
        Assert.True(shape.Strokes[0].Dashed);
        Assert.Equal(new[] { "0", "23.6", "38.2", "50", "61.8", "100" }, shape.Labels.Select(label => label.Text));

        float[] fractions = { 0f, 0.236f, 0.382f, 0.5f, 0.618f, 1f };
        for (int i = 0; i < fractions.Length; i++)
        {
            DrawingStroke level = shape.Strokes[i + 1];
            float y = first.Y + (second.Y - first.Y) * fractions[i];
            Assert.False(level.Dashed);
            Assert.Equal(y, level.From.Y, 0);
            Assert.Equal(y, level.To.Y, 0);
            Assert.Equal(first.X, level.From.X, 1);
            Assert.Equal(second.X, level.To.X, 1);

            // A level is painted over the series: nothing hides it.
            int row = (int)MathF.Round(level.From.Y);
            int painted = DrawingFixture.Count(image, Salmon, first.X, row - 1, second.X, row + 2);
            Assert.True(painted >= (second.X - first.X) * 0.9f, $"level {fractions[i]}: {painted} pixels");

            // The label starts at the first point's x: its glyphs are
            // under the level's stroke and nothing but the edge of their
            // plate is to their left.
            PixelRect box = shape.Labels[i].Box;
            Assert.Equal(first.X, box.X);
            Assert.Equal(MathF.Round(level.From.Y), box.Y);
            Assert.True(
                Differing(bare, image, box.X, box.Y + 3, box.Right, box.Bottom) > 0,
                $"the label of level {fractions[i]} is not painted");
            Assert.Equal(
                0,
                Differing(bare, image, box.X - 30, box.Y + 3, box.X - 2 - HeadlessChartRenderer.TextPlateMargin, box.Bottom));
        }
    }

    [Fact]
    public void A_vertical_line_runs_down_the_plots_full_height_at_its_bar_slot()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        PixelRect plot = session.View.PlotArea;

        // The gap between the fortieth and the forty-first bar, where no
        // candle can hide the line.
        Pt between = session.View.PixelAt(new Pt(40f * 8f + 7f, 0f));
        var press = new Pt(between.X, plot.Y + 100f);
        DrawingFixture.Build(session, DrawingKind.VerticalLine, press);

        using SKBitmap image = DrawingFixture.Paint(session, out ChartSurface surface);

        DrawingStroke stroke = Assert.Single(Assert.Single(surface.Panes[0].Drawings).Strokes);
        Assert.Equal(plot.Y, stroke.From.Y);
        Assert.Equal(plot.Bottom, stroke.To.Y);
        Assert.Equal(press.X, stroke.From.X, 1);
        Assert.Equal(press.X, stroke.To.X, 1);

        int painted = DrawingFixture.Count(image, Salmon, press.X - 1, plot.Y, press.X + 2, plot.Bottom);
        Assert.True(painted >= plot.Height - 2, $"{painted} of {plot.Height} rows are painted");
    }

    [Fact]
    public void A_filled_candle_body_hides_a_segment_and_a_retracement_level_shows_over_it()
    {
        AnalysisSession under = DrawingFixture.FittedSession();
        using SKBitmap bare = DrawingFixture.Paint(under, out ChartSurface surface);

        // A falling candle whose filled body is tall enough to aim at.
        PaneSurface pane = surface.Panes[0];
        PixelRect body = pane.Candles
            .Where(candle => candle.FillsBody)
            .Select(candle => DrawingSpace.ToPixels(
                pane.Transform,
                new RectF(candle.BodyLeft, candle.BodyAnchorPrice, candle.BodyWidth, candle.BodyHeight)))
            .First(rectangle => rectangle.Height >= 6f && rectangle.Width >= 5f);
        int x = (int)(body.X + body.Width / 2f);
        int y = (int)(body.Y + body.Height / 2f);
        Assert.Equal(CandleFill, DrawingFixture.Hex(bare.GetPixel(x, y)));

        DrawingFixture.Build(under, DrawingKind.Segment, new Pt(x - 40f, y), new Pt(x + 40f, y));
        using SKBitmap withSegment = DrawingFixture.Paint(under, out _);

        Assert.Equal(CandleFill, DrawingFixture.Hex(withSegment.GetPixel(x, y)));
        Assert.True(DrawingFixture.Count(withSegment, Salmon, x - 40, y - 1, x + 40, y + 2) > 0);

        // The retracement's last level lies at its second point's price.
        AnalysisSession over = DrawingFixture.FittedSession();
        DrawingFixture.Build(
            over, DrawingKind.FibonacciRetracement, new Pt(x - 40f, y - 60f), new Pt(x + 40f, y));
        using SKBitmap withLevel = DrawingFixture.Paint(over, out _);

        Assert.Equal(Salmon, DrawingFixture.Hex(withLevel.GetPixel(x, y)));
    }

    [Fact]
    public void A_filled_candle_body_hides_a_horizontal_line_and_a_text_shows_over_it()
    {
        AnalysisSession under = DrawingFixture.FittedSession();
        using SKBitmap bare = DrawingFixture.Paint(under, out ChartSurface surface);

        // The same falling candle the segment is aimed at, and the part
        // of its body the fill alone covers: one pixel in from its outline.
        PaneSurface pane = surface.Panes[0];
        PixelRect body = pane.Candles
            .Where(candle => candle.FillsBody)
            .Select(candle => DrawingSpace.ToPixels(
                pane.Transform,
                new RectF(candle.BodyLeft, candle.BodyAnchorPrice, candle.BodyWidth, candle.BodyHeight)))
            .First(rectangle => rectangle.Height >= 6f && rectangle.Width >= 5f);
        float x = MathF.Floor(body.X + body.Width / 2f);
        float y = MathF.Floor(body.Y + body.Height / 2f);
        int FillChanged(SKBitmap image)
            => Differing(bare, image, body.X + 1f, body.Y + 1f, body.Right - 1f, body.Bottom - 1f);

        // An endless stroke is painted under the price series: the line
        // crosses the plot on the body's own row and changes nothing
        // inside the body.
        DrawingFixture.Build(under, DrawingKind.HorizontalLine, new Pt(x - 40f, y));
        using SKBitmap withLine = DrawingFixture.Paint(under, out _);

        Assert.True(DrawingFixture.Count(withLine, Salmon, x - 40f, y - 1f, x + 40f, y + 2f) > 0);
        Assert.Equal(0, FillChanged(withLine));

        // A text is painted over it: laid across the same body, its
        // glyphs change pixels of the fill.
        AnalysisSession over = DrawingFixture.FittedSession();
        DrawingFixture.Text(over, new Pt(x - 20f, y - 6f), "######");
        using SKBitmap withText = DrawingFixture.Paint(over, out ChartSurface lettered);

        PixelRect box = Assert.Single(Assert.Single(lettered.Panes[0].Drawings).Labels).Box;
        Assert.True(
            box.X < body.X && box.Right > body.Right && box.Y < body.Y && box.Bottom > body.Bottom,
            "the text does not lie across the candle's body");
        Assert.True(FillChanged(withText) > 0, "the candle's body hides the text");
    }

    [Fact]
    public void Endless_strokes_reach_the_plots_own_edges_when_empty_plot_lies_right_of_the_newest_bar()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, InPlot(session, 0.40f, 0.15f));
        DrawingFixture.Build(
            session, DrawingKind.Line, InPlot(session, 0.30f, 0.90f), InPlot(session, 0.50f, 0.88f));

        session.View.Pan(new Pt(-150f, 0f), applySpaceLimit: false);
        session.View.Zoom(session.View.DrawingPointAt(InPlot(session, 0.5f, 0.5f)), 0.8f);

        using SKBitmap image = DrawingFixture.Paint(session, out ChartSurface surface);
        PixelRect plot = session.View.PlotArea;

        // The newest bar ends well short of the plot's right edge.
        float newest = session.View.PixelAt(new Pt(session.Bars.Count * 8f, 0f)).X;
        Assert.True(newest < plot.Right - 100f, $"the newest bar ends at {newest} of {plot.Right}");

        foreach (DrawingShape shape in surface.Panes[0].Drawings)
        {
            DrawingStroke stroke = Assert.Single(shape.Strokes);
            Assert.Equal(plot.X, stroke.From.X, 1);
            Assert.Equal(plot.Right, stroke.To.X, 1);
        }

        // Both strokes are in the plot's first and last columns.
        Assert.Equal(2, DrawingFixture.Count(image, Salmon, plot.X, plot.Y, plot.X + 1, plot.Bottom));
        Assert.Equal(2, DrawingFixture.Count(image, Salmon, plot.Right - 1, plot.Y, plot.Right, plot.Bottom));
    }

    [Fact]
    public void A_text_and_a_retracements_labels_keep_their_on_screen_height_under_zoom()
    {
        static AnalysisSession Zoomed(bool withDrawings, bool zoomed)
        {
            AnalysisSession session = DrawingFixture.FittedSession();
            if (withDrawings)
            {
                DrawingFixture.Text(session, InPlot(session, 0.35f, 0.35f), "note");
                DrawingFixture.Build(
                    session,
                    DrawingKind.FibonacciRetracement,
                    InPlot(session, 0.55f, 0.15f),
                    InPlot(session, 0.70f, 0.85f));
            }

            if (zoomed)
            {
                Pt centre = session.View.DrawingPointAt(InPlot(session, 0.4f, 0.4f));
                session.View.Zoom(centre, 1.5f);
                session.View.ZoomVertical(centre, 1.5f);
            }

            return session;
        }

        static (float Height, int Rows) TextRows(bool zoomed)
        {
            using SKBitmap bare = DrawingFixture.Paint(Zoomed(false, zoomed), out _);
            using SKBitmap image = DrawingFixture.Paint(Zoomed(true, zoomed), out ChartSurface surface);
            DrawingShape text = surface.Panes[0].Drawings[0];
            PixelRect box = Assert.Single(text.Labels).Box;
            Assert.Null(text.Underline);

            int rows = 0;
            for (int y = (int)box.Y; y < (int)MathF.Ceiling(box.Bottom); y++)
            {
                if (Differing(bare, image, box.X, y, box.Right, y + 1) > 0)
                {
                    rows++;
                }
            }

            foreach (DrawingLabel label in surface.Panes[0].Drawings[1].Labels)
            {
                Assert.Equal(box.Height, label.Box.Height);
            }

            return (box.Height, rows);
        }

        (float Height, int Rows) fit = TextRows(zoomed: false);
        (float Height, int Rows) zoomedIn = TextRows(zoomed: true);

        Assert.Equal(HeadlessChartRenderer.MeasureDrawingText("note").Height, fit.Height);
        Assert.True(fit.Rows >= 5, $"the text covers only {fit.Rows} rows");
        Assert.Equal(fit.Height, zoomedIn.Height);
        Assert.Equal(fit.Rows, zoomedIn.Rows);
    }

    [Fact]
    public void An_appearance_scheme_does_not_recolour_a_drawing()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, InPlot(session, 0.40f, 0.15f));

        using SKBitmap dark = DrawingFixture.Paint(session, out _);
        int painted = CountInPlot(dark, session, Salmon);

        foreach (AppearanceScheme scheme in new[] { AppearanceScheme.LightNatural, AppearanceScheme.Trade })
        {
            session.View.SetAppearanceScheme(scheme);
            using SKBitmap other = DrawingFixture.Paint(session, out _);

            Assert.Equal(Salmon, session.Drawings.Placements()[0].Colour);
            Assert.Equal(painted, CountInPlot(other, session, Salmon));
        }

        Assert.True(painted >= session.View.PlotArea.Width - 2);
    }

    [Fact]
    public void A_session_with_no_drawings_paints_exactly_what_it_painted_before()
    {
        AnalysisSession untouched = DrawingFixture.FittedSession();
        using SKBitmap expected = DrawingFixture.Paint(untouched, out ChartSurface bare);
        Assert.Empty(bare.Panes[0].Drawings);

        // A build that was cancelled, and a two-point tool armed with no
        // point placed, leave nothing on the chart.
        AnalysisSession session = DrawingFixture.FittedSession();
        session.Drawings.Arm(DrawingKind.Segment);
        session.Drawings.PointerPressed(InPlot(session, 0.3f, 0.3f), 1);
        session.Drawings.KeyPressed(DrawingKey.Escape);
        session.Drawings.Arm(DrawingKind.Line);
        session.Drawings.PointerMoved(InPlot(session, 0.6f, 0.6f));

        using SKBitmap actual = DrawingFixture.Paint(session, out _);

        Assert.Equal(expected.Bytes, actual.Bytes);

        // Neither does a text being worded: the host's field shows it.
        session.Drawings.Arm(DrawingKind.Text);
        session.Drawings.PointerPressed(InPlot(session, 0.5f, 0.5f), 1);
        Assert.NotNull(session.Drawings.TextEntry);

        using SKBitmap wording = DrawingFixture.Paint(session, out _);

        Assert.Equal(expected.Bytes, wording.Bytes);
    }

    [Fact]
    public void Drawings_are_clipped_to_the_plot_area_and_only_the_price_pane_takes_them()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        session.AddIndicator(Fxpa.Core.Indicators.IndicatorPicker.Create("Sma"));
        DrawingFixture.Paint(session, out _).Dispose();

        DrawingFixture.Build(session, DrawingKind.VerticalLine, InPlot(session, 0.5f, 0.5f));
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, InPlot(session, 0.5f, 0.5f));
        DrawingFixture.Build(
            session, DrawingKind.Segment, InPlot(session, 0.05f, 0.2f), InPlot(session, 0.25f, 0.6f));

        // The view moves left until the segment straddles the plot's left
        // edge: part of it now lies under the price axis.
        session.View.Pan(new Pt(-session.View.PlotArea.Width * 0.15f, 0f), applySpaceLimit: false);

        using SKBitmap image = DrawingFixture.Paint(session, out ChartSurface surface);
        PixelRect plot = session.View.PlotArea;

        Assert.Equal(3, surface.Panes[0].Drawings.Count);
        Assert.Empty(surface.Panes[1].Drawings);
        DrawingStroke segment = Assert.Single(surface.Panes[0].Drawings[2].Strokes);
        Assert.True(segment.From.X < plot.X - 20f && segment.To.X > plot.X + 20f, "the segment does not straddle the edge");

        int inPlot = CountInPlot(image, session, Salmon);
        Assert.True(inPlot > 0);
        Assert.Equal(inPlot, DrawingFixture.Count(image, Salmon, 0, 0, image.Width, image.Height));
    }

    [Fact]
    public void A_build_in_progress_is_painted_from_its_point_to_the_pointer()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        Pt from = InPlot(session, 0.20f, 0.10f);
        Pt pointer = InPlot(session, 0.60f, 0.12f);
        session.Drawings.Arm(DrawingKind.Segment);
        session.Drawings.PointerPressed(from, 1);
        session.Drawings.PointerMoved(pointer);

        using SKBitmap image = DrawingFixture.Paint(session, out ChartSurface surface);

        DrawingStroke stroke = Assert.Single(Assert.Single(surface.Panes[0].Drawings).Strokes);
        Assert.Equal(from.X, stroke.From.X, 1);
        Assert.Equal(pointer.X, stroke.To.X, 1);
        Assert.Equal(pointer.Y, stroke.To.Y, 1);
        Assert.True(CountInPlot(image, session, Salmon) > 0);
        Assert.Equal(0, session.Drawings.Count);
    }

    [Fact]
    public void A_selected_segment_shows_a_square_on_each_point_the_hit_one_in_the_second_colour()
    {
        const string Grey = "#D3D3D3";
        const string Red = "#FF0000";

        // The segment lies in empty plot right of the newest bar, where
        // no candle's own red can be mistaken for a square.
        AnalysisSession session = DrawingFixture.FittedSession();
        session.View.Pan(new Pt(-400f, 0f), applySpaceLimit: false);
        DrawingFixture.Paint(session, out _).Dispose();
        PixelRect plot = session.View.PlotArea;
        var from = new Pt(plot.Right - 300f, plot.Y + 100f);
        var to = new Pt(plot.Right - 100f, plot.Y + 200f);
        DrawingFixture.Build(session, DrawingKind.Segment, from, to);

        using SKBitmap plain = DrawingFixture.Paint(session, out ChartSurface unselected);
        Assert.Empty(unselected.Panes[0].Drawings[0].Handles);
        Assert.Equal(0, DrawingFixture.Count(plain, Grey, from.X - 4, from.Y - 4, to.X + 5, to.Y + 5));

        // Selected on its first end point.
        DrawingFixture.Click(session, from);
        using SKBitmap image = DrawingFixture.Paint(session, out ChartSurface surface);

        IReadOnlyList<DrawingHandle> handles = surface.Panes[0].Drawings[0].Handles;
        Assert.Equal(2, handles.Count);
        Assert.True(handles[0].Hit);
        Assert.False(handles[1].Hit);

        // A five-pixel square outline is sixteen pixels.
        Assert.Equal(16, DrawingFixture.Count(image, Red, from.X - 3, from.Y - 3, from.X + 4, from.Y + 4));
        Assert.Equal(0, DrawingFixture.Count(image, Grey, from.X - 3, from.Y - 3, from.X + 4, from.Y + 4));
        Assert.Equal(16, DrawingFixture.Count(image, Grey, to.X - 3, to.Y - 3, to.X + 4, to.Y + 4));
        Assert.Equal(0, DrawingFixture.Count(image, Red, to.X - 3, to.Y - 3, to.X + 4, to.Y + 4));
    }

    [Fact]
    public void A_selected_drawings_strokes_are_painted_twice_as_wide_so_the_picked_line_stands_out()
    {
        // The level lies in empty plot right of the newest bar, where no
        // candle crosses it, and is picked far from its one control point.
        AnalysisSession session = DrawingFixture.FittedSession();
        session.View.Pan(new Pt(-400f, 0f), applySpaceLimit: false);
        DrawingFixture.Paint(session, out _).Dispose();
        PixelRect plot = session.View.PlotArea;
        float row = plot.Y + 120f;
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(plot.X + 50f, row));
        float column = plot.Right - 60f;

        int SalmonInTheColumn(SKBitmap image)
            => DrawingFixture.Count(image, Salmon, column, row - 6f, column + 1f, row + 7f);

        using SKBitmap plain = DrawingFixture.Paint(session, out ChartSurface unselected);
        Assert.Equal(1f, unselected.Panes[0].Drawings[0].StrokeWidth);
        Assert.Equal(1, SalmonInTheColumn(plain));

        DrawingFixture.Click(session, new Pt(column, row));
        using SKBitmap picked = DrawingFixture.Paint(session, out ChartSurface selected);
        Assert.Equal(DrawingShape.SelectedStrokeWidth, selected.Panes[0].Drawings[0].StrokeWidth);
        Assert.Equal(2, SalmonInTheColumn(picked));

        DrawingFixture.Click(session, new Pt(column, row + 60f));
        using SKBitmap dropped = DrawingFixture.Paint(session, out _);
        Assert.Equal(1, SalmonInTheColumn(dropped));
    }

    [Fact]
    public void A_text_shows_its_underline_while_it_is_selected_and_not_otherwise()
    {
        const string Red = "#FF0000";

        AnalysisSession session = DrawingFixture.FittedSession();
        session.View.Pan(new Pt(-400f, 0f), applySpaceLimit: false);
        DrawingFixture.Paint(session, out _).Dispose();
        PixelRect plot = session.View.PlotArea;
        var anchor = new Pt(plot.Right - 200f, plot.Y + 150f);

        int RedUnder(SKBitmap image, PixelRect box)
            => DrawingFixture.Count(image, Red, box.X, box.Bottom - 1, box.Right, box.Bottom + 2);

        DrawingFixture.Text(session, anchor, "note");
        using SKBitmap placed = DrawingFixture.Paint(session, out ChartSurface afterPlacing);
        DrawingShape text = Assert.Single(afterPlacing.Panes[0].Drawings);
        PixelRect box = Assert.Single(text.Labels).Box;
        Assert.Equal(anchor.X, box.X);
        Assert.Equal(anchor.Y, box.Y);
        Assert.Null(text.Underline);
        Assert.Equal(0, RedUnder(placed, box));

        // Selected by a click inside its painted rectangle.
        DrawingFixture.Click(session, new Pt(box.X + box.Width / 2f, box.Y + box.Height / 2f));
        using SKBitmap selected = DrawingFixture.Paint(session, out ChartSurface afterSelect);
        Assert.True(session.Drawings.Items[0].Selected);
        Assert.NotNull(afterSelect.Panes[0].Drawings[0].Underline);
        Assert.True(RedUnder(selected, box) >= box.Width - 2, "the selected text has no underline");
    }
}
