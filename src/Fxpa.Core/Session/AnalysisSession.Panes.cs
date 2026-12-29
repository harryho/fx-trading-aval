using System.Collections.Generic;
using System.Globalization;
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
        var layouts = new List<PaneLayout>(_panes.Count);
        foreach (SessionPane pane in _panes)
        {
            // A pane takes the height it wants while the panes fit their
            // share of the host; past that they split the share equally.
            // It always has a row: the surface builder refuses a pane
            // with no height.
            int share = hostHeight / PaneShareDivisor / _panes.Count;
            int height = Math.Max(1, Math.Min(pane.Height(hostHeight), share));
            layouts.Add(new PaneLayout(pane.Key, pane.Name, height, pane.RightDragMode));
        }

        return layouts;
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
