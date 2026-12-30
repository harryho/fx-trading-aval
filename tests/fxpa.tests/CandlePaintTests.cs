using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The colour the painter gives a candle: all of a rising one in the
/// rise's and all of a falling one in the fall's, whether its body is an
/// outline or filled.
/// </summary>
public class CandlePaintTests
{
    private static List<Bar> Bars(int count, bool rising)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + (i % 7) * 0.0010d;
            double close = rising ? open + 0.0006d : open - 0.0006d;
            bars.Add(new Bar(start.AddMinutes(i), open, Math.Max(open, close) + 0.0003d, Math.Min(open, close) - 0.0003d, close, 0d));
        }

        return bars;
    }

    private static HashSet<string> Colours(IReadOnlyList<Bar> bars, float barWidth)
    {
        using SKBitmap image = HeadlessChartRenderer.Render(
            bars, new RenderOptions(FirstBar: 0, BarCount: bars.Count, BarWidth: barWidth));
        return image.Pixels.Select(DrawingFixture.Hex).ToHashSet();
    }

    // A rising body wider than four pixels is an outline; at four or
    // narrower it is filled, and a falling body is filled at any width.
    [Theory]
    [InlineData(6f)]
    [InlineData(4f)]
    [InlineData(3f)]
    public void A_candle_is_all_its_own_directions_colour_at_a_width_that_outlines_it_and_at_one_that_fills_it(float barWidth)
    {
        HashSet<string> rising = Colours(Bars(40, rising: true), barWidth);
        Assert.Contains(DirectionColours.Up.Line, rising);
        Assert.DoesNotContain(DirectionColours.Down.Line, rising);

        HashSet<string> falling = Colours(Bars(40, rising: false), barWidth);
        Assert.Contains(DirectionColours.Down.Line, falling);
        Assert.DoesNotContain(DirectionColours.Up.Line, falling);

        // The chrome's two shades are for words on a light ground, and
        // are no part of a candle.
        Assert.DoesNotContain(DirectionColours.Up.Solid, rising.Concat(falling));
        Assert.DoesNotContain(DirectionColours.Down.Solid, rising.Concat(falling));
    }
}
