using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// The session's pane set: a pane is appended in the order its indicator
/// was added and is named for that indicator, and the pane goes away with
/// the last series that leaves it.
/// </summary>
public sealed partial class AnalysisSession
{
    private readonly List<SessionPane> _panes = new();
    private long _nextPaneKey;

    /// <summary>
    /// The session's panes, in the order they were created.
    /// </summary>
    public IReadOnlyList<SessionPane> Panes => _panes;

    /// <summary>
    /// The divisor of the host's height the indicator panes share between
    /// them: half of it, so the price pane keeps the other half whatever
    /// their number.
    /// </summary>
    public const int PaneShareDivisor = 2;

    /// <summary>
    /// The session's panes as the drawing's layout: the key the session's
    /// series group under, the name each pane is drawn with, its height
    /// and the mode its right-drag uses.
    /// </summary>
    public IReadOnlyList<PaneLayout> PaneLayouts(int hostHeight)
    {
        int[] heights = PaneHeights(hostHeight);
        var layouts = new List<PaneLayout>(_panes.Count);
        for (int i = 0; i < _panes.Count; i++)
        {
            SessionPane pane = _panes[i];
            layouts.Add(new PaneLayout(pane.Key, pane.Name, heights[i], pane.RightDragMode));
        }

        return layouts;
    }

    /// <summary>
    /// Moves the bar above a pane to a row of the host, as a drag on it
    /// does: the pane under the bar and the pane over it - the price pane,
    /// for the first bar - trade the height between them, and no other
    /// pane moves. Neither is left less than its least height. From then
    /// on every pane keeps the share of the host it has. Returns whether
    /// anything moved.
    /// </summary>
    public bool MoveSplitter(string paneKey, int toRow, int hostHeight)
    {
        int index = _panes.FindIndex(pane => pane.Key == paneKey);
        if (index < 0 || hostHeight <= 0)
        {
            return false;
        }

        int[] heights = PaneHeights(hostHeight);
        int top = hostHeight;
        for (int i = index; i < heights.Length; i++)
        {
            top -= heights[i];
        }

        int above = index == 0 ? hostHeight - heights.Sum() : heights[index - 1];
        int leastAbove = index == 0 ? PaneSplitters.LeastPricePane : PaneSplitters.LeastPane;
        int grow = Math.Clamp(
            top - toRow,
            Math.Min(0, PaneSplitters.LeastPane - heights[index]),
            Math.Max(0, above - leastAbove));
        if (grow == 0)
        {
            return false;
        }

        heights[index] += grow;
        if (index > 0)
        {
            heights[index - 1] -= grow;
        }

        for (int i = 0; i < _panes.Count; i++)
        {
            _panes[i].Share = (double)heights[i] / hostHeight;
        }

        return true;
    }

    /// <summary>
    /// The share of the host an indicator's pane was given by hand, where
    /// the indicator is the first in its pane and the pane was given one.
    /// </summary>
    public double? PaneShareOf(SessionIndicator indicator)
    {
        foreach (SessionPane pane in _panes)
        {
            if (pane.Indicators.Count > 0 && ReferenceEquals(pane.Indicators[0], indicator))
            {
                return pane.Share;
            }
        }

        return null;
    }

    /// <summary>
    /// Gives an indicator's pane a share of the host, as a drag left it
    /// in an earlier run. A share that leaves no room is not taken.
    /// </summary>
    public bool SetPaneShare(SessionIndicator indicator, double share)
    {
        if (!(share > 0 && share < 1))
        {
            return false;
        }

        foreach (SessionPane pane in _panes)
        {
            if (pane.Indicators.Count > 0 && ReferenceEquals(pane.Indicators[0], indicator))
            {
                pane.Share = share;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives every pane its own quarter again, as before any drag.
    /// Returns whether any pane had been given a share.
    /// </summary>
    public bool ResetPaneHeights()
    {
        bool any = false;
        foreach (SessionPane pane in _panes)
        {
            any |= pane.Share is not null;
            pane.Share = null;
        }

        return any;
    }

    private int[] PaneHeights(int hostHeight)
    {
        var heights = new int[_panes.Count];
        bool dragged = false;
        for (int i = 0; i < _panes.Count; i++)
        {
            SessionPane pane = _panes[i];
            if (pane.Share is not null)
            {
                dragged = true;
                heights[i] = Math.Max(1, pane.Height(hostHeight));
                continue;
            }

            // A pane takes the height it wants while the panes fit their
            // share of the host; past that they split the share equally.
            // It always has a row: the surface builder refuses a pane
            // with no height.
            int share = hostHeight / PaneShareDivisor / _panes.Count;
            heights[i] = Math.Max(1, Math.Min(pane.Height(hostHeight), share));
        }

        // Shares the trader set are kept in proportion when a pane added
        // since, or a smaller window, would leave the price pane too
        // little.
        int room = hostHeight - PaneSplitters.LeastPricePane;
        int total = heights.Sum();
        if (dragged && total > room && room > 0)
        {
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] = Math.Max(1, heights[i] * room / total);
            }
        }

        return heights;
    }

    /// <summary>
    /// The pane with that name, or none.
    /// </summary>
    public SessionPane? FindPane(string? name)
    {
        if (name is null)
        {
            return null;
        }

        foreach (SessionPane pane in _panes)
        {
            if (pane.Name == name)
            {
                return pane;
            }
        }

        return null;
    }

    /// <summary>
    /// Gives an indicator a pane of its own. The pane is named for the
    /// indicator and wants a quarter of the host's height. Its key is an
    /// ever-increasing identity, never its position: a pane that goes away
    /// must not hand its key to the next pane, or the two would share one.
    /// </summary>
    private SessionPane AddPane(SessionIndicator indicator)
    {
        var pane = new SessionPane(
            _nextPaneKey.ToString(CultureInfo.InvariantCulture),
            indicator.Name);
        _nextPaneKey++;
        pane.Add(indicator);
        _panes.Add(pane);
        return pane;
    }

    /// <summary>
    /// Takes an indicator out of its pane. The pane goes away with the
    /// last series that leaves it.
    /// </summary>
    private void RemoveFromPanes(SessionIndicator indicator)
    {
        for (int i = 0; i < _panes.Count; i++)
        {
            SessionPane pane = _panes[i];
            if (!pane.Remove(indicator))
            {
                continue;
            }

            if (pane.Indicators.Count == 0)
            {
                _panes.RemoveAt(i);
            }

            return;
        }
    }
}
