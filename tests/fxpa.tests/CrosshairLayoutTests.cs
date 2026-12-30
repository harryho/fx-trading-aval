using System.Globalization;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

public class CrosshairLayoutTests
{
    private const int Width = 1024;
    private const int Height = 640;

    /// <summary>A hundred bars of the pound with an RSI and a MACD under them, fitted.</summary>
    private static AnalysisSession Session()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        session.AddIndicator(IndicatorPicker.Create("Rsi"));
        session.AddIndicator(IndicatorPicker.Create("MACD"));
        Paint(session, out _).Dispose();
        return session;
    }

    /// <summary>
    /// One pass of the painter as the chart host runs it: the crosshair
    /// at the pointer's pixel while it is switched on, and the titles
    /// pointed again once the view has been synced from the paint.
    /// </summary>
    private static SKBitmap Paint(AnalysisSession session, out ChartSurface surface, Pt? pointer = null)
    {
        ChartViewState view = session.View;
        SessionBinding binding = session.Bind(Height);
        var options = new RenderOptions
        {
            Width = Width,
            Height = Height,
            FirstBar = 0,
            BarCount = binding.Bars.Count,
            BarWidth = view.Appearance.ItemWidth,
            ItemMargin = view.Appearance.ItemMargin,
            FontSize = view.Appearance.AxisLabelFontSize,
            Palette = view.Appearance.Palette,
            Overlays = binding.Overlays,
            Panes = binding.Panes,
            ViewZoom = view.ViewZoom,
            ViewPan = view.ViewPan,
            ViewZoomY = view.ViewZoomY,
            ViewPanY = view.ViewPanY,
            CrosshairAt = view.CrosshairVisible ? pointer : null,
            PriceFormat = AppConst.MessageFormatFor(session.Symbol),
            Titles = session.PaneTitles(),
            SplitterHeight = PaneSplitters.Height,
        };

        var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        surface = HeadlessChartRenderer.Render(canvas, binding.Bars, options);
        session.SyncView(surface.Panes[0].PlotArea, surface.DrawingSpaceDisplayLimit);
        if (pointer is { } at)
        {
            session.PointAt(CrosshairLayout.Stands(surface, at) ? at : null);
        }

        return bitmap;
    }

    /// <summary>Puts the pointer on a pixel of the chart with the crosshair on, and paints.</summary>
    private static SKBitmap PointAt(AnalysisSession session, Pt pixel, out ChartSurface surface)
    {
        session.View.CrosshairVisible = true;
        Paint(session, out _, pixel).Dispose();
        return Paint(session, out surface, pixel);
    }

    [Theory]
    [InlineData(0f, 8f, 100, 0)]
    [InlineData(7.9f, 8f, 100, 0)]
    [InlineData(8f, 8f, 100, 1)]
    [InlineData(799.9f, 8f, 100, 99)]
    public void A_column_belongs_to_the_bar_whose_pitch_holds_it(float column, float pitch, int bars, int bar)
        => Assert.Equal(bar, CrosshairLayout.BarAt(column, pitch, bars));

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(800f)]
    [InlineData(5000f)]
    public void A_column_outside_the_bars_belongs_to_none(float column)
        => Assert.Null(CrosshairLayout.BarAt(column, 8f, 100));

    [Fact]
    public void A_price_is_written_in_the_symbols_format_and_an_indicators_value_by_its_size()
    {
        Assert.Equal("1.5437", CrosshairLayout.ValueText(0, 1.54372f, "0.0000"));
        Assert.Equal("83.25", CrosshairLayout.ValueText(0, 83.247f, "0.00"));
        Assert.Equal(ReadoutText.Value(31.85f), CrosshairLayout.ValueText(1, 31.85f, "0.0000"));
    }

    [Fact]
    public void Over_the_prices_the_lines_and_the_two_tags_stand_where_the_pointer_is_and_nothing_else_is_drawn()
    {
        AnalysisSession session = Session();
        PixelRect plot = session.View.PlotArea;
        var pointer = new Pt(MathF.Round(plot.X + (plot.Width * 0.4f)), MathF.Round(plot.Y + (plot.Height * 0.3f)));
        using SKBitmap painted = PointAt(session, pointer, out ChartSurface surface);
        CrosshairSurface crosshair = surface.Crosshair!;
        string ink = session.View.Appearance.Palette.AxisLabelColour;

        Assert.Equal(pointer.X, crosshair.Pixel.X, 1);
        Assert.Equal(pointer.Y, crosshair.Pixel.Y, 1);
        Assert.Equal(0, crosshair.Pane);
        Assert.Equal(session.PointedBar, crosshair.Bar);

        // An upright line down every pane's plot, and a level line across the prices' alone.
        Assert.Equal(3, surface.Panes.Count);
        Assert.Equal(4, crosshair.Lines.Count);
        for (int pane = 0; pane < 3; pane++)
        {
            PixelRect area = surface.Panes[pane].PlotArea;
            Assert.Equal(new PixelLine(crosshair.Pixel.X, area.Y, crosshair.Pixel.X, area.Bottom), crosshair.Lines[pane]);
            Assert.True(
                DrawingFixture.Count(painted, ink, pointer.X - 1f, area.Y, pointer.X + 1f, area.Bottom) > area.Height * 0.6f,
                $"the upright line is not drawn down pane {pane}");
        }

        Assert.Equal(new PixelLine(plot.X, crosshair.Pixel.Y, plot.Right, crosshair.Pixel.Y), crosshair.Lines[3]);
        Assert.True(DrawingFixture.Count(painted, ink, plot.X, pointer.Y - 1f, plot.Right, pointer.Y + 1f) > plot.Width * 0.6f);
        PixelRect rsi = surface.Panes[1].PlotArea;
        Assert.True(
            DrawingFixture.Count(painted, ink, rsi.X, rsi.Y + 20f, rsi.Right, rsi.Y + 22f) < 20,
            "a level line is drawn across a pane the pointer is not over");

        // The price at the pointer's height, on the price axis, on a
        // plate of the titles' ink, to the places the title's four
        // prices are written to.
        string plate = session.View.Appearance.Palette.TitleColour;
        CrosshairTag value = crosshair.ValueTag!;
        float price = session.View.DrawingPointAt(pointer).Y;
        Assert.Equal(price.ToString("0.0000", CultureInfo.InvariantCulture), value.Text);
        Assert.Matches(@"^1\.5\d{3}$", value.Text);
        string open = session.PaneTitles()[0].Runs[2].Text;
        Assert.Equal(open.Length - open.IndexOf('.'), value.Text.Length - value.Text.IndexOf('.'));
        Assert.Equal(0f, value.Plate.X);
        Assert.Equal(plot.X - 1f, value.Plate.Right);
        Assert.InRange(pointer.Y, value.Plate.Y, value.Plate.Bottom);
        Assert.True(
            DrawingFixture.Count(painted, plate, value.Plate.X, value.Plate.Y, value.Plate.Right, value.Plate.Bottom)
            > value.Plate.Width * value.Plate.Height * 0.5f,
            "the price's tag has no plate");

        // The bar's time, under the plot on the time axis, centred on the line.
        CrosshairTag time = crosshair.TimeTag!;
        Assert.Equal(AxisLayout.FormatShortDateTime(session.Bars[crosshair.Bar!.Value].Time), time.Text);
        Assert.Equal(plot.Bottom + 1f, time.Plate.Y);
        Assert.Equal(pointer.X, time.Plate.X + (time.Plate.Width / 2f), 1);
        Assert.DoesNotContain(crosshair.TimesLeftOut, tick => !CrosshairLayout.Meets(
            time.Plate, surface.Panes[0].XTicks[tick].PixelX, Measure(surface.Panes[0].XTicks[tick].Label)));
        Assert.True(
            DrawingFixture.Count(painted, plate, time.Plate.X, time.Plate.Y, time.Plate.Right, time.Plate.Bottom)
            > time.Plate.Width * time.Plate.Height * 0.5f,
            "the time's tag has no plate");

        // Nothing stands over the bars beside the pointer: outside the
        // two lines, the plot is as it is painted with the crosshair off.
        session.View.CrosshairVisible = false;
        using SKBitmap plain = Paint(session, out ChartSurface without, pointer);
        Assert.Null(without.Crosshair);
        int changed = 0;
        for (int y = (int)plot.Y; y < (int)plot.Bottom; y++)
        {
            for (int x = (int)plot.X; x < (int)plot.Right; x++)
            {
                if (Math.Abs(x - pointer.X) > 1 && Math.Abs(y - pointer.Y) > 1 && painted.GetPixel(x, y) != plain.GetPixel(x, y))
                {
                    changed++;
                }
            }
        }

        Assert.Equal(0, changed);
    }

    public static IEnumerable<object[]> Schemes()
        => Enum.GetValues<AppearanceScheme>().Select(scheme => new object[] { scheme });

    [Theory]
    [MemberData(nameof(Schemes))]
    public void On_every_scheme_a_tag_is_the_plots_colour_on_a_plate_of_the_titles_and_reads(AppearanceScheme scheme)
    {
        AnalysisSession session = Session();
        session.View.SetAppearanceScheme(scheme);
        SchemePalette palette = session.View.Appearance.Palette;
        Paint(session, out _).Dispose();
        PixelRect plot = session.View.PlotArea;
        var pointer = new Pt(MathF.Round(plot.X + (plot.Width * 0.4f)), MathF.Round(plot.Y + (plot.Height * 0.3f)));
        using SKBitmap painted = PointAt(session, pointer, out ChartSurface surface);

        Assert.True(
            ColourCode.Contrast(palette.SeriesFill, palette.TitleColour) >= 4.5,
            $"on {scheme} a tag's text is {ColourCode.Contrast(palette.SeriesFill, palette.TitleColour):0.0} to 1 on its plate");
        foreach (CrosshairTag tag in new[] { surface.Crosshair!.ValueTag!, surface.Crosshair.TimeTag! })
        {
            float area = tag.Plate.Width * tag.Plate.Height;
            Assert.True(
                DrawingFixture.Count(painted, palette.TitleColour, tag.Plate.X, tag.Plate.Y, tag.Plate.Right, tag.Plate.Bottom) > area * 0.5f,
                $"on {scheme} the tag \"{tag.Text}\" has no plate of the titles' colour");
            Assert.True(
                DrawingFixture.Count(painted, palette.SeriesFill, tag.Plate.X, tag.Plate.Y, tag.Plate.Right, tag.Plate.Bottom) > 10,
                $"on {scheme} the tag \"{tag.Text}\" is not written in the plot's colour");
        }
    }

    [Fact]
    public void Over_an_indicators_pane_the_level_line_and_the_tag_are_that_panes_own()
    {
        AnalysisSession session = Session();
        PixelRect plot = session.View.PlotArea;
        Paint(session, out ChartSurface first).Dispose();
        PixelRect rsi = first.Panes[1].PlotArea;
        var pointer = new Pt(MathF.Round(plot.X + (plot.Width * 0.6f)), MathF.Round(rsi.Y + (rsi.Height / 2f)));

        using SKBitmap painted = PointAt(session, pointer, out ChartSurface surface);
        CrosshairSurface crosshair = surface.Crosshair!;

        Assert.Equal(1, crosshair.Pane);
        Assert.Equal(new PixelLine(rsi.X, crosshair.Pixel.Y, rsi.Right, crosshair.Pixel.Y), crosshair.Lines[3]);

        // The RSI runs from nought to a hundred: the tag reads its own scale, not a price.
        float read = float.Parse(crosshair.ValueTag!.Text, CultureInfo.InvariantCulture);
        Assert.InRange(read, 0f, 100f);
        Assert.Equal(ReadoutText.Value(CrosshairLayout.ValueAt(surface.Panes[1], pointer.Y)), crosshair.ValueTag.Text);
        Assert.Equal(CrosshairLayout.ValueAt(surface.Panes[1], pointer.Y), read, 1);
        Assert.InRange(pointer.Y, crosshair.ValueTag.Plate.Y, crosshair.ValueTag.Plate.Bottom);

        // The time's tag and the titles read the bar in the pointer's column all the same.
        Assert.Equal(AxisLayout.FormatShortDateTime(session.Bars[session.PointedBar!.Value].Time), crosshair.TimeTag!.Text);
        Assert.Equal(session.PointedBar, crosshair.Bar);
    }

    [Fact]
    public void In_the_room_right_of_the_newest_bar_the_lines_and_the_price_are_drawn_and_no_time()
    {
        AnalysisSession session = Session();
        PixelRect plot = session.View.PlotArea;
        var pointer = new Pt(plot.Right - 10f, plot.Y + 50f);
        PointAt(session, pointer, out ChartSurface surface).Dispose();
        CrosshairSurface crosshair = surface.Crosshair!;

        Assert.Null(crosshair.Bar);
        Assert.Equal(4, crosshair.Lines.Count);
        Assert.NotNull(crosshair.ValueTag);
        Assert.Null(crosshair.TimeTag);
    }

    [Fact]
    public void With_the_crosshair_off_nothing_of_it_is_drawn()
    {
        AnalysisSession session = Session();
        PixelRect plot = session.View.PlotArea;
        var pointer = new Pt(plot.X + 200f, plot.Y + 50f);
        Assert.False(session.View.CrosshairVisible);
        Paint(session, out ChartSurface surface, pointer).Dispose();
        Assert.Null(surface.Crosshair);
        Assert.NotNull(session.PointedBar);
    }

    public static IEnumerable<object[]> BesideThePlots()
    {
        // In the price margin, right of the plots, and above and below the chart.
        yield return new object[] { "the price margin", -1f, 0, -40f, false };
        yield return new object[] { "the room right of the plots", 2f, 0, -40f, false };
        yield return new object[] { "the room above the chart", 0.5f, 0, -8f, true };
        yield return new object[] { "the room below the chart", 0.5f, 2, 12f, false };
    }

    [Theory]
    [MemberData(nameof(BesideThePlots))]
    public void Beside_the_plots_and_off_the_chart_there_is_no_crosshair_and_the_titles_read_the_newest_bar(
        string where, float across, int pane, float fromTheEdge, bool fromTheTop)
    {
        AnalysisSession session = Session();
        Paint(session, out ChartSurface first).Dispose();
        PixelRect area = first.Panes[pane].PlotArea;
        float x = across < 0f ? area.X - 10f : across > 1f ? area.Right + 3f : MathF.Round(area.X + (area.Width * across));
        float y = fromTheTop ? area.Y + fromTheEdge : area.Bottom + fromTheEdge;
        var pointer = new Pt(x, y);
        PixelRect plots = first.Panes[0].PlotArea;
        Assert.True(
            x < plots.X || x >= plots.Right || y < 0f || y >= Height,
            $"{where} is on the chart between the plots' edges at ({x}, {y})");

        // The pointer comes from inside the prices' plot, where it had a crosshair and a bar.
        var inside = new Pt(MathF.Round(first.Panes[0].PlotArea.X + 300f), first.Panes[0].PlotArea.Y + 60f);
        PointAt(session, inside, out ChartSurface over).Dispose();
        Assert.NotNull(over.Crosshair);
        Assert.NotNull(session.PointedBar);
        string pointed = session.PaneTitles()[0].Text;

        using SKBitmap painted = PointAt(session, pointer, out ChartSurface surface);
        Assert.True(surface.Crosshair is null, $"a crosshair is drawn with the pointer on {where}");
        Assert.Null(session.PointedBar);
        Assert.Equal(session.Bars.Count - 1, session.ReadoutBar);
        Assert.NotEqual(pointed, session.PaneTitles()[0].Text);

        // Not a pixel of it: the frame is the one painted with the crosshair off.
        session.View.CrosshairVisible = false;
        using SKBitmap plain = Paint(session, out _, pointer);
        for (int row = 0; row < Height; row++)
        {
            for (int column = 0; column < Width; column++)
            {
                Assert.True(
                    painted.GetPixel(column, row) == plain.GetPixel(column, row),
                    $"with the pointer on {where} the crosshair changed pixel ({column}, {row})");
            }
        }
    }

    public static IEnumerable<object[]> BetweenThePlots()
    {
        // On the time axis under the prices, on the bar between two panes,
        // over the prices' top margin, and on the foot of the last pane.
        yield return new object[] { "the time axis", 0, 8f, false };
        yield return new object[] { "the bar between two panes", 1, -3f, true };
        yield return new object[] { "the margin over the prices", 0, -3f, true };
        yield return new object[] { "the foot of the last pane", 2, 4f, false };
    }

    [Theory]
    [MemberData(nameof(BetweenThePlots))]
    public void Between_the_plots_the_upright_line_and_the_time_stay_and_the_level_line_and_the_value_go(
        string where, int pane, float fromTheEdge, bool fromTheTop)
    {
        AnalysisSession session = Session();
        Paint(session, out ChartSurface first).Dispose();
        PixelRect prices = first.Panes[0].PlotArea;
        PixelRect area = first.Panes[pane].PlotArea;
        float x = MathF.Round(prices.X + (prices.Width * 0.5f));
        var pointer = new Pt(x, fromTheTop ? area.Y + fromTheEdge : area.Bottom + fromTheEdge);
        Assert.True(CrosshairLayout.PaneAt(first, pointer) < 0, $"{where} is inside a plot at ({pointer.X}, {pointer.Y})");
        Assert.True(pointer.Y >= 0f && pointer.Y < Height, $"{where} is off the chart at {pointer.Y}");
        string ink = session.View.Appearance.Palette.AxisLabelColour;
        string plate = session.View.Appearance.Palette.TitleColour;

        // The pointer comes straight down, or up, from a plot at the same column.
        var inside = new Pt(x, prices.Y + 60f);
        PointAt(session, inside, out ChartSurface over).Dispose();
        CrosshairSurface whole = over.Crosshair!;
        Assert.Equal(first.Panes.Count + 1, whole.Lines.Count);
        Assert.NotNull(whole.ValueTag);
        int bar = whole.Bar!.Value;
        string read = session.PaneTitles()[0].Text;
        Assert.NotEqual(session.Bars.Count - 1, bar);

        using SKBitmap painted = PointAt(session, pointer, out ChartSurface surface);
        CrosshairSurface crosshair = surface.Crosshair!;
        Assert.True(crosshair is not null, $"no crosshair is drawn with the pointer on {where}");

        // The upright line down every pane, and the time's tag, as they were.
        Assert.Equal(first.Panes.Count, crosshair.Lines.Count);
        for (int i = 0; i < first.Panes.Count; i++)
        {
            PixelRect plot = surface.Panes[i].PlotArea;
            Assert.Equal(whole.Lines[i], crosshair.Lines[i]);
            Assert.True(
                DrawingFixture.Count(painted, ink, x - 1f, plot.Y, x + 1f, plot.Bottom) > plot.Height * 0.6f,
                $"with the pointer on {where} the upright line is not drawn down pane {i}");
        }

        Assert.Equal(whole.TimeTag, crosshair.TimeTag);
        PixelRect time = crosshair.TimeTag!.Plate;
        Assert.True(DrawingFixture.Count(painted, plate, time.X, time.Y, time.Right, time.Bottom) > time.Width * time.Height * 0.5f);

        // The same bar is read, in the tag and in the titles.
        Assert.Equal(bar, crosshair.Bar);
        Assert.Equal(bar, session.PointedBar);
        Assert.Equal(read, session.PaneTitles()[0].Text);

        // No pane is pointed at, so there is no level line and no value's tag.
        Assert.Null(crosshair.Pane);
        Assert.Null(crosshair.ValueTag);
        Assert.All(crosshair.Lines, line => Assert.Equal(line.X1, line.X2));
        session.View.CrosshairVisible = false;
        using SKBitmap plain = Paint(session, out _, pointer);
        foreach (PaneSurface each in surface.Panes)
        {
            for (int row = (int)each.PlotArea.Y; row < (int)each.PlotArea.Bottom; row++)
            {
                for (int column = 0; column < (int)each.PlotArea.X - 1; column++)
                {
                    Assert.True(
                        painted.GetPixel(column, row) == plain.GetPixel(column, row),
                        $"with the pointer on {where} something stands in the margin at ({column}, {row})");
                }
            }
        }

        // Nothing but the level line and the value's tag differs from the whole crosshair's frame.
        using SKBitmap before = PointAt(session, inside, out _);
        for (int row = 0; row < Height; row++)
        {
            bool onTheLevel = Math.Abs(row - inside.Y) <= 1f || (row >= whole.ValueTag!.Plate.Y && row < whole.ValueTag.Plate.Bottom);
            for (int column = 0; column < Width && !onTheLevel; column++)
            {
                Assert.True(
                    painted.GetPixel(column, row) == before.GetPixel(column, row),
                    $"with the pointer on {where} pixel ({column}, {row}) is not the whole crosshair's");
            }
        }
    }

    [Fact]
    public void Bars_that_move_under_a_still_pointer_leave_the_lines_where_they_are_and_change_what_is_read()
    {
        AnalysisSession session = Session();
        Paint(session, out ChartSurface first).Dispose();
        PixelRect rsi = first.Panes[1].PlotArea;
        var pointer = new Pt(MathF.Round(rsi.X + (rsi.Width * 0.5f)), MathF.Round(rsi.Y + (rsi.Height * 0.5f)));
        PointAt(session, pointer, out ChartSurface before).Dispose();
        CrosshairSurface was = before.Crosshair!;
        int barBefore = was.Bar!.Value;
        Assert.Equal(barBefore, session.PointedBar);

        // The bars move three to the left under the pointer; the pointer does not move.
        session.View.Pan(new Pt(-3f * session.View.Pitch * session.View.ViewZoom, 0f), applySpaceLimit: false);
        PointAt(session, pointer, out ChartSurface after).Dispose();
        CrosshairSurface now = after.Crosshair!;

        Assert.Equal(pointer, now.Pixel);
        Assert.Equal(was.Lines, now.Lines);
        Assert.Equal(was.ValueTag, now.ValueTag);
        Assert.Equal(barBefore + 3, now.Bar);
        Assert.Equal(now.Bar, session.PointedBar);
        Assert.Equal(AxisLayout.FormatShortDateTime(session.Bars[barBefore + 3].Time), now.TimeTag!.Text);
        Assert.Equal(now.TimeTag.Text, session.PaneTitles()[0].Runs[1].Text);
    }

    [Fact]
    public void The_level_is_placed_through_the_pointed_panes_own_scale_whatever_the_prices_scale_does()
    {
        AnalysisSession session = Session();
        Paint(session, out ChartSurface first).Dispose();
        PixelRect rsi = first.Panes[1].PlotArea;
        var pointer = new Pt(MathF.Round(rsi.X + (rsi.Width * 0.5f)), MathF.Round(rsi.Y + (rsi.Height * 0.5f)));
        PointAt(session, pointer, out ChartSurface before).Dispose();
        string read = before.Crosshair!.ValueTag!.Text;

        // The prices' scale is stretched; the RSI's own is not.
        PixelRect prices = before.Panes[0].PlotArea;
        session.View.ZoomVertical(session.View.DrawingPointAt(new Pt(prices.X + 100f, prices.Y + 100f)), 2f);
        PointAt(session, pointer, out ChartSurface after).Dispose();

        Assert.Equal(pointer.Y, after.Crosshair!.Pixel.Y);
        Assert.Equal(read, after.Crosshair.ValueTag!.Text);
    }

    [Fact]
    public void A_time_the_tag_meets_is_left_out_and_its_tick_is_kept()
    {
        AnalysisSession session = Session();
        Paint(session, out ChartSurface first).Dispose();
        PaneSurface price = first.Panes[0];
        string ink = session.View.Appearance.Palette.AxisLabelColour;

        // A tick whose time is drawn, well inside the plot.
        int tick = Enumerable.Range(0, price.XTicks.Count).First(i =>
            price.XTicks[i].Label.Length > 0
            && price.XTicks[i].PixelX > price.PlotArea.X + 150f
            && AxisLayout.TimeLabelFits(price.XTicks[i].PixelX, Measure(price.XTicks[i].Label), price.PlotArea));
        XAxisTick at = price.XTicks[tick];
        float labelWidth = Measure(at.Label);
        using SKBitmap plain = Paint(session, out _);
        int labelInk = DrawingFixture.Count(plain, ink, at.PixelX, at.LabelY, at.PixelX + labelWidth, at.LabelY + 12f);
        Assert.True(labelInk > 20, "the time is not drawn with the crosshair off");

        // The pointer a little right of the tick: the tag's plate lies over the time's first letters.
        var pointer = new Pt(MathF.Round(at.PixelX + 30f), price.PlotArea.Y + 60f);
        using SKBitmap painted = PointAt(session, pointer, out ChartSurface surface);
        CrosshairSurface crosshair = surface.Crosshair!;
        PixelRect plate = crosshair.TimeTag!.Plate;
        Assert.True(plate.X < at.PixelX + labelWidth && plate.Right > at.PixelX, "the tag does not stand over the time");
        Assert.Contains(tick, crosshair.TimesLeftOut);

        // The part of the time that stood clear of the plate is gone too.
        float clearFrom = MathF.Max(plate.Right + 1f, at.PixelX);
        float clearTo = MathF.Min(plate.X - 1f, at.PixelX + labelWidth);
        int loose = DrawingFixture.Count(painted, ink, clearFrom, at.LabelY, at.PixelX + labelWidth + 2f, at.LabelY + 12f)
                    + (clearTo > at.PixelX ? DrawingFixture.Count(painted, ink, at.PixelX + 2f, at.LabelY, clearTo, at.LabelY + 12f) : 0);
        Assert.True(loose == 0, $"{loose} pixels of a time the tag meets are still drawn beside it");

        // The pointer further right, so that the plate meets the time's
        // last letters alone and stands clear of its tick: the letters
        // left of the plate are gone, and the tick is painted.
        var further = new Pt(MathF.Round(at.PixelX + labelWidth + (plate.Width / 2f) - 8f), price.PlotArea.Y + 60f);
        using SKBitmap tail = PointAt(session, further, out ChartSurface later);
        PixelRect moved = later.Crosshair!.TimeTag!.Plate;
        Assert.True(
            moved.X > at.PixelX + 12f && moved.X < at.PixelX + labelWidth,
            "the tag does not stand over the time's last letters alone");
        Assert.Contains(tick, later.Crosshair.TimesLeftOut);
        Assert.Equal(0, DrawingFixture.Count(tail, ink, at.PixelX + 2f, at.LabelY, moved.X - 1f, at.LabelY + 12f));
        int row = (int)price.PlotArea.Bottom + 2;
        Assert.Equal(plain.GetPixel((int)at.PixelX, row), tail.GetPixel((int)at.PixelX, row));
        Assert.NotEqual(tail.GetPixel((int)at.PixelX, row), tail.GetPixel((int)at.PixelX + 3, row));

        // Every other time is drawn as it was.
        for (int i = 0; i < price.XTicks.Count; i++)
        {
            XAxisTick other = surface.Panes[0].XTicks[i];
            if (other.Label.Length == 0 || crosshair.TimesLeftOut.Contains(i)
                || !AxisLayout.TimeLabelFits(other.PixelX, Measure(other.Label), price.PlotArea))
            {
                continue;
            }

            Assert.False(CrosshairLayout.Meets(plate, other.PixelX, Measure(other.Label)));
            Assert.True(
                DrawingFixture.Count(painted, ink, other.PixelX, other.LabelY, other.PixelX + Measure(other.Label), other.LabelY + 12f) > 20,
                $"the time \"{other.Label}\", which the tag does not meet, is not drawn");
        }
    }

    [Theory]
    [InlineData(100f, 60f, 110f, 40f, true)]
    [InlineData(100f, 60f, 60f, 38f, true)]
    [InlineData(100f, 60f, 164f, 40f, false)]
    [InlineData(100f, 60f, 20f, 76f, false)]
    [InlineData(100f, 60f, 163f, 40f, true)]
    [InlineData(100f, 60f, 20f, 77f, true)]
    public void A_time_meets_a_tag_where_it_overlaps_the_plate_or_stands_within_the_tags_padding_of_it(
        float plateX, float plateWidth, float labelX, float labelWidth, bool meets)
        => Assert.Equal(meets, CrosshairLayout.Meets(new PixelRect(plateX, 300f, plateWidth, 18f), labelX, labelWidth));

    [Fact]
    public void A_value_longer_than_the_margin_has_a_plate_as_wide_as_itself()
    {
        AnalysisSession session = Session();
        Paint(session, out ChartSurface surface).Dispose();
        PaneSurface macd = surface.Panes[2];
        var pointer = new Pt(MathF.Round(macd.PlotArea.X + 200f), MathF.Round(macd.PlotArea.Y + (macd.PlotArea.Height / 2f)));

        // A measure that makes every text wider than the margin, as a long value is.
        float wide = macd.PlotArea.X + 40f;
        CrosshairSurface crosshair = CrosshairLayout.Build(
            new CrosshairRequest(surface, session.Bars, session.View.Pitch, pointer) { Measure = (_, _) => wide })!;
        CrosshairTag tag = crosshair.ValueTag!;
        Assert.Equal(tag.TextX + wide + (2 * CrosshairLayout.TagPadding), tag.Plate.Right);
        Assert.True(tag.Plate.Right > macd.PlotArea.X);

        // One that fits the margin leaves the plate the margin's width.
        CrosshairSurface narrow = CrosshairLayout.Build(
            new CrosshairRequest(surface, session.Bars, session.View.Pitch, pointer) { Measure = (_, _) => 10f })!;
        Assert.Equal(macd.PlotArea.X - 1f, narrow.ValueTag!.Plate.Right);
    }

    private static float Measure(string text)
    {
        using var font = new SKFont(SKTypeface.Default, 11f);
        return font.MeasureText(text);
    }
}
