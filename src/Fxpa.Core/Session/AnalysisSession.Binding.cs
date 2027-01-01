using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;

namespace Fxpa.Core.Session;

/// <summary>
/// How a session's data changed. The source distinguishes the initial
/// update from the later ones and fits the drawing space on the initial
/// one. A change of period is a later update that owes a fit as well,
/// because here it replaces the series. A tick is the replay's: the
/// series grows or its newest bar changes, and no fit is owed.
/// </summary>
public enum DataUpdateKind
{
    Initial,
    Later,
    Tick,
}

/// <summary>
/// What the chart host shows for a session: the session's price bars, the
/// indicators' series in their own panes and the panes' layout. The host
/// binds this; it owns no session arithmetic. The initial flag says the
/// session's view was still owed its fit when the binding was made.
/// </summary>
public sealed record SessionBinding(
    IReadOnlyList<Bar> Bars,
    IReadOnlyList<OverlaySeries> Overlays,
    IReadOnlyList<PaneLayout> Panes,
    bool Initial);

/// <summary>
/// The session's binding rule: what the host shows, and the fit the
/// session owes its view when its data arrives or its period changes.
/// </summary>
public sealed partial class AnalysisSession
{
    private bool _fitOwed = true;
    private readonly Handlers<Action<AnalysisSession, DataUpdateKind>> _dataUpdated = new();

    /// <summary>Raised when the session's data changes.</summary>
    public event Action<AnalysisSession, DataUpdateKind>? DataUpdated
    {
        add
        {
            if (value is not null)
            {
                _dataUpdated.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _dataUpdated.Remove(value);
            }
        }
    }

    /// <summary>
    /// What the chart host shows for this session: the price bars, the
    /// indicators' series in their own panes and the panes' layout.
    /// </summary>
    public SessionBinding Bind(int hostHeight)
    {
        var overlays = new List<OverlaySeries>();
        foreach (SessionPane pane in _panes)
        {
            foreach (SessionIndicator indicator in pane.Indicators)
            {
                foreach (IndicatorOutput output in indicator.Outputs)
                {
                    overlays.Add(new OverlaySeries(output.Identity, output.Values, pane.Key, output.Colour));
                }
            }
        }

        // The fit stays owed through any number of bindings: a host binds
        // again when its size changes, and that can be before it has
        // painted once.
        return new SessionBinding(_bars, overlays, PaneLayouts(hostHeight), _fitOwed);
    }

    /// <summary>
    /// Fits the session's view when a fit is owed - the data has arrived,
    /// or the period has changed, and no host has fitted the view since.
    /// The host calls this with the geometry the painter built; the answer
    /// is whether the view was fitted. The fit is the series' own: a
    /// binding of bars the session has since replaced, by a reload or a
    /// change of period, was painted with those bars and cannot spend it.
    /// A view that was following the replay is brought to the new newest
    /// bar here as well, at the scale it has, and answers the same way.
    /// A replay that has just started, or whose period has just changed,
    /// on bars drawn narrower than their natural width is first zoomed
    /// in, by the zoom's own step, until they are at least that wide: a
    /// bar a pixel wide cannot be watched as it forms.
    /// </summary>
    public bool ApplyFit(SessionBinding binding)
    {
        if (!ReferenceEquals(binding.Bars, _bars))
        {
            return false;
        }

        bool moved = false;

        // A fit rests a long series at a pixel a bar, and a replay is
        // watched at its newest bar.
        _readableOwed = _readableOwed || (_fitOwed && _replay is { IsActive: true });
        if (_fitOwed)
        {
            _fitOwed = false;
            _followOwed = _readableOwed;
            FitView();
            moved = true;
        }

        if (_followOwed)
        {
            _followOwed = false;
            if (_readableOwed)
            {
                _readableOwed = false;
                _tradersPrices = null;
                while (View.ViewZoom < 1f)
                {
                    View.Zoom(default, 2f);
                }
            }

            View.EndAtTheLimit();
            FollowPrices();
            moved = true;
        }
        else if (_settleOwed)
        {
            // The history a stopped replay gives back is held to its
            // limit and its prices are fitted, where the view stands.
            DragView(default, free: false);
            moved = true;
        }

        _settleOwed = false;
        return moved;
    }

    /// <summary>
    /// The session's fit, which the chart's "Fit screen" runs as well: the
    /// drawing space to the plot, then the series' end into view where the
    /// plot cannot hold the series, then the prices to the bars in view.
    /// It is where the source's chart rests after its fit, with its scroll
    /// to the end on.
    /// </summary>
    public void FitView()
    {
        View.FitToScreen(horizontal: true, vertical: true);
        View.ScrollToEnd();
        FitPrices();
    }

    /// <summary>
    /// Scales the prices to the bars the plot shows: their range by the
    /// rule the display limit is built with, widened to take in a
    /// retracement or a text that stands among them, and a segment as
    /// far as the plot shows it across, none of them past the prices
    /// the display limit has. With no bar in view
    /// the vertical scale stays as it is. The fit ends with this, and so
    /// does each of the session's moves that changes the bars in view, as
    /// the source ends each step of its wheel and of a drag.
    /// </summary>
    public void FitPrices()
    {
        _tradersPrices = null;
        RectF limit = View.DisplayLimit;
        RectF window = View.DrawingSpaceWindow();
        float left = Math.Max(window.X, limit.X);
        float right = Math.Min(window.Right, limit.Right);

        // The source counts a stretch's bars from the bar at its left edge
        // up to, and not including, the bar at its right edge. A view that
        // ends at the newest bar counts through it: the window's right
        // edge can round one bar short of the limit's.
        int first = (int)(left / View.Pitch);
        int end = View.EndsAtTheLimit ? _bars.Count : (int)(right / View.Pitch);
        if (!ChartScale.TryPriceRange(_bars, first, end, out float low, out float high))
        {
            return;
        }

        foreach (DrawingPlacement placement in Drawings.Placements())
        {
            // The source asks each drawing for the rectangle of its points.
            // A horizontal and a vertical line have one point and answer
            // with none. An endless line's is not taken: the source's
            // reaches to the edges of the whole drawing space.
            bool counted = placement.Kind is DrawingKind.Segment
                or DrawingKind.FibonacciRetracement or DrawingKind.Text;
            if (placement.Building || !counted)
            {
                continue;
            }

            float fromX = float.MaxValue;
            float toX = float.MinValue;
            float fromY = float.MaxValue;
            float toY = float.MinValue;
            foreach (Pt point in placement.Points)
            {
                fromX = Math.Min(fromX, point.X);
                toX = Math.Max(toX, point.X);
                fromY = Math.Min(fromY, point.Y);
                toY = Math.Max(toY, point.Y);
            }

            if (placement.Kind == DrawingKind.Segment && placement.Points.Count == 2)
            {
                // The source takes the segment's whole rectangle. An end
                // beyond the plot's side is not in view, and one among
                // bars a replay has yet to play can lie at prices the
                // chart has no bar for: room made for it is empty plot.
                (fromY, toY) = PricesAcross(placement.Points[0], placement.Points[1], window.X, window.Right);
            }

            bool among = left < toX && fromX < right && limit.Y < toY && fromY < limit.Top;
            if (among)
            {
                // The source follows a drawing to any price. Here it is
                // followed as far as the chart has bars for: past them
                // the candles are squeezed to make room for it, and a
                // line that comes into view makes the whole scale jump.
                low = Math.Min(low, Math.Max(fromY, limit.Y));
                high = Math.Max(high, Math.Min(toY, limit.Top));
            }
        }

        View.FitToScreen(horizontal: false, vertical: true, new RectF(left, low, right - left, high - low));
    }

    /// <summary>
    /// The fit of the prices where a bar a replay played moved the view
    /// or the display limit under it. Prices the trader zoomed to
    /// themselves are put back as they were set, until a replay's newest bar
    /// in view is no longer wholly inside them: the bar the trader is watching
    /// form is never left off the plot.
    /// </summary>
    private void FollowPrices()
    {
        if (_tradersPrices is not { } prices)
        {
            FitPrices();
            return;
        }

        RectF window = View.DrawingSpaceWindow();
        View.FitToScreen(
            horizontal: false,
            vertical: true,
            new RectF(window.X, prices.Low, window.Width, prices.High - prices.Low));

        if (_replay is { IsActive: true } && _bars.Count > 0)
        {
            Bar newest = _bars[_bars.Count - 1];
            float across = (_bars.Count - 0.5f) * View.Pitch;
            bool inView = across >= window.X && across <= window.Right;
            if (inView && ((float)newest.High > prices.High || (float)newest.Low < prices.Low))
            {
                FitPrices();
            }
        }
    }

    /// <summary>
    /// The lowest and the highest price a segment has between two places
    /// across.
    /// </summary>
    private static (float Low, float High) PricesAcross(Pt one, Pt other, float from, float to)
    {
        float run = other.X - one.X;
        if (run == 0f)
        {
            return (Math.Min(one.Y, other.Y), Math.Max(one.Y, other.Y));
        }

        float start = Math.Min(one.X, other.X);
        float end = Math.Max(one.X, other.X);
        float PriceAt(float across) => one.Y + (other.Y - one.Y) * (Math.Clamp(across, start, end) - one.X) / run;
        float first = PriceAt(from);
        float last = PriceAt(to);
        return (Math.Min(first, last), Math.Max(first, last));
    }

    /// <summary>
    /// Announces the data update to the handlers holding the announcement.
    /// </summary>
    private void RaiseDataUpdated(DataUpdateKind kind)
    {
        foreach (Action<AnalysisSession, DataUpdateKind> handler in _dataUpdated.All)
        {
            handler(this, kind);
        }
    }
}
