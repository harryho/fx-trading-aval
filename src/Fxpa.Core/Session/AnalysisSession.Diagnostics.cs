using System.Collections.Generic;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// The workspace's self-description. The failure belongs to the session
/// that hit it, so a snapshot never carries another session's failure.
/// </summary>
public sealed partial class AnalysisSession
{
    private WorkspaceFailure? _failure;

    /// <summary>
    /// What the workspace holds: the session's symbol, its time period,
    /// its indicator set, the scheme in force and the last failure.
    /// </summary>
    public WorkspaceSnapshot Snapshot()
    {
        var indicators = new List<string>(_indicators.Count);
        foreach (SessionIndicator indicator in _indicators)
        {
            indicators.Add(indicator.Name);
        }

        return new WorkspaceSnapshot(Symbol, Period, indicators, View.Scheme, _failure)
        {
            ArmedTool = Drawings.ArmedTool,
            ArmRefusal = Drawings.ArmRefusal,
            Drawings = Drawings.Count,
            SelectedDrawings = Drawings.SelectedCount,
            Bars = _bars.Count,
            Replay = Replay.Place,
            Orders = Orders.Describe(),
            LastOrderAct = _note?.Text ?? "none",
        };
    }

    /// <summary>
    /// Records the failure the workspace hit: a failed indicator
    /// computation or a failed data load.
    /// </summary>
    public void RecordFailure(string kind, string detail)
    {
        _failure = new WorkspaceFailure(kind, detail);
    }
}
