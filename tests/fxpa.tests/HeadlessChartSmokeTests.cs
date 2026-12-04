using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Fxpa.Core.Data;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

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
}
