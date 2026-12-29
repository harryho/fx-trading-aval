using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Drawings;

/// <summary>One straight stroke of a drawing, in pixels.</summary>
public sealed record DrawingStroke(Pt From, Pt To, bool Dashed);

/// <summary>A string of a drawing; the box's top-left corner is where it starts.</summary>
public sealed record DrawingLabel(string Text, PixelRect Box);

/// <summary>The square a selected drawing shows on a control point.</summary>
public sealed record DrawingHandle(PixelRect Box, bool Hit);

/// <summary>Everything the painter draws for one drawing, in pixels.</summary>
public sealed record DrawingShape(
    DrawingKind Kind,
    string Colour,
    bool UnderSeries,
    IReadOnlyList<DrawingStroke> Strokes,
    IReadOnlyList<DrawingLabel> Labels,
    IReadOnlyList<DrawingHandle> Handles,
    DrawingStroke? Underline)
{
    /// <summary>The width of the drawing's strokes while it is selected.</summary>
    public const float SelectedStrokeWidth = 2f;

    /// <summary>
    /// How wide the drawing's strokes are painted: a selected drawing's
    /// are doubled, so the trader can tell at a glance which line a click
    /// picked - a line's one control point may lie far along it, or off
    /// the plot.
    /// </summary>
    public float StrokeWidth { get; init; } = 1f;
}

/// <summary>
/// The drawings' geometry: what each kind is on screen, given its points,
/// the pane's mapping to pixels and the plot area.
/// </summary>
public static class DrawingShapes
{
    /// <summary>The side of a control point's square, in pixels.</summary>
    public const float HandleSize = 5f;

    private static readonly float[] RetracementLevels = { 0f, 23.6f, 38.2f, 50f, 61.8f, 100f };

    public static DrawingShape Build(
        DrawingPlacement placement,
        Func<Pt, Pt> toPixels,
        PixelRect plot,
        Func<string, TextExtent> measure)
    {
        var strokes = new List<DrawingStroke>();
        var labels = new List<DrawingLabel>();
        var handles = new List<DrawingHandle>();
        DrawingStroke? underline = null;
        IReadOnlyList<Pt> points = placement.Points;
        Pt first = toPixels(points[0]);

        switch (placement.Kind)
        {
            case DrawingKind.HorizontalLine:
                strokes.Add(new DrawingStroke(new Pt(plot.X, first.Y), new Pt(plot.Right, first.Y), false));
                break;

            case DrawingKind.VerticalLine:
                strokes.Add(new DrawingStroke(new Pt(first.X, plot.Y), new Pt(first.X, plot.Bottom), false));
                break;

            case DrawingKind.Segment when points.Count == 2:
                strokes.Add(new DrawingStroke(first, toPixels(points[1]), false));
                break;

            case DrawingKind.Line when points.Count == 2:
                DrawingStroke? endless = ToPlotEdges(first, toPixels(points[1]), plot);
                if (endless is not null)
                {
                    strokes.Add(endless);
                }

                break;

            case DrawingKind.FibonacciRetracement when points.Count == 2:
                strokes.Add(new DrawingStroke(first, toPixels(points[1]), true));
                foreach (float level in RetracementLevels)
                {
                    float price = points[0].Y + (points[1].Y - points[0].Y) * level / 100f;
                    Pt from = toPixels(new Pt(points[0].X, price));
                    Pt to = toPixels(new Pt(points[1].X, price));
                    strokes.Add(new DrawingStroke(from, to, false));

                    string text = level.ToString(CultureInfo.InvariantCulture);
                    labels.Add(new DrawingLabel(text, DrawingText.Box(from, measure(text))));
                }

                break;

            case DrawingKind.Text:
                PixelRect box = DrawingText.Box(first, measure(placement.Text));
                labels.Add(new DrawingLabel(placement.Text, box));
                if (placement.Selected)
                {
                    underline = new DrawingStroke(
                        new Pt(box.X, box.Bottom), new Pt(box.Right, box.Bottom), false);
                }

                break;
        }

        if (placement.Selected)
        {
            for (int i = 0; i < points.Count; i++)
            {
                Pt centre = toPixels(points[i]);

                // An outline one pixel wide covers one pixel more than its
                // rectangle measures.
                handles.Add(new DrawingHandle(
                    new PixelRect(
                        MathF.Round(centre.X) - (HandleSize - 1f) / 2f,
                        MathF.Round(centre.Y) - (HandleSize - 1f) / 2f,
                        HandleSize - 1f,
                        HandleSize - 1f),
                    Contains(placement.HitPoints, i)));
            }
        }

        return new DrawingShape(
            placement.Kind,
            placement.Colour,
            DrawingKinds.UnderSeries(placement.Kind),
            strokes,
            labels,
            handles,
            underline)
        {
            StrokeWidth = placement.Selected ? DrawingShape.SelectedStrokeWidth : 1f,
        };
    }

    /// <summary>
    /// The stroke through two points, cut where it leaves the plot area.
    /// </summary>
    private static DrawingStroke? ToPlotEdges(Pt a, Pt b, PixelRect plot)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        if (dx == 0f && dy == 0f)
        {
            return null;
        }

        float enter = float.NegativeInfinity;
        float leave = float.PositiveInfinity;
        if (!Cut(-dx, a.X - plot.X, ref enter, ref leave)
            || !Cut(dx, plot.Right - a.X, ref enter, ref leave)
            || !Cut(-dy, a.Y - plot.Y, ref enter, ref leave)
            || !Cut(dy, plot.Bottom - a.Y, ref enter, ref leave))
        {
            return null;
        }

        return new DrawingStroke(
            new Pt(a.X + enter * dx, a.Y + enter * dy),
            new Pt(a.X + leave * dx, a.Y + leave * dy),
            false);
    }

    private static bool Cut(float direction, float room, ref float enter, ref float leave)
    {
        if (direction == 0f)
        {
            return room >= 0f;
        }

        float at = room / direction;
        if (direction < 0f)
        {
            if (at > leave)
            {
                return false;
            }

            enter = MathF.Max(enter, at);
        }
        else
        {
            if (at < enter)
            {
                return false;
            }

            leave = MathF.Min(leave, at);
        }

        return true;
    }

    private static bool Contains(IReadOnlyList<int> values, int value)
    {
        foreach (int candidate in values)
        {
            if (candidate == value)
            {
                return true;
            }
        }

        return false;
    }
}
