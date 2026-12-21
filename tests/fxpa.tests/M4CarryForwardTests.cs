using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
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
}
