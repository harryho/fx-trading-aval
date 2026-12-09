namespace Fxpa.Core.Charting;

/// <summary>
/// A rectangle in a pane's drawing space: a corner plus a width and a
/// height. Drawing space grows upward, so the corner is the rectangle's
/// lower edge and the opposite corner is (X + Width, Y + Height).
/// </summary>
public readonly record struct RectF(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Top => Y + Height;
}
