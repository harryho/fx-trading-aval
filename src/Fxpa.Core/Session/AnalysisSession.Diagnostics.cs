using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Logging;

namespace Fxpa.Core.Session;

/// <summary>
/// The workspace's self-description. The failure belongs to the session
/// that hit it, so a snapshot never carries another session's failure.
/// </summary>
public sealed partial class AnalysisSession
{
    private WorkspaceFailure? _failure;
    private bool _failureRead;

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
            FailureRead = _failureRead,
        };
    }

    /// <summary>
    /// Records the failure the workspace hit: a failed indicator
    /// computation or a failed data load.
    /// </summary>
    public void RecordFailure(string kind, string detail)
    {
        _failure = new WorkspaceFailure(kind, detail);
        _failureRead = false;
    }

    /// <summary>A history that could not be loaded is told no longer once bars are loaded.</summary>
    private void ClearFailedLoad()
    {
        if (_sourceBars.Count > 0 && _failure?.Kind == WorkspaceFailure.DataLoad)
        {
            _failure = null;
            _failureRead = false;
        }
    }

    /// <summary>
    /// The trader has read the last failure. A failure that happened -
    /// a fault nobody caught, a computation, a file that could not be
    /// opened or written - is told no longer once read; a failure that
    /// is the session's state - a history that could not be loaded -
    /// stays told while it is true. The diagnostics keep both. The
    /// answer is whether anything changed.
    /// </summary>
    public bool AcknowledgeFailure()
    {
        if (_failure is null || _failureRead || _failure.Kind == WorkspaceFailure.DataLoad)
        {
            return false;
        }

        _failureRead = true;
        return true;
    }
}
