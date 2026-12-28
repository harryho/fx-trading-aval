using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Drawings;

/// <summary>
/// The hit rule: whether a pointer position selects a drawing, and which
/// of its control points it landed on. Distances are on-screen pixels.
/// </summary>
public static class DrawingHits
{
    public const float Margin = 7f;

    public static bool Test(
        DrawingPlacement placement,
        Func<Pt, Pt> toPixels,
        Func<string, TextExtent> measure,
        Pt pointer,
        List<int> hitPoints)
    {
        hitPoints.Clear();

        if (placement.Kind == DrawingKind.Text)
        {
            // A text is hit inside its rectangle and nowhere else: its
            // anchor is not a target of its own.
            PixelRect box = DrawingText.Box(toPixels(placement.Points[0]), measure(placement.Text));
            return pointer.X >= box.X && pointer.X < box.Right
                   && pointer.Y >= box.Y && pointer.Y < box.Bottom;
        }

        var pixels = new Pt[placement.Points.Count];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = toPixels(placement.Points[i]);
            if (Distance(pixels[i], pointer) <= Margin)
            {
                hitPoints.Add(i);
            }
        }

        if (hitPoints.Count > 0)
        {
            return true;
        }

        return placement.Kind switch
        {
            DrawingKind.HorizontalLine => MathF.Abs(pointer.Y - pixels[0].Y) <= Margin,
            DrawingKind.VerticalLine => MathF.Abs(pointer.X - pixels[0].X) <= Margin,
            DrawingKind.Line => NearStroke(pixels[0], pixels[1], pointer, endless: true),
            _ => NearStroke(pixels[0], pixels[1], pointer, endless: false),
        };
    }

    /// <summary>
    /// Whether the pointer is within the margin of the stroke, measured
    /// along the perpendicular. A stroke that is not endless is hit only
    /// where the perpendicular's foot lies between its end points.
    /// </summary>
    private static bool NearStroke(Pt a, Pt b, Pt pointer, bool endless)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0f)
        {
            return false;
        }

        float along = ((pointer.X - a.X) * dx + (pointer.Y - a.Y) * dy) / lengthSquared;
        if (!endless && (along < 0f || along > 1f))
        {
            return false;
        }

        return Distance(new Pt(a.X + along * dx, a.Y + along * dy), pointer) <= Margin;
    }

    private static float Distance(Pt a, Pt b)
        => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
