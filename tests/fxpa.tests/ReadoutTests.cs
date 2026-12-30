using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// What the workspace reads out to the trader, as rules of the core: the
/// panes' titles and the bar they read, names put into words, the
/// indicator picker's rows and its search, and the editing surface's
/// removals. The painter's part is the titles and the plates behind a
/// drawing's text.
/// </summary>
public class ReadoutTests
{
    private static AnalysisSession Session(int bars = 120)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(bars));
        DrawingFixture.Paint(session, out _).Dispose();
        return session;
    }

    private static string Price(double value)
        => value.ToString(AppConst.MessageFormatFor(Symbol.GBPUSD), CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("HorizontalLine", "Horizontal line")]
    [InlineData("FibonacciRetracement", "Fibonacci retracement")]
    [InlineData("Segment", "Segment")]
    [InlineData("MACDHistory", "MACD history")]
    [InlineData("MACDSignal", "MACD signal")]
    [InlineData("STOSlowK", "STO slow K")]
    [InlineData("MAType", "MA type")]
    [InlineData("outReal", "Real")]
    [InlineData("outRealUpperBand", "Real upper band")]
    [InlineData("DarkNatural", "Dark natural")]
    [InlineData("LightNaturalFlat", "Light natural flat")]
    [InlineData("Signal period", "Signal period")]
    [InlineData("", "")]
    public void A_code_name_is_read_out_as_words(string name, string words)
    {
        Assert.Equal(words, ReadoutText.Words(name));
    }

    [Theory]
    [InlineData(35.0844, "35.08")]
    [InlineData(-125.409, "-125.41")]
    [InlineData(10d, "10.00")]
    [InlineData(1.53742, "1.5374")]
    [InlineData(-1.5d, "-1.5000")]
    [InlineData(0.000456, "0.00046")]
    [InlineData(-0.00022, "-0.00022")]
    [InlineData(0d, "0.00000")]
    [InlineData(double.NaN, "–")]
    [InlineData(double.PositiveInfinity, "–")]
    public void A_value_is_read_out_to_the_decimals_its_size_needs(double value, string text)
    {
        Assert.Equal(text, ReadoutText.Value(value));
    }

    [Fact]
    public void Every_period_has_the_short_label_a_trader_calls_it_by()
    {
        Assert.Equal(
            new[] { "M1", "M3", "M5", "M15", "M30", "H1", "H2", "D1" },
            WorkspaceEditor.Periods.Select(Intervals.Label));
    }

    [Fact]
    public void A_failure_reads_as_one_sentence_what_failed_then_why()
    {
        var failure = new WorkspaceFailure("failed data load", "the history file for USDJPY is missing");

        Assert.Equal("Failed data load: the history file for USDJPY is missing", failure.Sentence);
    }

    [Fact]
    public void The_diagnostics_are_listed_line_by_line_and_as_one_line()
    {
        AnalysisSession session = Session();
        session.AddIndicator(IndicatorPicker.Create("Rsi"));
        session.RecordFailure("failed data load", "no file");

        WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(session).Publish();

        Assert.Equal(120, snapshot.Bars);
        Assert.Equal(
            new[]
            {
                "session: GBPUSD · MIN1",
                "bars: 120",
                "indicators: Relative Strength Index",
                "scheme: " + session.View.Scheme,
                "last failure: failed data load: no file",
                "tool: none",
                "drawings: 0 (0 selected)",
                "replay: off",
                "orders: none",
                "last order act: none",
            },
            snapshot.Describe().Select(line => line.Key + ": " + line.Value));
        Assert.Equal(
            string.Join(" · ", snapshot.Describe().Select(line => line.Key + ": " + line.Value)),
            snapshot.DescribeOnOneLine());
    }

    [Fact]
    public void The_pickers_rows_read_the_full_name_and_the_short_one()
    {
        Assert.Equal("Relative Strength Index (RSI)", IndicatorPicker.LabelFor("Rsi"));
        Assert.Equal("Bollinger Bands (BBANDS)", IndicatorPicker.LabelFor("Bbands"));
        Assert.Equal("Moving Average (MA)", IndicatorPicker.LabelFor("MovingAverage"));

        // The source's own five are told from the catalogue's of the same
        // name.
        foreach (string name in EnhancedIndicators.Names)
        {
            Assert.Equal("FXPA " + name, IndicatorPicker.ShortNameFor(name));
            Assert.EndsWith("(FXPA " + name + ")", IndicatorPicker.LabelFor(name));
        }

        // No two rows read the same.
        var labels = IndicatorPicker.Names.Select(IndicatorPicker.LabelFor).ToList();
        Assert.Equal(labels.Count, labels.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void A_search_keeps_the_rows_that_hold_every_word_whatever_the_case_in_the_rows_own_order()
    {
        IReadOnlyList<string> all = IndicatorPicker.Search(null);
        Assert.Equal(IndicatorPicker.Names.Count, all.Count);
        Assert.Equal(all, IndicatorPicker.Search("   "));
        Assert.Equal(
            all.Select(IndicatorPicker.LabelFor).OrderBy(label => label, StringComparer.OrdinalIgnoreCase),
            all.Select(IndicatorPicker.LabelFor));

        // By the short name, by a word of the full one, by both.
        Assert.Contains("Rsi", IndicatorPicker.Search("rsi"));
        Assert.Contains("Rsi", IndicatorPicker.Search("RELATIVE"));
        Assert.Equal(new[] { "Rsi" }, IndicatorPicker.Search("relative strength index (rsi)"));
        Assert.All(IndicatorPicker.Search("moving average"), name =>
        {
            string label = IndicatorPicker.LabelFor(name);
            Assert.Contains("moving", label, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("average", label, StringComparison.OrdinalIgnoreCase);
        });
        Assert.True(IndicatorPicker.Search("moving average").Count > 3);

        // The words in any order; a word no row holds leaves none.
        Assert.Equal(IndicatorPicker.Search("average moving"), IndicatorPicker.Search("moving average"));
        Assert.Empty(IndicatorPicker.Search("moving zebra"));
    }

    [Fact]
    public void An_indicators_title_is_its_short_name_and_its_settings()
    {
        AnalysisSession session = Session();
        SessionIndicator rsi = session.AddIndicator(IndicatorPicker.Create("Rsi"));
        SessionIndicator macd = session.AddIndicator(IndicatorPicker.Create("MACD"));

        Assert.Equal("RSI (14)", rsi.Title);
        Assert.Equal("FXPA MACD (12, 26, 9)", macd.Title);
    }

    [Fact]
    public void A_title_says_what_each_of_its_runs_gives_up_where_its_pane_has_no_room()
    {
        AnalysisSession session = Session();
        SessionIndicator rsi = session.AddIndicator(IndicatorPicker.Create("Rsi"));
        SessionIndicator macd = session.AddIndicator(IndicatorPicker.Create("MACD"));
        SessionIndicator volume = session.AddIndicator(IndicatorPicker.Create("Obv"));

        Assert.Equal("RSI (…)", rsi.BriefTitle);
        Assert.Equal("FXPA MACD (…)", macd.BriefTitle);

        // No settings, so none to hold back.
        Assert.DoesNotContain("(", volume.Title);
        Assert.Null(volume.BriefTitle);

        IReadOnlyList<PaneTitle> titles = session.PaneTitles();
        Assert.All(titles[0].Runs, run => Assert.Null(run.Brief));

        // One line: its value has no name to lose.
        Assert.Equal(new[] { "RSI (…)", null }, titles[1].Runs.Select(run => run.Brief));

        // Several: each value can stand beside its colour mark without its line's name.
        Assert.Equal("FXPA MACD (…)", titles[2].Runs[0].Brief);
        for (int i = 0; i < macd.Outputs.Count; i++)
        {
            TitleRun run = titles[2].Runs[i + 1];
            Assert.Equal(ReadoutText.Value(macd.Outputs[i].Values[^1]), run.Brief);
            Assert.Equal(ReadoutText.Words(macd.Outputs[i].Name) + " " + run.Brief, run.Text);
        }

        Assert.All(titles[3].Runs, run => Assert.Null(run.Brief));
    }

    [Fact]
    public void The_bar_read_out_is_the_one_whose_column_the_pointer_is_in_and_the_newest_with_no_pointer()
    {
        AnalysisSession session = Session();
        PixelRect plot = session.View.PlotArea;
        Assert.Null(session.PointedBar);
        Assert.Equal(119, session.ReadoutBar);

        // Any height in the plot's columns reads the column's bar: the
        // price under the pointer does not count.
        var middle = new Pt(plot.X + plot.Width / 2f, plot.Y + 5f);
        Assert.True(session.PointAt(middle));
        int pointed = session.PointedBar!.Value;
        float across = session.View.DrawingPointAt(new Pt(middle.X, plot.Y)).X;
        Assert.Equal((int)MathF.Floor(across / session.View.Pitch), pointed);
        Assert.Equal(pointed, session.ReadoutBar);

        // The same bar again is no change, so nothing is repainted.
        Assert.False(session.PointAt(new Pt(middle.X, plot.Bottom - 5f)));

        // Off the plot's columns, and with no pointer at all, the newest.
        Assert.True(session.PointAt(new Pt(plot.X - 10f, plot.Y + 5f)));
        Assert.Null(session.PointedBar);
        session.PointAt(middle);
        Assert.True(session.PointAt(null));
        Assert.Equal(119, session.ReadoutBar);
    }

    [Fact]
    public void The_price_panes_title_reads_the_symbol_the_period_and_the_bars_four_prices()
    {
        AnalysisSession session = Session();
        Bar newest = session.Bars[^1];

        PaneTitle price = session.PaneTitles()[0];

        Assert.Null(price.PaneKey);
        Assert.False(price.Closable);
        Assert.Equal(
            new[]
            {
                "GBPUSD · M1",
                AxisLayout.FormatShortDateTime(newest.Time),
                "O " + Price(newest.Open),
                "H " + Price(newest.High),
                "L " + Price(newest.Low),
                "C " + Price(newest.Close),
            },
            price.Runs.Select(run => run.Text));
        Assert.All(price.Runs, run => Assert.Null(run.Colour));

        PixelRect plot = session.View.PlotArea;
        session.PointAt(new Pt(plot.X + plot.Width / 4f, plot.Y));
        Bar pointed = session.Bars[session.PointedBar!.Value];
        Assert.NotEqual(newest.Time, pointed.Time);
        Assert.Equal("C " + Price(pointed.Close), session.PaneTitles()[0].Runs[^1].Text);
    }

    [Fact]
    public void A_session_with_no_bars_titles_its_price_pane_with_the_symbol_alone()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.USDJPY);

        Assert.Null(session.ReadoutBar);
        Assert.False(session.PointAt(new Pt(100f, 100f)));
        PaneTitle price = Assert.Single(session.PaneTitles());
        Assert.Equal("USDJPY · M1", price.Text);
    }

    [Fact]
    public void An_indicator_panes_title_reads_each_of_its_lines_at_the_bar_in_the_lines_colour()
    {
        AnalysisSession session = Session();
        SessionIndicator rsi = session.AddIndicator(IndicatorPicker.Create("Rsi"));
        SessionIndicator macd = session.AddIndicator(IndicatorPicker.Create("MACD"));

        IReadOnlyList<PaneTitle> titles = session.PaneTitles();

        Assert.Equal(3, titles.Count);
        Assert.Equal(session.Panes.Select(pane => pane.Key), titles.Skip(1).Select(title => title.PaneKey));
        Assert.All(titles.Skip(1), title => Assert.True(title.Closable));

        // One line: its value alone, after the title.
        PaneTitle one = titles[1];
        Assert.Equal(new[] { "RSI (14)", ReadoutText.Value(rsi.Outputs[0].Values[^1]) }, one.Runs.Select(run => run.Text));
        Assert.Null(one.Runs[0].Colour);
        Assert.Equal(rsi.Outputs[0].Colour, one.Runs[1].Colour);

        // Several: each value named by its line.
        PaneTitle several = titles[2];
        Assert.Equal("FXPA MACD (12, 26, 9)", several.Runs[0].Text);
        Assert.Equal(macd.Outputs.Count + 1, several.Runs.Count);
        for (int i = 0; i < macd.Outputs.Count; i++)
        {
            IndicatorOutput output = macd.Outputs[i];
            Assert.Equal(
                ReadoutText.Words(output.Name) + " " + ReadoutText.Value(output.Values[^1]),
                several.Runs[i + 1].Text);
            Assert.Equal(output.Colour, several.Runs[i + 1].Colour);
        }

        // A bar the indicator has no value for yet reads as missing.
        PixelRect plot = session.View.PlotArea;
        session.PointAt(new Pt(plot.X + 1f, plot.Y));
        Assert.Equal(0, session.PointedBar);
        Assert.Equal(ReadoutText.Missing, session.PaneTitles()[1].Runs[1].Text);
    }

    [Fact]
    public void A_panes_close_mark_is_in_its_plots_top_right_corner_and_only_an_indicator_pane_has_one()
    {
        AnalysisSession session = Session();
        session.AddIndicator(IndicatorPicker.Create("Rsi"));
        using SKBitmap bitmap = Titled(session, out ChartSurface surface);

        PaneSurface price = surface.Panes[0];
        PaneSurface pane = surface.Panes[1];
        Assert.NotNull(price.Title);
        Assert.Null(price.CloseBox);
        PixelRect box = pane.CloseBox!.Value;
        Assert.Equal(PaneTitles.CloseBox(pane.PlotArea), box);
        Assert.Equal(pane.PlotArea.Right - PaneTitles.Inset, box.Right);
        Assert.Equal(PaneTitles.CloseSize, box.Width);
        Assert.Equal(PaneTitles.CloseSize, box.Height);
        Assert.True(box.Y >= pane.PlotArea.Y && box.Bottom <= pane.PlotArea.Bottom);

        // A point is on the mark inside its box and nowhere else.
        string key = session.Panes[0].Key;
        Assert.Equal(key, PaneTitles.CloseAt(surface, new Pt(box.X, box.Y)));
        Assert.Equal(key, PaneTitles.CloseAt(surface, new Pt(box.Right - 0.5f, box.Bottom - 0.5f)));
        Assert.Null(PaneTitles.CloseAt(surface, new Pt(box.X - 1f, box.Y)));
        Assert.Null(PaneTitles.CloseAt(surface, new Pt(box.Right, box.Y)));
        Assert.Null(PaneTitles.CloseAt(surface, new Pt(box.X, box.Bottom)));
        Assert.Null(PaneTitles.CloseAt(surface, new Pt(price.PlotArea.Right - 6f, price.PlotArea.Y + 6f)));
        Assert.Null(PaneTitles.CloseAt(null, new Pt(box.X, box.Y)));
    }

    [Fact]
    public void The_titles_are_painted_inside_their_plots_top_rows_in_the_schemes_title_colour_and_nowhere_else()
    {
        AnalysisSession session = Session();
        session.AddIndicator(IndicatorPicker.Create("Rsi"));
        using SKBitmap bare = DrawingFixture.Paint(session, out _);
        using SKBitmap titled = Titled(session, out ChartSurface surface);
        string titleColour = session.View.Appearance.Palette.TitleColour;

        var rows = new List<(float Top, float Bottom)>();
        foreach (PaneSurface pane in surface.Panes)
        {
            PixelRect plot = pane.PlotArea;
            float band = plot.Y + PaneTitles.Inset + PaneTitles.FontSize + 8f;
            rows.Add((plot.Y, band));

            // The glyphs' edges are blended, so the words are counted by
            // what they changed; their cores are the title colour itself.
            int changed = 0;
            for (int y = (int)plot.Y; y < (int)band; y++)
            {
                for (int x = (int)plot.X; x < (int)plot.X + 200; x++)
                {
                    changed += bare.GetPixel(x, y) == titled.GetPixel(x, y) ? 0 : 1;
                }
            }

            int inColour = DrawingFixture.Count(titled, titleColour, plot.X, plot.Y, plot.X + 200f, band);
            Assert.True(changed > 150, $"a pane's title changed {changed} pixels of its plot's top left");
            Assert.True(inColour > 0, "none of a pane's title is in the scheme's title colour");
        }

        // The mark, in the same colour, in its box.
        PixelRect box = surface.Panes[1].CloseBox!.Value;
        Assert.True(DrawingFixture.Count(titled, titleColour, box.X, box.Y, box.Right, box.Bottom) > 0);

        // The RSI's value is keyed by a dash of its line's colour.
        PixelRect indicator = surface.Panes[1].PlotArea;
        Assert.True(
            DrawingFixture.Count(
                titled, session.Indicators[0].Outputs[0].Colour, indicator.X, indicator.Y, indicator.X + 200f, rows[1].Bottom)
            >= (int)(PaneTitles.KeyWidth * 2),
            "the value's key is not painted in the line's colour");

        // Outside the two title rows the two pictures are the same.
        for (int y = 0; y < titled.Height; y++)
        {
            if (rows.Any(row => y >= row.Top && y < row.Bottom))
            {
                continue;
            }

            for (int x = 0; x < titled.Width; x++)
            {
                Assert.True(bare.GetPixel(x, y) == titled.GetPixel(x, y), $"the titles changed the pixel at {x}, {y}");
            }
        }
    }

    [Fact]
    public void A_drawings_text_is_thirteen_pixels_on_a_dark_plate_that_stands_clear_of_its_glyphs()
    {
        Assert.Equal(13f, DrawingText.FontSize);

        AnalysisSession session = DrawingFixture.FittedSession();
        PixelRect plot = session.View.PlotArea;
        var anchor = new Pt(MathF.Round(plot.X + plot.Width * 0.3f), MathF.Round(plot.Y + plot.Height * 0.1f));
        using SKBitmap bare = DrawingFixture.Paint(session, out _);
        DrawingFixture.Text(session, anchor, "Breakout");
        using SKBitmap noted = DrawingFixture.Paint(session, out ChartSurface surface);

        PixelRect box = Assert.Single(surface.Panes[0].Drawings).Labels[0].Box;
        Assert.InRange(box.Height, 13f, 20f);
        float margin = HeadlessChartRenderer.TextPlateMargin;

        // The plate darkens the chart a step outside the glyphs' box on
        // every side, and nothing beyond it.
        SKColor Under(float x, float y) => noted.GetPixel((int)x, (int)y);
        SKColor Before(float x, float y) => bare.GetPixel((int)x, (int)y);
        float middleY = box.Y + box.Height / 2f;
        float left = box.X - margin + 1f;
        Assert.True(Brightness(Under(left, middleY)) <= Brightness(Before(left, middleY)));
        Assert.NotEqual(Before(left, middleY), Under(left, middleY));
        Assert.Equal(Before(box.X - margin - 2f, middleY), Under(box.X - margin - 2f, middleY));
        Assert.Equal(Before(box.Right + margin + 2f, middleY), Under(box.Right + margin + 2f, middleY));
        Assert.Equal(Before(box.X + 4f, box.Y - margin - 2f), Under(box.X + 4f, box.Y - margin - 2f));
        Assert.Equal(Before(box.X + 4f, box.Bottom + margin + 2f), Under(box.X + 4f, box.Bottom + margin + 2f));

        // The words are on it, in the drawing's colour.
        Assert.True(DrawingFixture.Count(noted, DrawingSet.DefaultColour, box.X, box.Y, box.Right, box.Bottom) > 30);
    }

    [Fact]
    public void Removing_an_indicator_by_its_row_keeps_the_selection_on_the_indicator_it_was_on()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(120));
        editor.Add(IndicatorPicker.Create("Rsi"));
        editor.Add(IndicatorPicker.Create("Adx"));
        editor.Add(IndicatorPicker.Create("Sma"));
        editor.Select(1);
        int changes = 0;
        editor.Changed += _ => changes++;

        // One before the selected: the selection follows its indicator.
        Assert.True(editor.RemoveAt(0));
        Assert.Equal(new[] { "ADX (14)", "SMA (14)" }, editor.IndicatorTitles);
        Assert.Equal(0, editor.SelectedIndex);
        Assert.Equal("Average Directional Movement Index", editor.PropertiesSubject);
        Assert.Equal(1, changes);

        // One after it: the selection stays.
        Assert.True(editor.RemoveAt(1));
        Assert.Equal(0, editor.SelectedIndex);

        // The selected one itself: nothing is selected.
        Assert.True(editor.RemoveAt(0));
        Assert.Equal(-1, editor.SelectedIndex);
        Assert.Equal(string.Empty, editor.PropertiesSubject);
        Assert.Empty(session.Indicators);

        // A row that is not there removes nothing and announces nothing.
        changes = 0;
        Assert.False(editor.RemoveAt(0));
        Assert.False(editor.RemoveAt(-1));
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Closing_a_pane_removes_the_indicator_drawn_in_it_and_no_other()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(120));
        editor.Add(IndicatorPicker.Create("Rsi"));
        editor.Add(IndicatorPicker.Create("Adx"));
        string first = session.Panes[0].Key;
        string second = session.Panes[1].Key;

        Assert.True(editor.ClosePane(first));

        Assert.Equal(new[] { "ADX (14)" }, editor.IndicatorTitles);
        Assert.Equal(new[] { second }, session.Panes.Select(pane => pane.Key));
        Assert.False(editor.ClosePane(first));
        Assert.False(editor.ClosePane("no such pane"));
        Assert.Single(session.Indicators);
    }

    [Fact]
    public void The_property_surface_names_its_subject_and_labels_its_rows_in_words()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(120));
        DrawingFixture.Paint(session, out _).Dispose();
        Assert.Equal(string.Empty, editor.PropertiesSubject);

        // One line: its colour is "Colour".
        editor.Add(IndicatorPicker.Create("Rsi"));
        Assert.Equal("Relative Strength Index", editor.PropertiesSubject);
        Assert.Equal("Colour", editor.PropertyLabel(editor.Properties.Count - 1));

        // Several lines: each colour is named by its line.
        editor.Add(IndicatorPicker.Create("MACD"));
        var labels = Enumerable.Range(0, editor.Properties.Count).Select(editor.PropertyLabel).ToList();
        Assert.Contains("MACD colour", labels);
        Assert.Contains("MACD history colour", labels);
        Assert.Contains("MACD signal colour", labels);
        Assert.Equal(string.Empty, editor.PropertyLabel(-1));
        Assert.Equal(string.Empty, editor.PropertyLabel(labels.Count));

        // A selected drawing is named by its kind, in words; two by
        // their number.
        PixelRect plot = session.View.PlotArea;
        Drawing level = DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(plot.X + 50f, plot.Y + 50f));
        DrawingFixture.Click(session, new Pt(plot.X + 200f, plot.Y + 50f));
        Assert.True(level.Selected);
        Assert.Equal("Horizontal line", editor.PropertiesSubject);
        Assert.Equal("Kind", editor.PropertyLabel(0));
        Assert.Equal("Horizontal line", editor.PropertyText(0));
        Assert.Equal("Colour", editor.PropertyLabel(1));

        DrawingFixture.Build(session, DrawingKind.HorizontalLine, new Pt(plot.X + 50f, plot.Y + 120f));
        DrawingFixture.Click(session, new Pt(plot.X + 200f, plot.Y + 120f), keepSelection: true);
        Assert.Equal("2 drawings selected", editor.PropertiesSubject);

        // Delete selected removes them, and says whether there were any.
        Assert.True(editor.DeleteSelectedDrawings());
        Assert.Equal(0, session.Drawings.Count);
        Assert.False(editor.DeleteSelectedDrawings());
        Assert.Equal("Moving Average Convergence/Divergence", editor.PropertiesSubject);
    }

    private static int Brightness(SKColor colour) => colour.Red + colour.Green + colour.Blue;

    /// <summary>The session painted as the chart control paints it: with its panes' titles.</summary>
    private static SKBitmap Titled(AnalysisSession session, out ChartSurface surface)
    {
        const int Width = 1024;
        const int Height = 640;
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
            Drawings = session.Drawings.Placements(),
            Titles = session.PaneTitles(),
        };

        var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        surface = HeadlessChartRenderer.Render(canvas, binding.Bars, options);
        return bitmap;
    }
}
