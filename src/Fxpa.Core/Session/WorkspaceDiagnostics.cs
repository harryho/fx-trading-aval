using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;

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

    /// <summary>The drawing tool being built, or none.</summary>
    public DrawingKind? ArmedTool { get; init; }

    /// <summary>Why the last attempt to arm a tool was refused, or none.</summary>
    public string? ArmRefusal { get; init; }

    /// <summary>How many drawings the session holds.</summary>
    public int Drawings { get; init; }

    /// <summary>How many of them are selected.</summary>
    public int SelectedDrawings { get; init; }

    /// <summary>
    /// The armed tool, or the explicit "none" - with the reason, when the
    /// last attempt to arm one was refused.
    /// </summary>
    public string ArmedToolText => ArmedTool is not null
        ? ArmedTool.Value.ToString()
        : ArmRefusal is null ? "none" : "none (refused: " + ArmRefusal + ")";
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
