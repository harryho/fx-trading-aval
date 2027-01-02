using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Data;

namespace Fxpa.Core.Charting;

public readonly record struct PixelLine(float X1, float Y1, float X2, float Y2);

/// <summary>A tag on an axis: its plate, and its text with the text's top-left corner.</summary>
public sealed record CrosshairTag(PixelRect Plate, string Text, float TextX, float TextY);

/// <summary>
/// The crosshair as it is drawn: the pointer's place, the bar under it,
/// the upright line through every pane and the time's tag on the time
/// axis; and, while the pointer is over a pane's plot, that pane, the
/// level line across it and the value's tag on its price axis.
/// </summary>
public sealed record CrosshairSurface(
    Pt Pixel,
    int? Pane,
    int? Bar,
    IReadOnlyList<PixelLine> Lines,
    CrosshairTag? ValueTag,
    CrosshairTag? TimeTag)
{
    /// <summary>
    /// The price pane's time labels the time's tag meets, by their
    /// place among the pane's ticks. They are left out while the tag
    /// stands there, and their ticks stay.
    /// </summary>
    public IReadOnlyList<int> TimesLeftOut { get; init; } = Array.Empty<int>();
}

public sealed record CrosshairRequest(ChartSurface Surface, IReadOnlyList<Bar> Bars, float Pitch, Pt Pixel)
{
    /// <summary>How the tag writes a price: to the symbol's own places, as the price pane's title does.</summary>
    public string PriceFormat { get; init; } = "0.0000";

    public float AxisFontSize { get; init; } = 11f;

    /// <summary>The width of a text at a size, as the painter will draw it.</summary>
    public Func<string, float, float> Measure { get; init; } = (text, size) => text.Length * size * 0.6f;
}

/// <summary>
/// Where the crosshair's parts go. The crosshair has one home, the
/// pointer's pixel: the lines cross there, the bar is the one the
/// price pane's scale of this paint has at that column, and the value
/// is the one the pointed pane's own scale has at that row. So bars
/// that move under a still pointer leave the lines where they are and
/// change what the tags say. The upright line and the time's tag stand
/// wherever the pointer is between the plots' left and right edges, so
/// that they do not go and come back as the pointer crosses the time
/// axis or a bar between two panes; the level line and the value's tag
/// need a plot to belong to. Left of the plots and off the chart there
/// is no crosshair. The source draws its two lines in the price pane
/// alone and writes its labels on the plot; the line through every
/// pane and the tags on the axes are the rewrite's. What the bar under
/// the pointer holds is read in the panes' titles, which follow the
/// pointer, and nothing is drawn over the bars beside it.
/// </summary>
public static class CrosshairLayout
{
    public const float TagPadding = 2f;

    /// <summary>The crosshair for a pointer's pixel, or none where no upright line stands.</summary>
    public static CrosshairSurface? Build(CrosshairRequest request)
    {
        ChartSurface surface = request.Surface;
        Pt pixel = request.Pixel;
        if (!Stands(surface, pixel))
        {
            return null;
        }

        PaneSurface price = surface.Panes[0];
        int? bar = BarUnder(pixel.X, price.Transform.OriginX, price.Transform.ZoomX, request.Pitch, request.Bars.Count);

        var lines = new List<PixelLine>();
        foreach (PaneSurface pane in surface.Panes)
        {
            lines.Add(new PixelLine(pixel.X, pane.PlotArea.Y, pixel.X, pane.PlotArea.Bottom));
        }

        int over = PaneAt(surface, pixel);
        CrosshairTag? valueTag = null;
        if (over >= 0)
        {
            PaneSurface pointed = surface.Panes[over];
            lines.Add(new PixelLine(pointed.PlotArea.X, pixel.Y, pointed.PlotArea.Right, pixel.Y));
            valueTag = ValueTag(
                pointed, pixel.Y, ValueText(over, ValueAt(pointed, pixel.Y), request.PriceFormat), request);
        }

        CrosshairTag? timeTag = bar is { } at
            ? TimeTag(price, pixel.X, AxisLayout.FormatShortDateTime(request.Bars[at].Time), request)
            : null;

        return new CrosshairSurface(pixel, over >= 0 ? over : null, bar, lines, valueTag, timeTag)
        {
            TimesLeftOut = timeTag is null ? Array.Empty<int>() : TimesMet(price, timeTag.Plate, request),
        };
    }

    /// <summary>
    /// Whether the upright line stands at a pixel: anywhere on the chart
    /// between the plots' left and right edges, which is over a plot, on
    /// the time axis and on a bar between two panes.
    /// </summary>
    public static bool Stands(ChartSurface surface, Pt pixel)
    {
        PixelRect plot = surface.Panes[0].PlotArea;
        return pixel.X >= plot.X && pixel.X < plot.Right && pixel.Y >= 0f && pixel.Y < surface.PixelHeight;
    }

    /// <summary>The pane whose plot holds a pixel; minus one where none does.</summary>
    public static int PaneAt(ChartSurface surface, Pt pixel)
    {
        for (int i = 0; i < surface.Panes.Count; i++)
        {
            PixelRect plot = surface.Panes[i].PlotArea;
            if (pixel.X >= plot.X && pixel.X < plot.Right && pixel.Y >= plot.Y && pixel.Y < plot.Bottom)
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

    /// <summary>
    /// The bar under a pixel column, or none outside the bars: the price
    /// pane's mapping, pixel = origin + zoom × column, undone. The
    /// crosshair and the session's pointed bar both ask here, so that
    /// the tag, the titles and the box read one bar at every column.
    /// </summary>
    public static int? BarUnder(float pixelX, float origin, float zoom, float pitch, int bars)
        => BarAt((pixelX - origin) / zoom, pitch, bars);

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

    /// <summary>
    /// Whether a time label that starts at a column and is so wide
    /// meets a tag's plate, or stands closer to it than the tag's own
    /// padding: a time that touches the tag is read as part of it.
    /// </summary>
    public static bool Meets(PixelRect plate, float labelX, float labelWidth)
        => labelX < plate.Right + (2 * TagPadding) && labelX + labelWidth > plate.X - (2 * TagPadding);

    private static float LineHeight(float fontSize) => MathF.Ceiling(fontSize * 1.25f);

    // The plate fills the margin, and is as much wider as a value longer than the margin needs.
    private static CrosshairTag ValueTag(PaneSurface pane, float pixelY, string text, CrosshairRequest request)
    {
        float height = LineHeight(request.AxisFontSize) + (2 * TagPadding);
        float top = Math.Clamp(MathF.Round(pixelY - (height / 2f)), pane.PlotArea.Y, Math.Max(pane.PlotArea.Y, pane.PlotArea.Bottom - height));
        float textX = pane.YLabels.Count > 0 ? pane.YLabels[0].LabelX : TagPadding;
        float width = Math.Max(
            pane.PlotArea.X - 1f,
            textX + MathF.Ceiling(request.Measure(text, request.AxisFontSize)) + (2 * TagPadding));
        return new CrosshairTag(new PixelRect(0f, top, width, height), text, textX, top + TagPadding);
    }

    private static CrosshairTag TimeTag(PaneSurface price, float pixelX, string text, CrosshairRequest request)
    {
        float width = MathF.Ceiling(request.Measure(text, request.AxisFontSize)) + (4 * TagPadding);
        float height = LineHeight(request.AxisFontSize) + (2 * TagPadding);
        float left = Math.Clamp(MathF.Round(pixelX - (width / 2f)), price.PlotArea.X, Math.Max(price.PlotArea.X, price.PlotArea.Right - width));
        float top = price.PlotArea.Bottom + 1f;
        return new CrosshairTag(new PixelRect(left, top, width, height), text, left + (2 * TagPadding), top + TagPadding);
    }

    private static IReadOnlyList<int> TimesMet(PaneSurface price, PixelRect plate, CrosshairRequest request)
    {
        var met = new List<int>();
        for (int i = 0; i < price.XTicks.Count; i++)
        {
            XAxisTick tick = price.XTicks[i];
            if (tick.Label.Length > 0 && Meets(plate, tick.PixelX, request.Measure(tick.Label, request.AxisFontSize)))
            {
                met.Add(i);
            }
        }

        return met;
    }
}
