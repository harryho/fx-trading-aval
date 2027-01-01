using System;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// The moves of the session's view. A host maps a drag, a wheel step, a
/// menu zoom and a new plot size onto these and decides nothing itself:
/// every move that changes the bars in view ends on the prices of the bars
/// then in view, unless the trader has zoomed the prices by hand, and
/// none the display limit applies to leaves plot area empty right of the
/// newest bar. A drag, a wheel step and a menu zoom are the trader's own,
/// and make the view the trader's. A fit is not marked so: it shows the newest
/// bar, and a replay has nothing ahead of that to start from.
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

        if (_tradersPrices is { } held)
        {
            // Prices zoomed by hand go up and down with the drag, at the
            // scale they were set to.
            View.PanAcross(new Pt(dragVector.X, 0f), View.LimitedView && !free);
            _tradersPrices = Moved(held, dragVector.Y, View.LimitedView && !free);
            FollowPrices();
            return;
        }

        View.PanAcross(dragVector, View.LimitedView && !free);
        FitPrices();
    }

    /// <summary>
    /// Whether the prices follow the bars in view. They do until the
    /// trader zooms them by hand or holds them, and again after a fit.
    /// </summary>
    public bool PricesFollowTheBars => _tradersPrices is null;

    /// <summary>Holds the prices the plot shows now, as a zoom by hand does.</summary>
    public void HoldPrices()
    {
        RectF shown = View.DrawingSpaceWindow();
        if (shown.Height > 0f)
        {
            _tradersPrices = (shown.Y, shown.Top);
        }
    }

    /// <summary>
    /// The prices held, carried by a drag's upright part in pixels. Held
    /// to the chart's bars, the plot keeps some of their prices.
    /// </summary>
    private (float Low, float High) Moved((float Low, float High) held, float pixelsDown, bool limited)
    {
        if (pixelsDown == 0f || View.PlotArea.Height <= 0f)
        {
            return held;
        }

        float by = pixelsDown * (held.High - held.Low) / View.PlotArea.Height;
        if (limited)
        {
            RectF limit = View.DisplayLimit;
            by = Math.Clamp(by, Math.Min(0f, limit.Y - held.High), Math.Max(0f, limit.Top - held.Low));
        }

        return (held.Low + by, held.High + by);
    }

    private void KeepOrFitPrices()
    {
        if (_tradersPrices is null)
        {
            FitPrices();
        }
        else
        {
            FollowPrices();
        }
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
                // set through the moves across, until a fit, or the plot
                // grows too narrow for its bars.
                if (!ZoomPrices(decision.Anchor, decision.Scale))
                {
                    return false;
                }

                _viewIsAsStopLeftIt = false;
                HoldPrices();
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
                if (_tradersPrices is not null)
                {
                    FollowPrices();
                    if (ZoomPrices(decision.Anchor, decision.Scale))
                    {
                        HoldPrices();
                    }
                }
                else
                {
                    ZoomPrices(decision.Anchor, decision.Scale);
                }

                break;
        }

        _viewIsAsStopLeftIt = false;
        KeepOrFitPrices();
        return true;
    }

    /// <summary>
    /// A zoom of the prices about a centre. One that would show prices
    /// the grid and the labels are never carried to is not taken, so no
    /// zoom leaves the plot bare. The answer is whether it was taken.
    /// </summary>
    private bool ZoomPrices(Pt centre, float factor)
    {
        if (factor < 1f && ShowsPastTheLadder(centre, factor))
        {
            return false;
        }

        View.ZoomVertical(centre, factor);
        return true;
    }

    private bool ShowsPastTheLadder(Pt centre, float factor)
    {
        RectF window = View.DrawingSpaceWindow();
        (float low, float high) = ChartSurfaceBuilder.LadderEnds(View.DisplayLimit);
        return centre.Y - ((centre.Y - window.Y) / factor) < low
            || centre.Y + ((window.Top - centre.Y) / factor) > high;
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
    /// where it stands. Set to what it already is, it moves nothing: a
    /// session shown again is told its limit anew.
    /// </summary>
    public void SetLimitedView(bool limited)
    {
        bool heldAgain = limited && !View.LimitedView;
        View.LimitedView = limited;
        if (heldAgain)
        {
            _tradersPrices = null;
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
        KeepOrFitPrices();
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
        RectF limit = View.DisplayLimit;
        bool followed = View.SyncGeometry(plotArea, displayLimit);

        // The same bars spread over another width are as many as they
        // were, to a rounding. A plot too narrow for them has let some go.
        if (followed && Math.Abs(View.DrawingSpaceWindow().Width - inView) > View.Pitch / 2f)
        {
            FitPrices();
        }
        else if (_tradersPrices is not null && (limit.Y != displayLimit.Y || limit.Height != displayLimit.Height))
        {
            // The view counts its prices from the limit's, so a limit a
            // new bar has moved would move the prices set by hand.
            FollowPrices();
            followed = true;
        }

        return followed;
    }
}
