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

    /// <summary>One pass of the painter with the crosshair on, as the chart host runs it.</summary>
    private static SKBitmap Paint(AnalysisSession session, out ChartSurface surface)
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
            CrosshairVisible = view.CrosshairVisible,
            CrosshairPosition = view.CrosshairPosition,
            PriceFormat = AppConst.MessageFormatFor(session.Symbol),
            Titles = session.PaneTitles(),
            SplitterHeight = PaneSplitters.Height,
        };

        var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        surface = HeadlessChartRenderer.Render(canvas, binding.Bars, options);
        session.SyncView(surface.Panes[0].PlotArea, surface.DrawingSpaceDisplayLimit);
        return bitmap;
    }

    /// <summary>Puts the pointer on a pixel of the chart with the crosshair on, and paints.</summary>
    private static SKBitmap PointAt(AnalysisSession session, Pt pixel, out ChartSurface surface)
    {
        session.View.CrosshairVisible = true;
        session.PointAt(pixel);
        session.View.CrosshairPosition = session.View.DrawingPointAt(pixel);
        return Paint(session, out surface);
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
        Assert.True(
            DrawingFixture.Count(painted, plate, time.Plate.X, time.Plate.Y, time.Plate.Right, time.Plate.Bottom)
            > time.Plate.Width * time.Plate.Height * 0.5f,
            "the time's tag has no plate");

        // Nothing stands over the bars beside the pointer: outside the
        // two lines, the plot is as it is painted with the crosshair off.
        session.View.CrosshairVisible = false;
        using SKBitmap plain = Paint(session, out ChartSurface without);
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
        session.PointAt(new Pt(plot.X + 200f, plot.Y + 50f));
        Assert.False(session.View.CrosshairVisible);
        Paint(session, out ChartSurface surface).Dispose();
        Assert.Null(surface.Crosshair);
    }
}
