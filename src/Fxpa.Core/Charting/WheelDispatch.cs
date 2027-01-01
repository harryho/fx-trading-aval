using System;

namespace Fxpa.Core.Charting;

/// <summary>
/// The rule a wheel gesture runs.
/// </summary>
public enum WheelAction
{
    None,
    Pan,
    ZoomHorizontal,
    ZoomVertical,
    ZoomBoth,
}

/// <summary>
/// The gesture's modifier keys, as the chart reads them.
/// </summary>
public readonly record struct GestureModifiers(bool Control, bool Shift);

/// <summary>
/// What a wheel gesture does: the rule to run, the point it acts about in
/// drawing space, the pan's vector in pixels, and the zoom's factor.
/// </summary>
public sealed record WheelDecision(WheelAction Action, Pt Anchor, Pt PanVector, float Scale);

/// <summary>
/// The wheel gesture's decision table. The gesture is read here, so the
/// conditions that choose the rule live beside the rules they choose and
/// can be pinned without a window.
/// </summary>
public static class WheelDispatch
{
    /// <summary>
    /// The wheel's own unit: one notch is this many of the handler's units.
    /// </summary>
    public const float NotchUnits = 120f;

    /// <summary>
    /// One gesture's delta is bounded, so a high-resolution wheel cannot
    /// carry a gesture past the factor's ceiling.
    /// </summary>
    public const float MaxDelta = 800f;

    /// <summary>
    /// The factor's divisor: a gesture's scale is 1 + delta / 1000.
    /// </summary>
    public const float ScaleDivisor = 1000f;

    /// <summary>
    /// Decides what a wheel gesture does. A gesture outside the plot area
    /// is skipped; the delta is bounded before the factor is formed; the
    /// modifier keys choose the rule and its anchor.
    /// </summary>
    public static WheelDecision Decide(
        ChartViewState view,
        float wheelDelta,
        GestureModifiers modifiers,
        Pt pointerPixel)
    {
        if (!InsidePlotArea(view.PlotArea, pointerPixel))
        {
            return new WheelDecision(WheelAction.None, pointerPixel, new Pt(0f, 0f), 1f);
        }

        float delta = Math.Clamp(wheelDelta * NotchUnits, -MaxDelta, MaxDelta);
        float scale = 1f + delta / ScaleDivisor;

        if (modifiers.Control && modifiers.Shift)
        {
            return new WheelDecision(
                WheelAction.ZoomBoth, view.DrawingPointAt(pointerPixel), new Pt(0f, 0f), scale);
        }

        RectF window = view.DrawingSpaceWindow();
        var corner = new Pt(window.X, window.Top);

        if (modifiers.Control)
        {
            return new WheelDecision(WheelAction.ZoomHorizontal, corner, new Pt(0f, 0f), scale);
        }

        if (modifiers.Shift)
        {
            // The source zooms the prices about the plot's top, which can
            // never bring a price over the top into view. About the
            // middle, a zoom out shows more both over and under.
            var middle = new Pt(window.X, window.Y + (window.Height / 2f));
            return new WheelDecision(WheelAction.ZoomVertical, middle, new Pt(0f, 0f), scale);
        }

        return new WheelDecision(WheelAction.Pan, pointerPixel, new Pt(-delta, 0f), scale);
    }

    private static bool InsidePlotArea(PixelRect plot, Pt point)
        => point.X >= plot.X && point.X < plot.Right
           && point.Y >= plot.Y && point.Y < plot.Bottom;
}
