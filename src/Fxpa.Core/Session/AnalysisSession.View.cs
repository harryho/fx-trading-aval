using System;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// The moves of the session's view. A host maps a drag, a wheel step, a
/// menu zoom and a new plot size onto these and decides nothing itself:
/// every move that changes the bars in view ends on the prices of the bars
/// then in view, and none the display limit applies to leaves plot area
/// empty right of the newest bar. A drag, a wheel step and a menu zoom
/// are the trader's own, and make the view his. A fit is not marked
/// so: it shows the newest bar, and a replay has nothing ahead of that
/// to start from.
/// </summary>
public sealed partial class AnalysisSession
{
    /// <summary>
    /// A step of a drag. A free one - the trader holds Control - is not
    /// held to the display limit.
    /// </summary>
    public void DragView(Pt dragVector, bool free)
    {
        // A pointer that is held and has not moved has dragged nothing.
        if (dragVector.X != 0f || dragVector.Y != 0f)
        {
            _viewIsAsStopLeftIt = false;
        }

        View.PanAcross(dragVector, View.LimitedView && !free);
        FitPrices();
    }

    /// <summary>
    /// A step of the wheel, by the wheel's decision table. The answer is
    /// whether the view took it: a step outside the plot area is skipped.
    /// </summary>
    public bool WheelView(float wheelDelta, GestureModifiers modifiers, Pt pointerPixel)
    {
        WheelDecision decision = WheelDispatch.Decide(View, wheelDelta, modifiers, pointerPixel);
        switch (decision.Action)
        {
            case WheelAction.None:
                return false;
            case WheelAction.ZoomVertical:
                // The prices alone, by the trader's own hand: they stay as
                // he set them until the bars in view next change.
                _viewIsAsStopLeftIt = false;
                View.ZoomVertical(decision.Anchor, decision.Scale);
                return true;
            case WheelAction.Pan:
                View.PanAcross(decision.PanVector, View.LimitedView);
                break;
            case WheelAction.ZoomHorizontal:
                View.ZoomAcross(decision.Anchor, decision.Scale, endKept: true);
                break;
            case WheelAction.ZoomBoth:
                // The trader chose this zoom's centre, so the bar under
                // the pointer stays there and the series' end need not.
                View.ZoomAcross(decision.Anchor, decision.Scale, endKept: false);
                View.ZoomVertical(decision.Anchor, decision.Scale);
                break;
        }

        _viewIsAsStopLeftIt = false;
        FitPrices();
        return true;
    }

    /// <summary>
    /// Brings the newest bar back to where a view at its end has it, at
    /// the scale the view has, and the prices to the bars then in view.
    /// A replay's chart follows its newest bar again from there.
    /// </summary>
    public void GoToTheNewestBar()
    {
        _viewIsAsStopLeftIt = false;
        View.EndAtTheLimit();
        FitPrices();
    }

    /// <summary>
    /// Whether a drag and a wheel step are held to the chart's bars.
    /// Held again after it was not, the view is brought back to them
    /// where it stands.
    /// </summary>
    public void SetLimitedView(bool limited)
    {
        View.LimitedView = limited;
        if (limited)
        {
            DragView(default, free: false);
        }
    }

    /// <summary>
    /// One of the menu's two zooms: across, about the centre the menu
    /// names.
    /// </summary>
    public void ZoomView(Pt centre, float factor)
    {
        _viewIsAsStopLeftIt = false;
        View.ZoomAcross(centre, factor, endKept: true);
        FitPrices();
    }

    /// <summary>
    /// Takes the geometry the painter built, as the view's own rule does,
    /// and answers as it does: whether the view changed. A plot too narrow
    /// for its bars lets the oldest go, and the prices then follow the
    /// bars left in view; a plot that keeps its bars keeps its prices.
    /// </summary>
    public bool SyncView(PixelRect plotArea, RectF displayLimit)
    {
        float inView = View.DrawingSpaceWindow().Width;
        bool followed = View.SyncGeometry(plotArea, displayLimit);

        // The same bars spread over another width are as many as they
        // were, to a rounding. A plot too narrow for them has let some go.
        if (followed && Math.Abs(View.DrawingSpaceWindow().Width - inView) > View.Pitch / 2f)
        {
            FitPrices();
        }

        return followed;
    }
}
