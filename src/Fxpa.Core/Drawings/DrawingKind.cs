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

    /// <summary>The tool's name as the trader reads it.</summary>
    public static string Name(DrawingKind kind) => kind switch
    {
        DrawingKind.Segment => "Segment",
        DrawingKind.Line => "Line",
        DrawingKind.HorizontalLine => "Horizontal line",
        DrawingKind.VerticalLine => "Vertical line",
        DrawingKind.FibonacciRetracement => "Fibonacci retracement",
        _ => "Text",
    };

    /// <summary>
    /// What the trader does next with the tool, given how many of its
    /// points are placed.
    /// </summary>
    public static string NextStep(DrawingKind kind, int placed) => kind switch
    {
        DrawingKind.Segment => placed == 0 ? "click the start point" : "click the end point",
        DrawingKind.Line => placed == 0 ? "click a first point on the line" : "click a second point on the line",
        DrawingKind.HorizontalLine => "click the price level",
        DrawingKind.VerticalLine => "click the bar",
        DrawingKind.FibonacciRetracement => placed == 0 ? "click where the move starts" : "click where the move ends",
        _ => placed == 0 ? "click where the note goes" : "type the note, then press Enter",
    };

    /// <summary>
    /// The four line modes are painted under the price series; a
    /// retracement and a text over it.
    /// </summary>
    public static bool UnderSeries(DrawingKind kind)
        => kind is not (DrawingKind.FibonacciRetracement or DrawingKind.Text);
}
