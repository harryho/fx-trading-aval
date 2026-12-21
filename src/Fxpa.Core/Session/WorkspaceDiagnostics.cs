using System.Collections.Generic;
using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// One failure the workspace hit: what failed and why. It is structured,
/// not a formatted line.
/// </summary>
public sealed record WorkspaceFailure(string Kind, string Detail);

/// <summary>
/// What the workspace holds: the session's symbol, its time period, its
/// indicator set, the scheme in force and the last failure it hit. It is
/// a snapshot of state, not a stream, and nothing it holds leaves the
/// machine.
/// </summary>
public sealed record WorkspaceSnapshot(
    Symbol Symbol,
    Interval Period,
    IReadOnlyList<string> Indicators,
    AppearanceScheme Scheme,
    WorkspaceFailure? LastFailure)
{
    /// <summary>
    /// The last failure, or the explicit "none" when there has been none.
    /// </summary>
    public string LastFailureText => LastFailure is null ? "none" : LastFailure.Kind + ": " + LastFailure.Detail;
}

/// <summary>
/// The workspace's diagnostics surface. It publishes a snapshot of what the
/// workspace holds and holds nothing else: no sink, no level, no
/// persistence and no stream. Nothing it publishes leaves the machine.
/// </summary>
public sealed class WorkspaceDiagnostics
{
    private readonly AnalysisSession _session;

    public WorkspaceDiagnostics(AnalysisSession session)
    {
        _session = session;
    }

    /// <summary>Publishes the snapshot of what the workspace holds.</summary>
    public WorkspaceSnapshot Publish() => _session.Snapshot();
}
