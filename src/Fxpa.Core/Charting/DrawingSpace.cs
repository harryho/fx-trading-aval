using System;

namespace Fxpa.Core.Charting;

/// <summary>
/// A rectangle in a pane's pixel space.
/// </summary>
public readonly record struct PixelRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
}

/// <summary>
/// The conversion between a pane's drawing space and its pixel space.
/// It is the one place that mapping lives; the render layer calls it and
/// never does the arithmetic itself.
/// </summary>
public static class DrawingSpace
{
    public static Pt ToPixels(ChartTransform transform, Pt point)
        => transform.DrawingSpaceToActualSpace(point, true);

    public static PixelRect ToPixels(ChartTransform transform, RectF rectangle)
    {
        Pt first = transform.DrawingSpaceToActualSpace(new Pt(rectangle.X, rectangle.Y), true);
        Pt second = transform.DrawingSpaceToActualSpace(
            new Pt(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height), true);

        return new PixelRect(
            Math.Min(first.X, second.X),
            Math.Min(first.Y, second.Y),
            Math.Abs(second.X - first.X),
            Math.Abs(second.Y - first.Y));
    }

    public static RectF ToDrawingSpace(ChartTransform transform, PixelRect rectangle)
    {
        Pt first = transform.ActualSpaceToDrawingSpace(new Pt(rectangle.X, rectangle.Y), true);
        Pt second = transform.ActualSpaceToDrawingSpace(
            new Pt(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height), true);

        return new RectF(
            Math.Min(first.X, second.X),
            Math.Min(first.Y, second.Y),
            Math.Abs(second.X - first.X),
            Math.Abs(second.Y - first.Y));
    }
}
