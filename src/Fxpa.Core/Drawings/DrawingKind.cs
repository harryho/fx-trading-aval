using System.Collections.Generic;

namespace Fxpa.Core.Drawings;

/// <summary>
/// The six drawing tools, in the order the source's toolbar shows them.
/// </summary>
public enum DrawingKind
{
    Segment,
    Line,
    HorizontalLine,
    VerticalLine,
    FibonacciRetracement,
    Text,
}

public static class DrawingKinds
{
    public static IReadOnlyList<DrawingKind> All { get; } = new[]
    {
        DrawingKind.Segment,
        DrawingKind.Line,
        DrawingKind.HorizontalLine,
        DrawingKind.VerticalLine,
        DrawingKind.FibonacciRetracement,
        DrawingKind.Text,
    };

    /// <summary>How many points complete a drawing of the kind.</summary>
    public static int PointsNeeded(DrawingKind kind) => kind switch
    {
        DrawingKind.Segment or DrawingKind.Line or DrawingKind.FibonacciRetracement => 2,
        _ => 1,
    };

    /// <summary>
    /// The four line modes are painted under the price series; a
    /// retracement and a text over it.
    /// </summary>
    public static bool UnderSeries(DrawingKind kind)
        => kind is not (DrawingKind.FibonacciRetracement or DrawingKind.Text);
}
