using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Drawings;

/// <summary>
/// A drawing as the painter and the hit rule see it: its points in the
/// price pane's drawing space under the period in force. A drawing being
/// built carries the pointer as its last point.
/// </summary>
public sealed record DrawingPlacement(
    DrawingKind Kind,
    IReadOnlyList<Pt> Points,
    string Colour,
    string Text,
    bool Selected,
    IReadOnlyList<int> HitPoints,
    bool Building);

/// <summary>The measured on-screen size of a string.</summary>
public readonly record struct TextExtent(float Width, float Height);

public static class DrawingText
{
    /// <summary>
    /// The drawings' text size in pixels. It is fixed: a zoom does not
    /// change it.
    /// </summary>
    public const float FontSize = 13f;

    /// <summary>
    /// The size a host with no font measurement of its own works with.
    /// </summary>
    public static TextExtent Estimate(string text) => new(text.Length * 8f, 16f);

    /// <summary>
    /// The rectangle a string is drawn in: it hangs from its anchor, its
    /// top-left corner on the anchor's whole pixel, so the glyphs land on
    /// the same pixels at any zoom.
    /// </summary>
    public static PixelRect Box(Pt anchor, TextExtent extent)
        => new(MathF.Round(anchor.X), MathF.Round(anchor.Y), extent.Width, extent.Height);
}
