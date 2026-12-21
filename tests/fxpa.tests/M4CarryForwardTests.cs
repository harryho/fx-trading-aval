using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The contracts the previous milestone handed over, kept as facts rather
/// than as prose: the two-schemes comparison at the sizes the image
/// goldens are pinned at, and the readout's short date-time built from the
/// source's own algorithm rather than from a literal.
/// </summary>
public class M4CarryForwardTests
{
    private static List<Bar> BundledSlice()
    {
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        return bars.Skip(1000).Take(100).ToList();
    }

    private static byte[] Render(List<Bar> bars, SchemePalette palette)
    {
        var options = new RenderOptions
        {
            Width = 1024,
            Height = 640,
            FirstBar = 0,
            BarCount = bars.Count,
            Palette = palette,
        };

        using SKBitmap bitmap = HeadlessChartRenderer.Render(bars, options);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string Sha256(byte[] bytes)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));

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

    private static byte[] GoldenBytes(string name)
        => File.ReadAllBytes(Path.Combine(RepoRoot(), "tests", "golden", name));

    private static byte[] RenderBytes(IReadOnlyList<Bar> bars, RenderOptions options)
    {
        using SKBitmap bitmap = HeadlessChartRenderer.Render(bars, options);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void Two_schemes_differ_at_the_golden_sizes()
    {
        // The golden sizes are the sizes the image goldens are pinned at, so
        // the evidence is comparable with the re-pins' recorded hashes.
        List<Bar> bars = BundledSlice();

        byte[] darkNatural = Render(bars, AppearanceSchemes.AppearanceFor(AppearanceScheme.DarkNatural).Palette);
        byte[] light = Render(bars, AppearanceSchemes.AppearanceFor(AppearanceScheme.Light).Palette);

        Assert.NotEqual(Sha256(darkNatural), Sha256(light));
    }

    [Fact]
    public void The_readout_date_time_is_built_from_the_source_algorithm()
    {
        // The source's algorithm pads the day, the hour and the minute to two
        // digits and leaves the month unpadded.
        Assert.Equal("09/3/2026 09:05",
            AxisLayout.FormatShortDateTime(new DateTime(2026, 3, 9, 9, 5, 0)));
        Assert.Equal("27/12/2010 14:47",
            AxisLayout.FormatShortDateTime(new DateTime(2010, 12, 27, 14, 47, 0)));
        Assert.Equal("01/1/2020 00:00",
            AxisLayout.FormatShortDateTime(new DateTime(2020, 1, 1, 0, 0, 0)));
    }

    [Fact]
    public void The_palette_names_the_roles_the_painter_reads()
    {
        // The seven colour roles are the source's; the painter reads four
        // of them and carries three without painting.
        string[] names = typeof(SchemePalette)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.Equal(7, names.Length);
        Assert.Contains("BackgroundFill", names);
        Assert.Contains("AxisLabelColour", names);
        Assert.Contains("GridColour", names);
        Assert.Contains("SeriesFill", names);
        Assert.Contains("TitleColour", names);
        Assert.Contains("LabelBandColour", names);
        Assert.Contains("SelectionColour", names);
    }

    [Fact]
    public void The_four_carried_goldens_are_unchanged_by_the_gradient()
    {
        // The four carried goldens render in the default scheme, whose own
        // gradient is degenerate, so the gradient capability does not move
        // them: each committed image still matches its own render.
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        List<Bar> slice = bars.Skip(1000).Take(100).ToList();

        Assert.Equal(
            Sha256(GoldenBytes("M0-golden.png")),
            Sha256(RenderBytes(bars, new RenderOptions())));

        double[] closes = slice.Select(bar => bar.Close).ToArray();
        var outputs = new[] { new double[closes.Length] };
        IndicatorCatalog.Compute("Ema", new[] { closes }, new object[] { 12 },
            out int begIdx, out int nbElement, outputs);
        double[] ema = IndicatorBinding.Expand(outputs[0], begIdx, nbElement, closes.Length);

        Assert.Equal(
            Sha256(GoldenBytes("M2-golden-a.png")),
            Sha256(RenderBytes(bars, new RenderOptions
            {
                FirstBar = 1000,
                BarCount = 100,
                SubPaneHeight = 200,
                Overlays = new[] { new OverlaySeries("ema", ema) },
            })));

        Assert.Equal(
            Sha256(GoldenBytes("M2-golden-b.png")),
            Sha256(RenderBytes(SyntheticVolumeBars.Bars(), new RenderOptions
            {
                FirstBar = 0,
                BarCount = SyntheticVolumeBars.Count,
            })));

        var state = new ChartViewState
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 981f, 615f),
            DisplayLimit = new RectF(0f, 0f, 800f, 100f),
        };
        state.Zoom(new Pt(400f, 0f), 2f);
        state.Pan(new Pt(-160f, 0f), applySpaceLimit: false);

        Assert.Equal(
            Sha256(GoldenBytes("M3-golden-zoom-a.png")),
            Sha256(RenderBytes(bars, new RenderOptions
            {
                FirstBar = 1000,
                BarCount = 100,
                ViewZoom = state.ViewZoom,
                ViewPan = state.ViewPan,
            })));
    }
}
