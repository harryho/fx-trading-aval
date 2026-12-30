using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Data;

namespace Fxpa.Core.Charting;

/// <summary>A straight line in the chart's pixels.</summary>
public readonly record struct PixelLine(float X1, float Y1, float X2, float Y2);

/// <summary>A tag on an axis: its plate, and its text with the text's top-left corner.</summary>
public sealed record CrosshairTag(PixelRect Plate, string Text, float TextX, float TextY);

/// <summary>
/// The crosshair as it is drawn: the pointer's place, the pane and the
/// bar under it, the upright line through every pane and the level line
/// across the pane under the pointer, the value's tag on that pane's
/// price axis, and the time's tag on the time axis.
/// </summary>
public sealed record CrosshairSurface(
    Pt Pixel,
    int Pane,
    int? Bar,
    IReadOnlyList<PixelLine> Lines,
    CrosshairTag? ValueTag,
    CrosshairTag? TimeTag);

/// <summary>What the crosshair's layout is built from.</summary>
public sealed record CrosshairRequest(ChartSurface Surface, IReadOnlyList<Bar> Bars, float Pitch, Pt Position)
{
    /// <summary>How the tag writes a price: to the symbol's own places, as the price pane's title does.</summary>
    public string PriceFormat { get; init; } = "0.0000";

    public float AxisFontSize { get; init; } = 11f;

    /// <summary>The width of a text at a size, as the painter will draw it.</summary>
    public Func<string, float, float> Measure { get; init; } = (text, size) => text.Length * size * 0.6f;
}

/// <summary>
/// Where the crosshair's parts go. The pointer's place is kept in the
/// price pane's drawing space, so it moves with the bars; here it is
/// brought back to pixels and read against every pane. The upright
/// line is drawn while the pointer is between the plots' left and right
/// edges, and the level line and the value's tag while it is over a
/// pane's plot. The source draws its two lines in the price pane alone
/// and writes its labels on the plot; the line through every pane and
/// the tags on the axes are the rewrite's. What the bar under the
/// pointer holds is read in the panes' titles, which follow the
/// pointer, and nothing is drawn over the bars beside it.
/// </summary>
public static class CrosshairLayout
{
    public const float TagPadding = 2f;

    public static CrosshairSurface Build(CrosshairRequest request)
    {
        ChartSurface surface = request.Surface;
        PaneSurface price = surface.Panes[0];
        Pt pixel = DrawingSpace.ToPixels(price.Transform, request.Position);
        bool between = pixel.X >= price.PlotArea.X && pixel.X <= price.PlotArea.Right;
        int over = PaneAt(surface, pixel.Y);
        int? bar = between ? BarAt(request.Position.X, request.Pitch, request.Bars.Count) : null;

        var lines = new List<PixelLine>();
        if (between)
        {
            foreach (PaneSurface pane in surface.Panes)
            {
                lines.Add(new PixelLine(pixel.X, pane.PlotArea.Y, pixel.X, pane.PlotArea.Bottom));
            }
        }

        CrosshairTag? valueTag = null;
        if (over >= 0)
        {
            PaneSurface pane = surface.Panes[over];
            lines.Add(new PixelLine(pane.PlotArea.X, pixel.Y, pane.PlotArea.Right, pixel.Y));
            valueTag = ValueTag(pane, pixel.Y, ValueText(over, ValueAt(pane, pixel.Y), request.PriceFormat), request);
        }

        CrosshairTag? timeTag = bar is { } at
            ? TimeTag(price, pixel.X, AxisLayout.FormatShortDateTime(request.Bars[at].Time), request)
            : null;

        return new CrosshairSurface(pixel, over, bar, lines, valueTag, timeTag);
    }

    /// <summary>The pane whose plot holds a pixel row; minus one where none does.</summary>
    public static int PaneAt(ChartSurface surface, float pixelY)
    {
        for (int i = 0; i < surface.Panes.Count; i++)
        {
            PixelRect plot = surface.Panes[i].PlotArea;
            if (pixelY >= plot.Y && pixelY < plot.Bottom)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The bar a drawing-space column belongs to, or none outside the bars.</summary>
    public static int? BarAt(float drawingX, float pitch, int bars)
    {
        int bar = (int)MathF.Floor(drawingX / pitch);
        return bar >= 0 && bar < bars ? bar : null;
    }

    /// <summary>The value a pane's own scale has at a pixel row.</summary>
    public static float ValueAt(PaneSurface pane, float pixelY)
        => pane.Transform.ActualSpaceToDrawingSpace(new Pt(pane.PlotArea.X, pixelY), true).Y;

    /// <summary>
    /// The value as its pane's title writes one: a price in the
    /// symbol's own format on the price pane, and an indicator's value
    /// to as many places as its size asks for.
    /// </summary>
    public static string ValueText(int pane, float value, string priceFormat)
        => pane == 0
            ? value.ToString(priceFormat, CultureInfo.InvariantCulture)
            : Session.ReadoutText.Value(value);

    private static float LineHeight(float fontSize) => MathF.Ceiling(fontSize * 1.25f);

    private static CrosshairTag ValueTag(PaneSurface pane, float pixelY, string text, CrosshairRequest request)
    {
        float height = LineHeight(request.AxisFontSize) + (2 * TagPadding);
        float top = Math.Clamp(MathF.Round(pixelY - (height / 2f)), pane.PlotArea.Y, Math.Max(pane.PlotArea.Y, pane.PlotArea.Bottom - height));
        float textX = pane.YLabels.Count > 0 ? pane.YLabels[0].LabelX : TagPadding;
        return new CrosshairTag(new PixelRect(0f, top, pane.PlotArea.X - 1f, height), text, textX, top + TagPadding);
    }

    private static CrosshairTag TimeTag(PaneSurface price, float pixelX, string text, CrosshairRequest request)
    {
        float width = MathF.Ceiling(request.Measure(text, request.AxisFontSize)) + (4 * TagPadding);
        float height = LineHeight(request.AxisFontSize) + (2 * TagPadding);
        float left = Math.Clamp(MathF.Round(pixelX - (width / 2f)), price.PlotArea.X, Math.Max(price.PlotArea.X, price.PlotArea.Right - width));
        float top = price.PlotArea.Bottom + 1f;
        return new CrosshairTag(new PixelRect(left, top, width, height), text, left + (2 * TagPadding), top + TagPadding);
    }
}
