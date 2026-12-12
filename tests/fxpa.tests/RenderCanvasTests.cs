using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Fxpa.Core.Data;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The painter's two surfaces must be the same drawing: whatever the
/// canvas path paints, the bitmap path paints byte for byte.
/// </summary>
public class RenderCanvasTests
{
    private static byte[] PngBytes(SKBitmap bitmap)
    {
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string Sha256(byte[] bytes)
        => Convert.ToHexString(SHA256.HashData(bytes));

    [Fact]
    public void The_canvas_path_paints_the_same_bytes_as_the_bitmap_path()
    {
        List<Bar> bars = SyntheticVolumeBars.Bars();
        var options = new RenderOptions
        {
            Width = 512,
            Height = 384,
            FirstBar = 0,
            BarCount = SyntheticVolumeBars.Count,
        };

        using SKBitmap viaBitmap = HeadlessChartRenderer.Render(bars, options);
        byte[] bitmapPng = PngBytes(viaBitmap);

        using var viaCanvas = new SKBitmap(options.Width, options.Height);
        using (var canvas = new SKCanvas(viaCanvas))
        {
            HeadlessChartRenderer.Render(canvas, bars, options);
        }

        Assert.Equal(Sha256(bitmapPng), Sha256(PngBytes(viaCanvas)));
    }
}
