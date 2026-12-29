using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The bar above each indicator's pane, as rules of the core and of the
/// painter: where it lies, what a press on it reaches, how a drag on it
/// shares the height out, and what is painted.
/// </summary>
public class PaneSplitterTests
{
    private const int Width = 1024;
    private const int Host = 640;

    private static AnalysisSession Session(params string[] indicators)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(120));
        foreach (string indicator in indicators)
        {
            session.AddIndicator(IndicatorPicker.Create(indicator));
        }

        return session;
    }

    private static int[] Heights(AnalysisSession session, int host = Host)
        => session.PaneLayouts(host).Select(layout => layout.Height).ToArray();

    private static SKBitmap Painted(AnalysisSession session, int splitter, out ChartSurface surface)
    {
        ChartViewState view = session.View;
        SessionBinding binding = session.Bind(Host);
        var options = new RenderOptions
        {
            Width = Width,
            Height = Host,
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
            Titles = session.PaneTitles(),
            SplitterHeight = splitter,
        };

        var bitmap = new SKBitmap(Width, Host);
        using var canvas = new SKCanvas(bitmap);
        surface = HeadlessChartRenderer.Render(canvas, binding.Bars, options);
        return bitmap;
    }

    [Fact]
    public void Each_indicator_pane_has_a_bar_across_its_top_and_the_price_pane_has_none()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        using SKBitmap image = Painted(session, PaneSplitters.Height, out ChartSurface surface);
        int[] heights = Heights(session);

        Assert.Null(surface.Panes[0].Splitter);
        Assert.Null(surface.Panes[0].Key);

        int top = Host - heights.Sum();
        for (int i = 0; i < heights.Length; i++)
        {
            PaneSurface pane = surface.Panes[i + 1];
            Assert.Equal(session.Panes[i].Key, pane.Key);
            Assert.Equal(new PixelRect(0, top, Width, PaneSplitters.Height), pane.Splitter);

            // The bar is the pane's own top rows: the plot begins under
            // it, and the pane over it ends where the bar begins.
            Assert.True(pane.PlotArea.Y >= top + PaneSplitters.Height);
            Assert.True(surface.Panes[i].PlotArea.Bottom <= top);
            top += heights[i];
        }

        // The price pane keeps every row it had without the bars.
        using SKBitmap bare = Painted(session, 0, out ChartSurface without);
        Assert.Equal(without.Panes[0].PlotArea, surface.Panes[0].PlotArea);
        Assert.All(without.Panes, pane => Assert.Null(pane.Splitter));
        Assert.Equal(
            without.Panes[1].PlotArea.Height - PaneSplitters.Height,
            surface.Panes[1].PlotArea.Height);
    }

    [Fact]
    public void A_bar_is_painted_in_the_frames_grey_edge_to_edge_and_changes_no_pixel_outside_its_pane()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        using SKBitmap image = Painted(session, PaneSplitters.Height, out ChartSurface surface);
        using SKBitmap bare = Painted(session, 0, out _);
        SKColor fill = SKColor.Parse(PaneSplitters.Fill);
        SKColor edge = SKColor.Parse(PaneSplitters.Edge);

        foreach (PaneSurface pane in surface.Panes.Skip(1))
        {
            PixelRect bar = pane.Splitter!.Value;
            foreach (int x in new[] { 0, Width / 2, Width - 1 })
            {
                Assert.Equal(edge, image.GetPixel(x, (int)bar.Y));
                Assert.Equal(fill, image.GetPixel(x, (int)bar.Y + 1));
                Assert.Equal(fill, image.GetPixel(x, (int)bar.Y + 2));
                Assert.Equal(edge, image.GetPixel(x, (int)bar.Bottom - 1));
            }
        }

        // Above the first bar the picture is the one painted without bars.
        int first = (int)surface.Panes[1].Splitter!.Value.Y;
        for (int y = 0; y < first; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                Assert.True(bare.GetPixel(x, y) == image.GetPixel(x, y), $"the pixel at {x},{y} moved");
            }
        }
    }

    [Fact]
    public void A_press_reaches_a_bar_on_it_and_two_rows_either_side_and_nowhere_else()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        Painted(session, PaneSplitters.Height, out ChartSurface surface).Dispose();
        PaneSurface lower = surface.Panes[2];
        PixelRect bar = lower.Splitter!.Value;

        Assert.Equal(lower.Key, PaneSplitters.At(surface, new Pt(300, bar.Y)));
        Assert.Equal(lower.Key, PaneSplitters.At(surface, new Pt(0, bar.Bottom - 1)));
        Assert.Equal(lower.Key, PaneSplitters.At(surface, new Pt(Width - 1, bar.Y - PaneSplitters.Slop)));
        Assert.Equal(lower.Key, PaneSplitters.At(surface, new Pt(300, bar.Bottom + PaneSplitters.Slop - 1)));
        Assert.Null(PaneSplitters.At(surface, new Pt(300, bar.Y - PaneSplitters.Slop - 1)));
        Assert.Null(PaneSplitters.At(surface, new Pt(300, bar.Bottom + PaneSplitters.Slop)));
        Assert.Null(PaneSplitters.At(surface, new Pt(300, 100)));
        Assert.Null(PaneSplitters.At(null, new Pt(300, bar.Y)));

        // A chart painted without bars has none to press.
        Painted(session, 0, out ChartSurface bare).Dispose();
        Assert.Null(PaneSplitters.At(bare, new Pt(300, bar.Y)));
    }

    [Fact]
    public void A_drag_on_the_first_bar_trades_height_between_the_price_pane_and_the_first_pane_only()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        int[] before = Heights(session);
        Assert.Equal(new[] { 160, 160 }, before);
        int top = Host - before.Sum();

        Assert.True(session.MoveSplitter(session.Panes[0].Key, top - 50, Host));
        Assert.Equal(new[] { 210, 160 }, Heights(session));

        Assert.True(session.MoveSplitter(session.Panes[0].Key, top - 50 + 120, Host));
        Assert.Equal(new[] { 90, 160 }, Heights(session));

        // A bar asked to stay where it is moves nothing.
        Assert.False(session.MoveSplitter(session.Panes[0].Key, top - 50 + 120, Host));
        Assert.False(session.MoveSplitter("no such pane", 100, Host));
    }

    [Fact]
    public void A_drag_on_a_lower_bar_trades_height_between_the_two_panes_it_parts_and_leaves_the_price_pane_alone()
    {
        AnalysisSession session = Session("Rsi", "MACD", "Cci");
        int[] before = Heights(session);
        int price = Host - before.Sum();
        int second = Host - before[1] - before[2];

        Assert.True(session.MoveSplitter(session.Panes[1].Key, second - 30, Host));

        int[] after = Heights(session);
        Assert.Equal(before[0] - 30, after[0]);
        Assert.Equal(before[1] + 30, after[1]);
        Assert.Equal(before[2], after[2]);
        Assert.Equal(price, Host - after.Sum());
    }

    [Fact]
    public void A_drag_stops_at_the_least_height_of_the_pane_it_shrinks()
    {
        AnalysisSession session = Session("Rsi", "MACD");

        // Up as far as it will go: the price pane keeps its least.
        session.MoveSplitter(session.Panes[0].Key, -1000, Host);
        int[] up = Heights(session);
        Assert.Equal(PaneSplitters.LeastPricePane, Host - up.Sum());

        // Down as far as it will go: the pane under the bar keeps its.
        session.MoveSplitter(session.Panes[0].Key, 5000, Host);
        int[] down = Heights(session);
        Assert.Equal(PaneSplitters.LeastPane, down[0]);
        Assert.Equal(up[1], down[1]);

        // The lower bar up: the pane over it keeps its least and gives
        // no more.
        Assert.False(session.MoveSplitter(session.Panes[1].Key, -1000, Host));
        session.MoveSplitter(session.Panes[1].Key, 5000, Host);
        Assert.Equal(PaneSplitters.LeastPane, Heights(session)[1]);
    }

    [Fact]
    public void Dragged_panes_keep_their_share_of_a_host_that_changes_height_and_a_reset_hands_the_quarters_back()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        int top = Host - Heights(session).Sum();
        session.MoveSplitter(session.Panes[0].Key, top - 64, Host);
        Assert.Equal(new[] { 224, 160 }, Heights(session));

        Assert.Equal(new[] { 448, 320 }, Heights(session, Host * 2));
        Assert.Equal(new[] { 112, 80 }, Heights(session, Host / 2));

        Assert.True(session.ResetPaneHeights());
        Assert.Equal(new[] { 160, 160 }, Heights(session));
        Assert.False(session.ResetPaneHeights());
    }

    [Fact]
    public void A_pane_added_after_a_drag_takes_its_own_share_and_the_price_pane_keeps_its_least()
    {
        AnalysisSession session = Session("Rsi", "MACD");
        session.MoveSplitter(session.Panes[0].Key, -1000, Host);
        Assert.Equal(PaneSplitters.LeastPricePane, Host - Heights(session).Sum());

        session.AddIndicator(IndicatorPicker.Create("Cci"));

        int[] heights = Heights(session);
        Assert.Equal(3, heights.Length);
        Assert.All(heights, height => Assert.True(height > 0));
        Assert.True(Host - heights.Sum() >= PaneSplitters.LeastPricePane, "the price pane is left less than its least");

        // The pane that was dragged large is still the largest.
        Assert.Equal(heights.Max(), heights[0]);
    }

    [Fact]
    public void Panes_nobody_dragged_are_laid_out_as_they_always_were()
    {
        AnalysisSession session = Session("Rsi", "MACD", "Cci", "Adx");

        Assert.Equal(new[] { 80, 80, 80, 80 }, Heights(session));
        Assert.All(session.Panes, pane => Assert.Null(pane.Share));
    }
}
