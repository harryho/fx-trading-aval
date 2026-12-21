using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The gradient capability: the background-fill role and the series-fill
/// role paint a vertical two-colour gradient, the same scheme painted flat
/// in the same colour is byte-wise different, and the scheme the app opens
/// with keeps painting flat.
/// </summary>
public class GradientFillTests
{
    private static List<Bar> BundledSlice()
    {
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        return bars;
    }

    private static SKBitmap Render(IReadOnlyList<Bar> bars, SchemePalette palette, FillForms fills)
    {
        var options = new RenderOptions
        {
            Width = 1024,
            Height = 640,
            FirstBar = 1000,
            BarCount = 100,
            Palette = palette,
            Fills = fills,
        };

        return HeadlessChartRenderer.Render(bars, options);
    }

    private static int DistinctColours(SKBitmap bitmap)
        => bitmap.Pixels.Select(p => (p.Red, p.Green, p.Blue)).Distinct().Count();

    [Fact]
    public void The_background_fill_role_paints_a_vertical_gradient()
    {
        List<Bar> bars = BundledSlice();
        SchemePalette palette = AppearanceSchemes.AppearanceFor(AppearanceScheme.Dark).Palette;

        using SKBitmap gradient = Render(bars, palette, new FillForms(FillForm.VerticalGradient, FillForm.Flat));
        using SKBitmap flat = Render(bars, palette, new FillForms(FillForm.Flat, FillForm.Flat));

        // The gradient reaches the pixels: the same colours painted flat
        // give fewer distinct colours than the gradient does.
        Assert.True(DistinctColours(gradient) > DistinctColours(flat),
            $"the gradient reached no pixel: {DistinctColours(gradient)} colours against {DistinctColours(flat)}");
    }

    [Fact]
    public void The_series_fill_role_paints_a_vertical_gradient()
    {
        List<Bar> bars = BundledSlice();
        SchemePalette palette = AppearanceSchemes.AppearanceFor(AppearanceScheme.Alfonsina).Palette;

        using SKBitmap gradient = Render(bars, palette, new FillForms(FillForm.Flat, FillForm.VerticalGradient));
        using SKBitmap flat = Render(bars, palette, new FillForms(FillForm.Flat, FillForm.Flat));

        // The series fill is the area around the plot area, so its top and
        // its bottom corners carry the gradient's two stops.
        Assert.NotEqual(gradient.GetPixel(2, 2), gradient.GetPixel(2, 630));
        Assert.Equal(flat.GetPixel(2, 2), flat.GetPixel(2, 630));
    }

    [Fact]
    public void The_same_scheme_painted_flat_is_byte_wise_different()
    {
        List<Bar> bars = BundledSlice();
        SchemePalette palette = AppearanceSchemes.AppearanceFor(AppearanceScheme.Alfonsina).Palette;

        byte[] gradient = Bytes(bars, palette, new FillForms(FillForm.VerticalGradient, FillForm.VerticalGradient));
        byte[] flat = Bytes(bars, palette, new FillForms(FillForm.Flat, FillForm.Flat));

        Assert.NotEqual(Sha256(gradient), Sha256(flat));
    }

    [Fact]
    public void The_default_scheme_keeps_painting_flat()
    {
        FillForms defaultFills = AppearanceSchemes.AppearanceFor(AppearanceSchemes.DefaultScheme).Fills;
        Assert.Equal(FillForm.Flat, defaultFills.Background);
        Assert.Equal(FillForm.Flat, defaultFills.Series);

        // The source paints its background area with a gradient in six
        // schemes - one of them degenerate - and its series fill in two of
        // them.
        int backgrounds = 0;
        int series = 0;
        foreach (AppearanceScheme scheme in Enum.GetValues<AppearanceScheme>())
        {
            FillForms fills = AppearanceSchemes.AppearanceFor(scheme).Fills;
            if (fills.Background == FillForm.VerticalGradient)
            {
                backgrounds++;
            }

            if (fills.Series == FillForm.VerticalGradient)
            {
                series++;
            }
        }

        Assert.Equal(5, backgrounds);
        Assert.Equal(2, series);
    }

    private static byte[] Bytes(IReadOnlyList<Bar> bars, SchemePalette palette, FillForms fills)
    {
        using SKBitmap bitmap = Render(bars, palette, fills);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string Sha256(byte[] bytes)
        => Convert.ToHexString(SHA256.HashData(bytes));
}
