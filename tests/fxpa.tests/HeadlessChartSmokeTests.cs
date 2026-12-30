using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Render;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace fxpa.tests;

/// <summary>
/// The headless chart smoke: render a slice of the bundled fixture with no
/// display attached, prove the pixels are real, prove two renders hash
/// identically, and prove the pinned golden image still matches. Run once
/// with FXPA_UPDATE_GOLDEN=1 to (re)write the golden image after an
/// intended visual change; commit tests/golden/M0-golden.png together with
/// that change.
/// </summary>
public class HeadlessChartSmokeTests
{
    private readonly ITestOutputHelper _output;

    public HeadlessChartSmokeTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Fxpa.sln")))
        {
            dir = dir.Parent!;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static SKBitmap RenderOnce()
    {
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        return HeadlessChartRenderer.Render(bars, new RenderOptions());
    }

    private static byte[] PngBytes(SKBitmap bitmap)
    {
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string Sha256(byte[] bytes)
        => Convert.ToHexString(SHA256.HashData(bytes));

    private static int DistinctColourCount(SKBitmap bitmap)
        => bitmap.Pixels.Select(p => (p.Red, p.Green, p.Blue, p.Alpha)).Distinct().Count();

    private static double NonBackgroundRatio(SKBitmap bitmap)
    {
        long total = (long)bitmap.Width * bitmap.Height;
        long background = bitmap.Pixels
            .GroupBy(p => (p.Red, p.Green, p.Blue, p.Alpha))
            .OrderByDescending(g => g.Count())
            .First().Count();
        return (total - background) / (double)total;
    }

    [Fact]
    public void Renders_non_blank_and_deterministic_with_pinned_golden()
    {
        using SKBitmap first = RenderOnce();
        using SKBitmap second = RenderOnce();

        Assert.Equal(1024, first.Width);
        Assert.Equal(640, first.Height);

        Assert.True(DistinctColourCount(first) >= 3,
            $"only {DistinctColourCount(first)} distinct colours - render is blank or degenerate");
        Assert.True(NonBackgroundRatio(first) >= 0.01,
            $"non-background pixel ratio {NonBackgroundRatio(first):P2} is below the 1% floor");

        byte[] firstPng = PngBytes(first);
        byte[] secondPng = PngBytes(second);
        Assert.Equal(Sha256(firstPng), Sha256(secondPng));

        string goldenPath = Path.Combine(RepoRoot(), "tests", "golden", "M0-golden.png");
        if (Environment.GetEnvironmentVariable("FXPA_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
            File.WriteAllBytes(goldenPath, firstPng);
            return;
        }

        Assert.True(File.Exists(goldenPath),
            "golden image missing - run once with FXPA_UPDATE_GOLDEN=1 and commit it");
        Assert.Equal(Sha256(File.ReadAllBytes(goldenPath)), Sha256(firstPng));
    }

    /// <summary>
    /// Asserts the surface's non-blank floor and its pinned image, and
    /// reports the measurement the floor was calibrated against.
    /// </summary>
    private string AssertPinnedGolden(string goldenName, SKBitmap bitmap)
    {
        int colours = DistinctColourCount(bitmap);
        double nonBackground = NonBackgroundRatio(bitmap);

        Assert.True(colours >= 3, $"only {colours} distinct colours - render is blank or degenerate");
        Assert.True(nonBackground >= 0.01,
            $"non-background pixel ratio {nonBackground:P2} is below the 1% floor");

        byte[] png = PngBytes(bitmap);
        string goldenPath = Path.Combine(RepoRoot(), "tests", "golden", goldenName);
        if (Environment.GetEnvironmentVariable("FXPA_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
            File.WriteAllBytes(goldenPath, png);
            string written = $"written {goldenName} colours={colours} nonBackground={nonBackground:P2} sha256={Sha256(png)}";
            _output.WriteLine(written);
            return written;
        }

        Assert.True(File.Exists(goldenPath),
            $"golden image missing - run once with FXPA_UPDATE_GOLDEN=1 and commit it: {goldenPath}");
        Assert.Equal(Sha256(File.ReadAllBytes(goldenPath)), Sha256(png));

        string measured = $"colours={colours} nonBackground={nonBackground:P2} sha256={Sha256(png)}";
        _output.WriteLine(measured);
        return measured;
    }

    [Fact]
    public void Renders_the_bundled_slice_with_candles_axes_grid_two_panes_and_an_overlay()
    {
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        Assert.True(bars.Count > 1099, $"the fixture holds only {bars.Count} bars");

        var slice = bars.Skip(1000).Take(100).ToList();
        double[] closes = slice.Select(b => b.Close).ToArray();
        double[][] inputs = { closes };
        double[][] outputs = { new double[closes.Length] };
        int begIdx;
        int nbElement;
        IndicatorCatalog.Compute("Ema", inputs, new object[] { 12 },
            out begIdx, out nbElement, outputs);

        // The binding rule: the catalogue's values come back compacted at
        // index zero, so they are put back on their own bars before the
        // overlay binds them. Over this slice the catalogue reports
        // begIdx = 11 and nbElement = 89, so the overlay is missing on
        // [0, 11) and carries the values on [11, 100).
        double[] ema = IndicatorBinding.Expand(outputs[0], begIdx, nbElement, closes.Length);

        var options = new RenderOptions
        {
            Width = 1024,
            Height = 640,
            FirstBar = 1000,
            BarCount = 100,
            SubPaneHeight = 200,
            Overlays = new[] { new OverlaySeries("ema", ema) },
        };

        using SKBitmap first = HeadlessChartRenderer.Render(bars, options);
        using SKBitmap second = HeadlessChartRenderer.Render(bars, options);

        string measurement = AssertPinnedGolden("M2-golden-a.png", first);
        _output.WriteLine("M2-golden-a " + measurement);

        Assert.Equal(Sha256(PngBytes(first)), Sha256(PngBytes(second)));
    }

    [Fact]
    public void Renders_the_synthetic_volume_bearing_set()
    {
        List<Bar> bars = SyntheticVolumeBars.Bars();

        var options = new RenderOptions
        {
            Width = 1024,
            Height = 640,
            FirstBar = 0,
            BarCount = SyntheticVolumeBars.Count,
        };

        using SKBitmap first = HeadlessChartRenderer.Render(bars, options);
        using SKBitmap second = HeadlessChartRenderer.Render(bars, options);

        string measurement = AssertPinnedGolden("M2-golden-b.png", first);
        _output.WriteLine("M2-golden-b " + measurement);

        Assert.Equal(Sha256(PngBytes(first)), Sha256(PngBytes(second)));
    }

    [Fact]
    public void Renders_the_bundled_slice_zoomed_to_the_interactive_state()
    {
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        Assert.True(bars.Count > 1099, $"the fixture holds only {bars.Count} bars");

        var state = new ChartViewState
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 981f, 615f),
            DisplayLimit = new RectF(0f, 0f, 800f, 100f),
        };
        state.Zoom(new Pt(400f, 0f), 2f);
        state.Pan(new Pt(-160f, 0f), applySpaceLimit: false);

        var options = new RenderOptions
        {
            Width = 1024,
            Height = 640,
            FirstBar = 1000,
            BarCount = 100,
            ViewZoom = state.ViewZoom,
            ViewPan = state.ViewPan,
        };

        using SKBitmap first = HeadlessChartRenderer.Render(bars, options);
        using SKBitmap second = HeadlessChartRenderer.Render(bars, options);

        string measurement = AssertPinnedGolden("M3-golden-zoom-a.png", first);
        _output.WriteLine("M3-golden-zoom-a " + measurement);

        Assert.Equal(Sha256(PngBytes(first)), Sha256(PngBytes(second)));
    }

    [Fact]
    public void Renders_the_workspace_with_its_price_series_and_its_indicator()
    {
        Fxpa.Core.AppConst.InitAppSettings();

        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        Assert.True(bars.Count > 1099, $"the fixture holds only {bars.Count} bars");

        // The workspace holds a session, the session holds the price
        // series and an indicator, and the indicator's series are drawn in
        // their own pane.
        var session = new Fxpa.Core.Session.AnalysisSession(Fxpa.Core.Symbol.GBPUSD);
        session.LoadBars(bars.Skip(1000).Take(100).ToList());
        session.AddIndicator(new Fxpa.Core.Indicators.CatalogueIndicator(
            Fxpa.Core.Indicators.IndicatorCatalog.Get("Ema")));

        Fxpa.Core.Session.SessionBinding binding = session.Bind(640);

        var options = new RenderOptions
        {
            Width = 1024,
            Height = 640,
            FirstBar = 0,
            BarCount = binding.Bars.Count,
            FontSize = session.View.Appearance.AxisLabelFontSize,
            Overlays = binding.Overlays,
            Panes = binding.Panes,
            Titles = session.PaneTitles(),
            SplitterHeight = Fxpa.Core.Charting.PaneSplitters.Height,
        };

        using SKBitmap first = HeadlessChartRenderer.Render(binding.Bars, options);
        using SKBitmap second = HeadlessChartRenderer.Render(binding.Bars, options);

        string measurement = AssertPinnedGolden("M4-golden-workspace.png", first);
        _output.WriteLine("M4-golden-workspace " + measurement);

        Assert.Equal(Sha256(PngBytes(first)), Sha256(PngBytes(second)));
    }

    [Fact]
    public void Renders_the_bundled_slice_with_one_drawing_of_each_kind()
    {
        // One drawing of each kind, built through the session's own rules
        // at the fit view, all in the colour a new drawing takes.
        Fxpa.Core.Session.AnalysisSession session = DrawingFixture.FittedSession();
        PixelRect plot = session.View.PlotArea;
        Pt At(float across, float down) => new(
            MathF.Round(plot.X + plot.Width * across),
            MathF.Round(plot.Y + plot.Height * down));

        DrawingFixture.Build(session, DrawingKind.Segment, At(0.05f, 0.85f), At(0.30f, 0.60f));
        DrawingFixture.Build(session, DrawingKind.Line, At(0.10f, 0.20f), At(0.40f, 0.25f));
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, At(0.50f, 0.10f));
        DrawingFixture.Build(session, DrawingKind.VerticalLine, At(0.90f, 0.50f));
        DrawingFixture.Build(session, DrawingKind.FibonacciRetracement, At(0.45f, 0.30f), At(0.80f, 0.90f));
        DrawingFixture.Text(session, At(0.15f, 0.45f), "+50 ok");
        Assert.Equal(6, session.Drawings.Count);

        using SKBitmap first = DrawingFixture.Paint(session, out ChartSurface surface);
        using SKBitmap second = DrawingFixture.Paint(session, out _);

        Assert.Equal(DrawingKinds.All, surface.Panes[0].Drawings.Select(shape => shape.Kind));
        Assert.True(
            DrawingFixture.Count(first, DrawingSet.DefaultColour, plot.X, plot.Y, plot.Right, plot.Bottom) > 2000,
            "the drawing colour is all but absent from the plot");

        string measurement = AssertPinnedGolden("M6-golden-drawings.png", first);
        _output.WriteLine("M6-golden-drawings " + measurement);

        Assert.Equal(Sha256(PngBytes(first)), Sha256(PngBytes(second)));
    }
}
