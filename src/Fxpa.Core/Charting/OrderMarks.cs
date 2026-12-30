using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace Fxpa.Core.Charting;

/// <summary>
/// An act on an order as the chart marks it: the bar it happened in,
/// which way its arrow points, and whether it opened the order. A buy
/// points up and a sell down, and a close is the opposite act: closing
/// a buy points down.
/// </summary>
public readonly record struct OrderMark(int Bar, bool Up, bool Opening);

/// <summary>One mark as it is painted: the arrow's outline, in pixels.</summary>
public sealed record OrderMarkShape(IReadOnlyList<Pt> Outline, bool Up, bool Opening);

/// <summary>
/// The marks' geometry, the source's for the signals it drew at a bar:
/// an arrow as wide as the bar and four widths tall, one width clear of
/// the bar - an up arrow under its low, a down arrow over its high -
/// with a close's mark two widths tall, and marks that share a bar's
/// side stepped away from it. The source's arrow grew and shrank with
/// the bar without limit; here its width is held between a least and a
/// most, so it can be seen on a chart zoomed far out and does not cover
/// one zoomed far in, and a mark that would leave the plot is drawn at
/// its edge.
/// </summary>
public static class OrderMarkGeometry
{
    public const float LeastWidth = 7f;

    public const float MostWidth = 13f;

    public const float OpeningHeightInWidths = 4f;

    public const float ClosingHeightInWidths = 2f;

    /// <summary>How far the next mark on the same side of a bar starts from this one, in this one's heights.</summary>
    public const float StackStep = 1.1f;

    /// <summary>
    /// The colours of a mark that points up and of one that points down:
    /// the two of the source's arrow pictures, each on the other's arrow.
    /// </summary>
    public static string UpColour => DirectionColours.Up.Mark;

    public static string DownColour => DirectionColours.Down.Mark;

    /// <summary>The colour of a mark on a plot of a background: those two on a dark plot, and darker ones on a light.</summary>
    public static string ColourOn(bool up, string plotBackground)
        => DirectionColours.MarkOnPlot(up ? DirectionColours.Up : DirectionColours.Down, plotBackground);

    public static IReadOnlyList<OrderMarkShape> Build(
        IReadOnlyList<OrderMark> marks,
        IReadOnlyList<Bar> slice,
        int origin,
        float itemWidth,
        float itemMargin,
        ChartTransform transform,
        PixelRect plot)
    {
        var shapes = new List<OrderMarkShape>(marks.Count);
        if (marks.Count == 0)
        {
            return shapes;
        }

        float pitch = itemWidth + itemMargin;
        float width = Math.Clamp(itemWidth * Math.Abs(transform.DrawingSpaceTransform.Elements[0]), LeastWidth, MostWidth);
        var under = new Dictionary<int, float>();
        var over = new Dictionary<int, float>();
        foreach (OrderMark mark in marks)
        {
            int index = mark.Bar - origin;
            if (index < 0 || index >= slice.Count)
            {
                continue;
            }

            Bar bar = slice[index];
            float centre = index * pitch + itemWidth / 2f;
            float height = width * (mark.Opening ? OpeningHeightInWidths : ClosingHeightInWidths);
            Dictionary<int, float> taken = mark.Up ? under : over;
            taken.TryGetValue(index, out float stacked);
            taken[index] = stacked + StackStep * height;

            Pt edge = DrawingSpace.ToPixels(transform, new Pt(centre, (float)(mark.Up ? bar.Low : bar.High)));
            if (edge.X + width / 2f < plot.X || edge.X - width / 2f > plot.Right)
            {
                continue;
            }

            float top = mark.Up ? edge.Y + width + stacked : edge.Y - width - stacked - height;
            top = Math.Max(plot.Y, Math.Min(top, plot.Bottom - height));
            shapes.Add(new OrderMarkShape(Arrow(edge.X - width / 2f, top, width, height, mark.Up), mark.Up, mark.Opening));
        }

        return shapes;
    }

    /// <summary>
    /// The source's arrow picture as an outline: a head as wide as the
    /// box over its first half, and a shaft half as wide over the rest.
    /// </summary>
    private static IReadOnlyList<Pt> Arrow(float left, float top, float width, float height, bool up)
    {
        float tip = up ? top : top + height;
        float tail = up ? top + height : top;
        float neck = top + height / 2f;
        return new[]
        {
            new Pt(left + width / 2f, tip),
            new Pt(left + width, neck),
            new Pt(left + width * 0.75f, neck),
            new Pt(left + width * 0.75f, tail),
            new Pt(left + width * 0.25f, tail),
            new Pt(left + width * 0.25f, neck),
            new Pt(left, neck),
        };
    }
}
