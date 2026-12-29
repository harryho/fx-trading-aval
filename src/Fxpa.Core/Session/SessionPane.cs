using System.Collections.Generic;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// One pane of a session: the indicators drawn in it, the name it is drawn
/// with and the mode its right-drag uses. A pane wants a quarter of the
/// host's height - the session gives it less when the panes together
/// would take more than their share - and shares the main pane's
/// horizontal axis only.
/// </summary>
public sealed class SessionPane
{
    private readonly List<SessionIndicator> _indicators = new();

    public SessionPane(string key, string name)
    {
        Key = key;
        Name = name;
        RightDragMode = PaneRightDragMode.HorizontalZoom;
    }

    /// <summary>
    /// The key the session's series group under. The key is the pane's own
    /// identity, never its position, so a pane that goes away does not hand
    /// its key to the pane that comes next.
    /// </summary>
    public string Key { get; }

    /// <summary>The name the pane is drawn with: the indicator's own.</summary>
    public string Name { get; }

    /// <summary>What the pane's right-drag does.</summary>
    public PaneRightDragMode RightDragMode { get; }

    /// <summary>
    /// The divisor the host's height is divided by: a quarter of it, as
    /// the source's own new pane is a quarter of the control's height.
    /// </summary>
    public int HeightDivisor { get; } = 4;

    /// <summary>
    /// The part of the host's height the trader gave the pane by dragging
    /// its bar, or none while the pane has its quarter.
    /// </summary>
    public double? Share { get; internal set; }

    /// <summary>
    /// The height the pane wants in the host: its quarter, or the share
    /// the trader gave it.
    /// </summary>
    public int Height(int hostHeight)
        => Share is { } share ? (int)Math.Round(share * hostHeight) : hostHeight / HeightDivisor;

    /// <summary>The indicators drawn in the pane.</summary>
    public IReadOnlyList<SessionIndicator> Indicators => _indicators;

    internal void Add(SessionIndicator indicator) => _indicators.Add(indicator);

    internal bool Remove(SessionIndicator indicator) => _indicators.Remove(indicator);
}
