using System.Globalization;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The data box as the one painter draws it with no window: what it reads,
/// where it stands, how it keeps to its share, and the titles beside it,
/// which keep only their names while it reads the bar.
/// </summary>
public class DataBoxLayoutTests
{
    private const int Width = 1024;
    private const int Height = 640;

    private static readonly float LineHeight = TitleLineHeight();

    private static float TitleLineHeight()
    {
        using var font = new SKFont(SKTypeface.Default, PaneTitles.FontSize);
        return font.Metrics.Descent - font.Metrics.Ascent;
    }

    private static float Measure(string text)
    {
        using var font = new SKFont(SKTypeface.Default, PaneTitles.FontSize);
        return font.MeasureText(text);
    }

    /// <summary>A hundred bars of the pound, fitted, with the crosshair on and the indicators named.</summary>
    private static AnalysisSession Session(params string[] indicators)
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        foreach (string name in indicators)
        {
            session.AddIndicator(IndicatorPicker.Create(name));
        }

        session.View.CrosshairVisible = true;
        Paint(session, out _).Dispose();
        return session;
    }

    private static RenderOptions Options(AnalysisSession session, SessionBinding binding, Pt? pointer, int height, int width = Width)
    {
        ChartViewState view = session.View;
        return new RenderOptions
        {
            Width = width,
            Height = height,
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
            DataBox = view.CrosshairVisible && pointer is not null ? session.DataBoxContent() : null,
            SplitterHeight = PaneSplitters.Height,
        };
    }

    /// <summary>
    /// One pass of the painter as the chart host runs it: the crosshair at
    /// the pointer, the box's content for the pointed bar, and the bar
    /// pointed again once the view has been synced from the paint.
    /// </summary>
    private static SKBitmap Paint(
        AnalysisSession session, out ChartSurface surface, Pt? pointer = null, int height = Height, int width = Width)
    {
        SessionBinding binding = session.Bind(height);
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        surface = HeadlessChartRenderer.Render(canvas, binding.Bars, Options(session, binding, pointer, height, width));
        session.SyncView(surface.Panes[0].PlotArea, surface.DrawingSpaceDisplayLimit);
        session.PointAt(pointer is { } at && CrosshairLayout.Stands(surface, at) ? at : null);
        return bitmap;
    }

    /// <summary>Points at a pixel and paints twice, as the chart does when the pointed bar changes.</summary>
    private static SKBitmap PointAt(
        AnalysisSession session, Pt pixel, out ChartSurface surface, int height = Height, int width = Width)
    {
        Paint(session, out _, pixel, height, width).Dispose();
        return Paint(session, out surface, pixel, height, width);
    }

    private static Pt In(PixelRect plot, float across, float down)
        => new(MathF.Round(plot.X + (plot.Width * across)), MathF.Round(plot.Y + (plot.Height * down)));

    private static bool On(PixelRect plate, Pt pixel)
        => pixel.X >= plate.X && pixel.X < plate.Right && pixel.Y >= plate.Y && pixel.Y < plate.Bottom;

    private static string[] Texts(IReadOnlyList<PlacedRun> row) => row.Select(run => run.Text).ToArray();

    /// <summary>An indicator's row in the box: its bare name, then its values.</summary>
    internal static (string Name, List<PlacedRun> Values) Read(DataBoxSurface box, SessionIndicator indicator)
    {
        string name = IndicatorPicker.BareNameOf(indicator.Indicator);
        IReadOnlyList<PlacedRun>? row = box.Rows.FirstOrDefault(row => row.Count > 1 && row[0].Text == name);
        Assert.True(row is not null, $"the box has no row for {name}");
        return (row[0].Text, row.Skip(1).ToList());
    }

    private static string Four(double price) => price.ToString("0.0000", CultureInfo.InvariantCulture);

    private static DataBoxSurface? Build(ChartSurface surface, CrosshairSurface crosshair, params DataBoxIndicator[] indicators)
    {
        var prices = new[] { new TitleRun("O 1.5000"), new TitleRun("H 1.5000"), new TitleRun("L 1.5000"), new TitleRun("C 1.5000") };
        var content = new DataBoxContent(crosshair.Bar!.Value, prices, indicators, Array.Empty<PaneTitle>());
        return DataBoxLayout.Build(new DataBoxRequest(surface, crosshair, content) { LineHeight = LineHeight, Measure = Measure });
    }

    // The painter's blend of the plate may round a channel the other way from the arithmetic's.
    private static int Near(SKBitmap bitmap, string hex, PixelRect area)
    {
        SKColor colour = SKColor.Parse(hex);
        int count = 0;
        for (int y = (int)area.Y; y < (int)area.Bottom; y++)
        {
            for (int x = (int)area.X; x < (int)area.Right; x++)
            {
                SKColor pixel = bitmap.GetPixel(x, y);
                if (Math.Abs(pixel.Red - colour.Red) <= 1 && Math.Abs(pixel.Green - colour.Green) <= 1 && Math.Abs(pixel.Blue - colour.Blue) <= 1)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static float Room(IndicatorOutput output, int bar)
        => Math.Max(Measure(ReadoutText.Value(output.Values[bar])), Measure(output.Widest));

    private static DataBoxIndicator Made(string name, int lines)
        => new(name, Enumerable.Range(0, lines).Select(_ => new TitleRun("-0.00001", "#FF0000")).ToArray());

    [Fact]
    public void The_box_reads_the_pointed_bar_one_row_a_thing_under_the_price_panes_title()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        PixelRect plot = session.View.PlotArea;
        PointAt(session, In(plot, 0.6f, 0.6f), out ChartSurface surface).Dispose();

        DataBoxSurface box = surface.DataBox!;
        CrosshairSurface crosshair = surface.Crosshair!;
        int bar = crosshair.Bar!.Value;
        Bar read = session.Bars[bar];
        Assert.Equal(0, box.Pane);
        Assert.Equal(DataBoxCorner.TopLeft, box.Corner);
        Assert.Equal(plot.X + PaneTitles.Inset, box.Plate.X);
        Assert.Equal(PaneTitles.Bottom(plot, LineHeight) + PaneTitles.Inset, box.Plate.Y);

        Assert.Equal(new[] { crosshair.TimeTag!.Text + " · " + crosshair.ValueTag!.Text }, Texts(box.Rows[0]));
        Assert.Equal(AxisLayout.FormatShortDateTime(read.Time), crosshair.TimeTag.Text);
        Assert.Equal(new[] { "O " + Four(read.Open), "H " + Four(read.High), "L " + Four(read.Low), "C " + Four(read.Close) }, Texts(box.Rows[1]));

        SessionIndicator rsi = session.Panes[0].Indicators[0];
        Assert.Equal(new[] { "RSI", ReadoutText.Value(rsi.Outputs[0].Values[bar]) }, Texts(box.Rows[2]));
        Assert.Equal(new string?[] { null, rsi.Outputs[0].Colour }, box.Rows[2].Select(run => run.Colour));
        SessionIndicator macd = session.Panes[1].Indicators[0];
        Assert.StartsWith(IndicatorPicker.OwnMark, IndicatorPicker.ShortNameOf(macd.Indicator));
        Assert.Equal(new[] { "MACD" }.Concat(macd.Outputs.Select(output => ReadoutText.Value(output.Values[bar]))), Texts(box.Rows[3]));
        Assert.Equal(new string?[] { null }.Concat(macd.Outputs.Select(output => output.Colour)), box.Rows[3].Select(run => run.Colour));
        Assert.Equal(4, box.Rows.Count);
        Assert.Equal(0, box.LeftOut);

        Assert.Equal(Room(rsi.Outputs[0], bar), box.Rows[2][1].Right - box.Rows[2][1].TextX, 3);
        Assert.Equal(macd.Outputs.Select(output => Room(output, bar)), box.Rows[3].Skip(1).Select(run => run.Right - run.TextX));
        Assert.All(box.Rows, row => Assert.All(row.Skip(1).Zip(row), pair => Assert.Equal(DataBoxLayout.RunGap, pair.First.Left - pair.Second.Right, 3)));
        Assert.Equal(MathF.Ceiling(box.Rows.Max(row => row[^1].Right) - box.Rows[0][0].Left + (2 * DataBoxLayout.Padding)), box.Plate.Width);
        Assert.True(box.Plate.Width <= DataBoxLayout.MostWidth(plot), $"the box is {box.Plate.Width} wide, past its share {DataBoxLayout.MostWidth(plot)}");
    }

    [Fact]
    public void While_the_box_reads_the_bar_the_titles_keep_their_names_and_they_read_again_when_it_goes()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        PixelRect plot = session.View.PlotArea;
        Pt pointer = In(plot, 0.6f, 0.6f);
        PointAt(session, pointer, out ChartSurface surface).Dispose();

        Assert.NotNull(surface.DataBox);
        Assert.Equal(new[] { session.Symbol + " · " + Intervals.Label(session.Period) }, surface.Panes[0].Title!.Runs.Select(run => run.Text));
        for (int pane = 1; pane < 3; pane++)
        {
            Assert.Equal(new[] { session.Panes[pane - 1].Indicators[0].Title }, surface.Panes[pane].Title!.Runs.Select(run => run.Text));
            Assert.NotNull(surface.Panes[pane].CloseBox);
        }

        // Right of the newest bar there is no bar to read, and the titles read the newest.
        PointAt(session, new Pt(plot.Right - 2f, pointer.Y), out surface).Dispose();
        Assert.Null(surface.Crosshair!.TimeTag);
        Assert.Null(surface.DataBox);
        Assert.Equal(session.PaneTitles().Select(title => title.Text), surface.Panes.Select(pane => pane.Title!.Text));
        Assert.Equal(6, surface.Panes[0].Title!.Runs.Count);

        session.SetDataBox(false);
        PointAt(session, pointer, out surface).Dispose();
        Assert.Null(surface.DataBox);
        Assert.Equal(session.PointedBar, surface.Crosshair!.Bar);
        Assert.Equal(surface.Crosshair.TimeTag!.Text, surface.Panes[0].Title!.Runs[1].Text);
        Assert.Equal(4, surface.Panes[2].Title!.Runs.Count);
    }

    [Fact]
    public void The_box_steps_to_the_top_right_while_the_pointer_is_in_its_corner_and_never_lies_under_the_pointer()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        PixelRect plot = session.View.PlotArea;
        PointAt(session, In(plot, 0.6f, 0.6f), out ChartSurface surface).Dispose();
        PixelRect left = surface.DataBox!.Plate;

        PointAt(session, new Pt(left.X + (left.Width / 2f), left.Y + (left.Height / 2f)), out surface).Dispose();
        DataBoxSurface box = surface.DataBox!;
        Assert.Equal(DataBoxCorner.TopRight, box.Corner);
        Assert.Equal(plot.Right - PaneTitles.Inset - box.Plate.Width, box.Plate.X);
        Assert.Equal(left.Y, box.Plate.Y);

        // Still within the titles' inset of its left place, it stays right; past it, it goes back.
        PointAt(session, new Pt(left.Right + PaneTitles.Inset - 1f, left.Bottom + PaneTitles.Inset - 1f), out surface).Dispose();
        Assert.Equal(DataBoxCorner.TopRight, surface.DataBox!.Corner);
        PointAt(session, new Pt(left.Right + PaneTitles.Inset + 1f, left.Bottom + PaneTitles.Inset - 1f), out surface).Dispose();
        Assert.Equal(DataBoxCorner.TopLeft, surface.DataBox!.Corner);

        DataBoxContent content = session.DataBoxContent()!;
        int boxes = 0;
        for (float y = 0f; y < Height; y += 6f)
        {
            for (float x = plot.X; x < plot.Right; x += 6f)
            {
                var pixel = new Pt(x, y);
                CrosshairSurface? crosshair = CrosshairLayout.Build(
                    new CrosshairRequest(surface, session.Bars, session.View.Pitch, pixel) { Measure = (text, size) => Measure(text) });
                if (crosshair is null || DataBoxLayout.Build(new DataBoxRequest(surface, crosshair, content) { LineHeight = LineHeight, Measure = Measure }) is not { } placed)
                {
                    continue;
                }

                boxes++;
                Assert.NotEqual(DataBoxCorner.None, placed.Corner);
                Assert.False(On(placed.Plate, pixel), $"the box at {placed.Plate} lies under the pointer at {x}, {y}");
            }
        }

        Assert.True(boxes > 5000, $"only {boxes} pointer places read a bar");
    }

    [Fact]
    public void A_pane_too_short_gives_the_box_to_the_price_pane_and_where_that_is_too_short_the_last_are_counted()
    {
        AnalysisSession session = Session("Rsi", "MACD", "Stoch", "Roc");
        PaintAt(session, Height, out ChartSurface surface, pane: 3);
        DataBoxSurface box = surface.DataBox!;
        Assert.Equal(3, surface.Crosshair!.Pane);
        Assert.True(surface.Panes[3].PlotArea.Height < box.Plate.Height);
        Assert.Equal(0, box.Pane);
        Assert.Equal(0, box.LeftOut);
        Assert.Equal(6, box.Rows.Count);

        // In a window less than half as tall the price pane holds the first indicators whole
        // and a count of the rest; no title reads a value while the box shows.
        PaintAt(session, 300, out surface, pane: 0);
        box = surface.DataBox!;
        Assert.Equal(0, box.Pane);
        Assert.InRange(box.LeftOut, 1, 3);
        int kept = 4 - box.LeftOut;
        Assert.Equal(2 + kept + 1, box.Rows.Count);
        Assert.Equal(new[] { "+ " + box.LeftOut + " more" }, Texts(box.Rows[^1]));

        // Twice as many as it holds and one more, so the count left out is never the count read.
        DataBoxSurface more = Build(surface, surface.Crosshair!, Enumerable.Range(0, (2 * kept) + 1).Select(i => Made("R" + i, 1)).ToArray())!;
        Assert.Equal(kept + 1, more.LeftOut);
        Assert.Equal(new[] { "+ " + (kept + 1) + " more" }, Texts(more.Rows[^1]));

        for (int i = 0; i < kept; i++)
        {
            SessionIndicator indicator = session.Panes[i].Indicators[0];
            Assert.Equal(indicator.Outputs.Count, Read(box, indicator).Values.Count);
        }

        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(new[] { session.Panes[i].Indicators[0].Title }, surface.Panes[i + 1].Title!.Runs.Select(run => run.Text));
        }

        Assert.True(box.Plate.Bottom <= surface.Panes[0].PlotArea.Bottom - PaneTitles.Inset);

        static void PaintAt(AnalysisSession session, int height, out ChartSurface surface, int pane)
        {
            Paint(session, out surface, null, height).Dispose();
            PixelRect plot = surface.Panes[pane].PlotArea;
            PointAt(session, new Pt(MathF.Round(plot.X + (plot.Width * 0.6f)), MathF.Round(plot.Y + (plot.Height * 0.7f))), out surface, height);
        }
    }

    [Fact]
    public void As_the_pointer_crosses_the_bars_the_box_keeps_its_size_and_its_marks_stay_put()
    {
        AnalysisSession session = Session("Rsi", "MACD", "Stoch");
        PixelRect plot = session.View.PlotArea;
        var sizes = new HashSet<(float, float)>();
        var marks = new HashSet<string>();
        var bars = new HashSet<int>();
        for (float across = 0.05f; across < 0.7f; across += 0.03f)
        {
            PointAt(session, In(plot, across, 0.8f), out ChartSurface surface).Dispose();
            DataBoxSurface box = surface.DataBox!;
            bars.Add(session.DataBoxContent()!.Bar);
            sizes.Add((box.Plate.Width, box.Plate.Height));
            marks.Add(string.Join(" ", box.Rows.SelectMany(row => row).Where(run => run.Colour is not null).Select(run => run.Left.ToString(CultureInfo.InvariantCulture))));
        }

        Assert.Single(sizes);
        Assert.Single(marks);
        Assert.True(bars.Count > 15, $"the pointer crossed only {bars.Count} bars");
    }

    [Fact]
    public void A_box_past_its_share_cuts_the_end_of_a_name_never_a_figure_and_never_wraps_a_row()
    {
        AnalysisSession session = Session();
        PixelRect plot = session.View.PlotArea;
        PointAt(session, In(plot, 0.6f, 0.6f), out ChartSurface surface).Dispose();
        CrosshairSurface crosshair = surface.Crosshair!;
        float share = DataBoxLayout.MostWidth(plot);

        // A long name with two lines passes the share: its end gives way, and the box keeps to it.
        DataBoxSurface box = Build(surface, crosshair, Made("CDLABANDONEDBABYPATTERN", 2))!;
        IReadOnlyList<PlacedRun> row = box.Rows[2];
        Assert.StartsWith("CDLA", row[0].Text);
        Assert.EndsWith(PaneTitles.More, row[0].Text);
        Assert.Equal(new[] { "-0.00001", "-0.00001" }, row.Skip(1).Select(run => run.Text));
        Assert.True(box.Plate.Width <= share, $"the box is {box.Plate.Width} wide, past its share {share}");
        Assert.InRange(row[^1].Right - row[0].Left, share - (2 * DataBoxLayout.Padding) - Measure("W"), share - (2 * DataBoxLayout.Padding));

        // The prices are never cut, and where their row is wider than the share a name takes the same room.
        Assert.Equal(new[] { "O 1.5000", "H 1.5000", "L 1.5000", "C 1.5000" }, Texts(box.Rows[1]));

        // Six lines pass the share with the name at its fewest letters: the box takes the row's room, no more.
        box = Build(surface, crosshair, Made("CDLABANDONEDBABYPATTERN", 6))!;
        row = box.Rows[2];
        Assert.Equal("CDL" + PaneTitles.More, row[0].Text);
        Assert.Equal(7, row.Count);
        Assert.Equal(3, box.Rows.Count);
        Assert.Equal(MathF.Ceiling(row[^1].Right - row[0].Left + (2 * DataBoxLayout.Padding)), box.Plate.Width);
        Assert.True(box.Plate.Width > share);

        // A short name is never cut to something as wide, and a name beside the widest row keeps the room that row takes.
        box = Build(surface, crosshair, Made("MACD", 6), Made("CDLABANDONEDBABY", 2))!;
        Assert.Equal("MACD", box.Rows[2][0].Text);
        Assert.Equal("CDLABANDONEDBABY", box.Rows[3][0].Text);
    }

    [Fact]
    public void A_name_whose_cut_would_be_wider_stays_whole_and_gives_the_box_no_more_room_than_it_takes()
    {
        AnalysisSession session = Session("Rsi");
        PointAt(session, In(session.View.PlotArea, 0.6f, 0.6f), out ChartSurface surface).Dispose();

        // An "i" is half a letter and the cut's mark a letter and a half, so "ABC…" is wider than "ABCD".
        static float Letters(string text) => text.Sum(letter => letter == 'i' ? 5f : letter == PaneTitles.More[0] ? 15f : 10f);
        var prices = new[] { new TitleRun("O"), new TitleRun("H"), new TitleRun("L"), new TitleRun("C") };
        var content = new DataBoxContent(surface.Crosshair!.Bar!.Value, prices, new[] { Made("ABCD", 6), Made("iiiXiXXXXX", 6) }, Array.Empty<PaneTitle>());
        DataBoxSurface box = DataBoxLayout.Build(new DataBoxRequest(surface, surface.Crosshair, content) { LineHeight = LineHeight, Measure = Letters })!;

        Assert.Equal("ABCD", box.Rows[2][0].Text);
        Assert.Equal("iiiX" + PaneTitles.More, box.Rows[3][0].Text);
        Assert.Equal(box.Rows[2][^1].Right, box.Rows[3][^1].Right);
    }

    [Fact]
    public void A_box_wider_than_half_the_plot_takes_the_first_corner_clear_of_the_pointer_and_none_where_none_is()
    {
        // The chart of a window 800 by 600, beside the side column and under the bars.
        const int chart = 545;
        const int high = 420;
        AnalysisSession session = Session("Rsi", "MACD", "Stoch");
        Paint(session, out ChartSurface surface, null, high, chart).Dispose();
        PixelRect plot = surface.Panes[0].PlotArea;
        PointAt(session, In(plot, 0.9f, 0.9f), out surface, high, chart).Dispose();
        PixelRect topLeft = surface.DataBox!.Plate;
        Assert.Equal(DataBoxCorner.TopLeft, surface.DataBox.Corner);
        Assert.True(topLeft.Width > plot.Width / 2f, $"the box is {topLeft.Width} wide in a plot {plot.Width} wide");
        float right = plot.Right - PaneTitles.Inset - topLeft.Width;
        float bottom = plot.Bottom - PaneTitles.Inset - topLeft.Height;
        float both = MathF.Round((right + topLeft.Right) / 2f);
        Assert.True(bottom < topLeft.Bottom, $"the price plot {plot.Height} high holds a top and a bottom place apart");

        PointAt(session, new Pt(topLeft.X + 10f, topLeft.Y + 10f), out surface, high, chart).Dispose();
        Assert.Equal(DataBoxCorner.TopRight, surface.DataBox!.Corner);
        Assert.Equal(new PixelRect(right, topLeft.Y, topLeft.Width, topLeft.Height), surface.DataBox.Plate);

        PointAt(session, new Pt(both, topLeft.Y + 2f), out surface, high, chart).Dispose();
        Assert.Equal(DataBoxCorner.BottomLeft, surface.DataBox!.Corner);
        Assert.Equal(new PixelRect(topLeft.X, bottom, topLeft.Width, topLeft.Height), surface.DataBox.Plate);

        // Under every corner's place the box waits for the pointer to move, and the titles keep their names alone.
        Pt under = new(both, MathF.Round((bottom + topLeft.Bottom) / 2f));
        using SKBitmap held = PointAt(session, under, out surface, high, chart);
        Assert.Equal(DataBoxCorner.None, surface.DataBox!.Corner);
        Assert.Empty(surface.DataBox.Rows);
        Assert.All(surface.Panes, pane => Assert.All(pane.Title!.Runs, run => Assert.Null(run.Colour)));
        session.SetDataBox(false);
        using SKBitmap bare = PointAt(session, under, out _, high, chart);
        for (int y = (int)topLeft.Y; y < (int)plot.Bottom; y++)
        {
            for (int x = (int)plot.X; x < (int)plot.Right; x++)
            {
                Assert.Equal(bare.GetPixel(x, y), held.GetPixel(x, y));
            }
        }
    }

    [Fact]
    public void A_row_that_cannot_fit_the_plot_is_counted_and_the_box_is_never_clipped()
    {
        AnalysisSession session = Session();
        PointAt(session, In(session.View.PlotArea, 0.6f, 0.6f), out ChartSurface surface).Dispose();
        PixelRect plot = surface.Panes[0].PlotArea;

        DataBoxSurface box = Build(surface, surface.Crosshair!, Made("ONE", 1), Made("WIDE", 40), Made("TWO", 2))!;
        Assert.Equal(1, box.LeftOut);
        Assert.Equal(new[] { "ONE", "TWO" }, box.Rows.Skip(2).Take(2).Select(row => row[0].Text));
        Assert.Equal(new[] { "+ 1 more" }, Texts(box.Rows[^1]));
        Assert.True(box.Plate.Right <= plot.Right - PaneTitles.Inset, $"the box ends at {box.Plate.Right}, past the plot's {plot.Right}");
        Assert.All(box.Rows, row => Assert.True(row[^1].Right <= box.Plate.Right - DataBoxLayout.Padding));
    }

    [Fact]
    public void However_narrow_the_chart_the_box_lies_whole_on_the_plot_or_is_not_drawn()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        var drawn = new List<int>();
        for (int width = 640; width >= 160; width -= 40)
        {
            Paint(session, out ChartSurface surface, null, Height, width).Dispose();
            PixelRect plot = surface.Panes[0].PlotArea;
            PointAt(session, In(plot, 0.5f, 0.6f), out surface, Height, width).Dispose();
            Assert.True(surface.Crosshair?.Bar is not null, $"at {width} the pointer reads no bar");
            if (surface.DataBox is { } box)
            {
                drawn.Add(width);
                Assert.True(box.Plate.X >= plot.X && box.Plate.Right <= plot.Right, $"at {width} the box {box.Plate} passes the plot {plot}");
                Assert.All(box.Rows, row => Assert.True(row[^1].Right <= box.Plate.Right - DataBoxLayout.Padding, $"at {width} a row ends past the plate"));
            }
        }

        Assert.Contains(640, drawn);
        Assert.DoesNotContain(160, drawn);
    }

    [Fact]
    public void A_line_whose_values_swing_through_hundreds_of_either_sign_keeps_the_box_one_size_as_the_pointer_crosses_the_bars()
    {
        // Volumes go when bars are built into a period, as in the source, so the commodity channel index stands for the wide-valued lines.
        AnalysisSession session = DrawingFixture.Session(DrawingFixture.BundledBars());
        session.AddIndicator(IndicatorPicker.Create("Cci"));
        session.View.CrosshairVisible = true;
        Paint(session, out _).Dispose();
        IndicatorOutput cci = session.Panes.SelectMany(pane => pane.Indicators).Single().Outputs[0];
        PixelRect plot = session.View.PlotArea;
        var sizes = new HashSet<float>();
        var lengths = new HashSet<int>();
        for (float across = 0.02f; across < 0.98f; across += 0.01f)
        {
            PointAt(session, In(plot, across, 0.8f), out ChartSurface surface).Dispose();
            if (surface.DataBox is not { } box)
            {
                continue;
            }

            sizes.Add(box.Plate.Width);
            lengths.Add(box.Rows[2][1].Text.Length);
            Assert.Equal(Measure(cci.Widest), box.Rows[2][1].Right - box.Rows[2][1].TextX, 3);
        }

        Assert.Contains(cci.Values, value => value <= -100d);
        Assert.True(lengths.Count > 2, $"the values are written {lengths.Count} ways long");
        Assert.Single(sizes);
    }

    [Fact]
    public void A_lines_room_is_the_widest_its_values_are_written_and_is_measured_again_when_they_change()
    {
        Assert.Equal("-12345.68", ReadoutText.Widest(new[] { 5d, -12345.678d, 0.5d, 99999.99d, double.NaN }));
        Assert.Equal("-0.50000", ReadoutText.Widest(new[] { 5d, 1.25d, -0.5d, double.PositiveInfinity }));
        Assert.Equal("10.0000", ReadoutText.Widest(new[] { 9.99999d, 2d }));
        Assert.Equal("0.12345", ReadoutText.Widest(new[] { -1.5d, 0.12345d }));
        Assert.Equal(ReadoutText.Missing, ReadoutText.Widest(new[] { double.NaN }));

        var output = new IndicatorOutput("Line", "X/Line", new[] { 1d, 2d }, "#FF0000");
        Assert.Equal("2.0000", output.Widest);
        output.Values = new[] { 1d, 25000d };
        Assert.Equal("25000.00", output.Widest);
    }

    [Fact]
    public void In_a_narrow_chart_the_prices_pass_the_share_whole_and_the_box_is_as_wide_as_their_row()
    {
        const int narrow = 560;
        AnalysisSession session = Session("Rsi");
        Paint(session, out ChartSurface surface, null, Height, narrow).Dispose();
        PixelRect plot = surface.Panes[0].PlotArea;
        PointAt(session, In(plot, 0.6f, 0.6f), out surface, Height, narrow).Dispose();
        DataBoxSurface box = surface.DataBox!;
        Bar read = session.Bars[surface.Crosshair!.Bar!.Value];

        Assert.Equal(new[] { "O " + Four(read.Open), "H " + Four(read.High), "L " + Four(read.Low), "C " + Four(read.Close) }, Texts(box.Rows[1]));
        Assert.Equal("RSI", box.Rows[2][0].Text);
        Assert.True(box.Plate.Width > DataBoxLayout.MostWidth(plot), "the prices' row fits the share: the chart is not narrow enough");
        Assert.Equal(MathF.Ceiling(box.Rows[1][^1].Right - box.Rows[1][0].Left + (2 * DataBoxLayout.Padding)), box.Plate.Width);
    }

    [Fact]
    public void A_box_read_for_another_bar_than_the_crosshairs_waits_for_the_pass_that_reads_the_bar_now_under_it()
    {
        AnalysisSession session = Session("Rsi");
        PixelRect plot = session.View.PlotArea;
        PointAt(session, In(plot, 0.4f, 0.7f), out ChartSurface surface).Dispose();
        int read = surface.Crosshair!.Bar!.Value;

        // The first pass at a new bar still holds the content read for the last one.
        Paint(session, out surface, In(plot, 0.6f, 0.7f)).Dispose();
        int now = surface.Crosshair!.Bar!.Value;
        Assert.NotEqual(read, now);
        Assert.Null(surface.DataBox);

        Paint(session, out surface, In(plot, 0.6f, 0.7f)).Dispose();
        Assert.StartsWith(AxisLayout.FormatShortDateTime(session.Bars[now].Time) + " · ", surface.DataBox!.Rows[0][0].Text);
    }

    [Fact]
    public void The_data_box_is_the_workspaces_choice_every_session_takes_and_it_is_remembered_with_or_without_a_chart()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        int announced = 0;
        editor.Changed += _ => announced++;
        Assert.True(editor.DataBox);

        editor.ToggleDataBox();
        Assert.False(editor.DataBox);
        Assert.Equal(1, announced);
        Assert.False(editor.Remembered(new WorkspaceSettings()).DataBox);

        AnalysisSession pound = editor.Bind(Symbol.GBPUSD);
        Assert.False(pound.DataBox);
        editor.ToggleDataBox();
        Assert.True(pound.DataBox);
        Assert.True(editor.Remembered(new WorkspaceSettings { DataBox = false }).DataBox);

        editor.ToggleDataBox();
        Assert.False(editor.Remembered(new WorkspaceSettings()).DataBox);
    }

    [Fact]
    public void Off_every_plot_there_is_no_box_and_switched_off_the_session_reads_none()
    {
        AnalysisSession session = Session("Rsi");
        PixelRect plot = session.View.PlotArea;
        PointAt(session, In(plot, 0.6f, 0.6f), out ChartSurface surface).Dispose();
        Assert.NotNull(surface.DataBox);
        PixelRect rsi = surface.Panes[1].PlotArea;

        foreach (Pt off in new[]
        {
            new Pt(plot.X + (plot.Width * 0.6f), plot.Bottom + 6f),
            new Pt(plot.X + (plot.Width * 0.6f), rsi.Y - 2f),
            new Pt(plot.X - 6f, plot.Y + 40f),
        })
        {
            PointAt(session, off, out surface).Dispose();
            Assert.Null(surface.DataBox);
        }

        session.SetDataBox(false);
        Assert.Null(session.DataBoxContent());
    }

    // Custom changes nothing, so it has no palette of its own to check.
    public static IEnumerable<object[]> Schemes()
        => Enum.GetValues<AppearanceScheme>().Where(scheme => scheme != AppearanceScheme.Custom).Select(scheme => new object[] { scheme });

    [Theory]
    [MemberData(nameof(Schemes))]
    public void On_every_scheme_the_boxs_words_read_at_the_tags_floor_on_their_rim_whatever_shows_through(AppearanceScheme scheme)
    {
        SchemePalette palette = AppearanceSchemes.AppearanceFor(scheme).Palette;
        double contrast = ColourCode.Contrast(palette.TitleColour, palette.BackgroundFill);
        Assert.True(contrast >= 4.5, $"on {scheme} the box's words read at {contrast:0.00} to 1 on their rim");

        // Over the far end of the scale from the scheme's own plot, the plate lets it through
        // and the rim alone is the plot's colour.
        AnalysisSession session = Session("Rsi");
        session.View.SetAppearanceScheme(scheme);
        Pt pointer = In(session.View.PlotArea, 0.6f, 0.6f);
        PointAt(session, pointer, out _).Dispose();
        SessionBinding binding = session.Bind(Height);
        RenderOptions options = Options(session, binding, pointer, Height);
        ChartSurface still;
        using (var scratch = new SKBitmap(Width, Height))
        using (var drawn = new SKCanvas(scratch))
        {
            still = HeadlessChartRenderer.RenderStill(drawn, binding.Bars, options);
        }

        string behind = ColourCode.Contrast(palette.BackgroundFill, "#000000") > ColourCode.Contrast(palette.BackgroundFill, "#FFFFFF") ? "#000000" : "#FFFFFF";
        using var painted = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(painted);
        canvas.Clear(SKColor.Parse(behind));
        PixelRect box = HeadlessChartRenderer.RenderPointer(canvas, still, binding.Bars, options).DataBox!.Plate;
        string through = Over(palette.BackgroundFill, DataBoxLayout.PlateAlpha, behind);
        Assert.NotEqual(palette.BackgroundFill, through);
        Assert.True(
            Near(painted, through, box) > box.Width * box.Height / 3,
            $"on {scheme} the plate does not let through what is behind it");
        Assert.True(
            DrawingFixture.Count(painted, palette.TitleColour, box.X, box.Y, box.Right, box.Bottom) > 40,
            $"on {scheme} the box's words are not in the titles' colour");
        Assert.True(
            DrawingFixture.Count(painted, palette.BackgroundFill, box.X, box.Y, box.Right, box.Bottom) > 100,
            $"on {scheme} the box's words have no rim of the plot's colour");
    }

    [Fact]
    public void At_every_notch_of_a_zoom_by_the_wheel_the_crosshair_and_the_titles_take_one_bar_at_every_column()
    {
        AnalysisSession session = Session();
        Paint(session, out ChartSurface surface).Dispose();
        var apart = new List<string>();
        int swept = 0;
        for (int notch = 0; notch < 40; notch++)
        {
            Pt middle = In(surface.Panes[0].PlotArea, 0.5f, 0.5f);
            session.WheelView(notch < 30 ? 1f : -1f, new GestureModifiers(Control: true, Shift: false), middle);
            Paint(session, out surface).Dispose();
            IReadOnlyList<Bar> bars = session.Bind(Height).Bars;
            PixelRect plot = surface.Panes[0].PlotArea;
            for (float x = plot.X; x < plot.Right; x += 0.25f)
            {
                var pixel = new Pt(x, middle.Y);
                session.PointAt(pixel);
                int? crosshair = CrosshairLayout.Build(new CrosshairRequest(surface, bars, session.View.Pitch, pixel))?.Bar;
                swept++;
                if (crosshair != session.PointedBar)
                {
                    apart.Add($"notch {notch + 1}, x {x}: the crosshair on {crosshair?.ToString(CultureInfo.InvariantCulture) ?? "none"}, the titles on {session.PointedBar?.ToString(CultureInfo.InvariantCulture) ?? "none"}");
                }
            }
        }

        Assert.True(swept > 50000, $"only {swept} columns were swept");
        Assert.True(apart.Count == 0, $"{apart.Count} of {swept} columns: " + string.Join("; ", apart.Take(4)));
    }

    /// <summary>What a colour laid at an opacity out of 255 over another shows, each channel weighed apart.</summary>
    private static string Over(string colour, byte alpha, string backdrop)
    {
        string top = colour.TrimStart('#');
        string under = backdrop.TrimStart('#');
        string mixed = "#";
        for (int at = 0; at < 6; at += 2)
        {
            int a = Convert.ToByte(top.Substring(at, 2), 16);
            int b = Convert.ToByte(under.Substring(at, 2), 16);
            mixed += ((byte)Math.Round(((a * alpha) + (b * (255 - alpha))) / 255d)).ToString("X2");
        }

        return mixed;
    }

    [Fact]
    public void A_colour_laid_over_another_is_weighed_by_its_opacity()
    {
        Assert.Equal("#000000", Over("#000000", 255, "#FFFFFF"));
        Assert.Equal("#FFFFFF", Over("#000000", 0, "#FFFFFF"));
        Assert.Equal("#80007F", Over("#FF0000", 128, "#0000FF"));
    }
}
