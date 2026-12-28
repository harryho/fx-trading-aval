using System;
using System.Collections.Generic;
using Fxpa.Core.Indicators;

namespace Fxpa.Core.Drawings;

/// <summary>
/// One control point as the session keeps it: a moment and a price. Its
/// place on the chart is always derived from these under the period in
/// force.
/// </summary>
public readonly record struct DrawingAnchor(DateTime Time, double Price);

/// <summary>
/// One drawing on a session's price pane. Only the session's drawing
/// rules change it.
/// </summary>
public sealed class Drawing
{
    private readonly List<DrawingAnchor> _anchors = new();
    private readonly List<int> _hitPoints = new();

    internal Drawing(DrawingKind kind, string colour)
    {
        Kind = kind;
        Colour = colour;

        var properties = new List<IndicatorProperty>
        {
            new("Kind", IndicatorPropertyKind.ReadOnly, () => Kind.ToString(), _ => { }),
            new("Colour", IndicatorPropertyKind.Colour, () => Colour, written => Colour = written as string ?? Colour),
        };

        if (kind == DrawingKind.Text)
        {
            properties.Add(new IndicatorProperty(
                "Text", IndicatorPropertyKind.Text, () => Text, written => Text = written as string ?? Text));
        }

        Properties = properties;
    }

    public DrawingKind Kind { get; }

    public string Colour { get; private set; }

    public string Text { get; internal set; } = string.Empty;

    public bool Selected { get; internal set; }

    public IReadOnlyList<DrawingAnchor> Anchors => _anchors;

    /// <summary>
    /// The control points the last selecting click or press landed on.
    /// </summary>
    public IReadOnlyList<int> HitPoints => _hitPoints;

    /// <summary>
    /// The properties the property surface offers for this drawing: its
    /// kind, its colour and, for a text, its wording. The list is the same
    /// object for the drawing's whole life.
    /// </summary>
    public IReadOnlyList<IndicatorProperty> Properties { get; }

    internal List<DrawingAnchor> AnchorList => _anchors;

    internal List<int> HitPointList => _hitPoints;
}
