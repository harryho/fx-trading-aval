using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;

namespace Fxpa.Core.Session;

/// <summary>
/// One failure the workspace hit: what failed and why. It is structured,
/// not a formatted line.
/// </summary>
public sealed record WorkspaceFailure(string Kind, string Detail)
{
    /// <summary>A history that could not be loaded: the session's state while it has no bars.</summary>
    public const string DataLoad = "failed data load";

    /// <summary>A file of bars the trader chose that could not be charted.</summary>
    public const string FileOpen = "failed file open";

    /// <summary>A file of bars the trader asked for that could not be written.</summary>
    public const string FileWrite = "failed file write";

    /// <summary>A chart the trader asked to close that stayed open.</summary>
    public const string ChartClose = "failed chart close";

    /// <summary>A bundled history that was not loaded over a replay's orders.</summary>
    public const string HistoryLoad = "failed history load";

    /// <summary>
    /// The failure as one sentence for the trader: what failed, then why.
    /// </summary>
    public string Sentence
        => (Kind.Length == 0 ? Kind : char.ToUpperInvariant(Kind[0]) + Kind.Substring(1)) + ": " + Detail;
}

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

    /// <summary>Whether the trader has read the last failure, so that the status bar tells it no longer.</summary>
    public bool FailureRead { get; init; }

    public WorkspaceFailure? ToldFailure => FailureRead ? null : LastFailure;

    public DrawingKind? ArmedTool { get; init; }

    /// <summary>Why the last attempt to arm a tool was refused, or none.</summary>
    public string? ArmRefusal { get; init; }

    public int Drawings { get; init; }

    public int SelectedDrawings { get; init; }

    /// <summary>How many bars the session draws at its period.</summary>
    public int Bars { get; init; }

    /// <summary>The replay's state, place and speed, or the explicit "off".</summary>
    public string Replay { get; init; } = "off";

    /// <summary>The simulated orders: how many are open and closed and their net result, or the explicit "none".</summary>
    public string Orders { get; init; } = "none";

    /// <summary>What the last act on an order did, or why it was refused, or the explicit "none".</summary>
    public string LastOrderAct { get; init; } = "none";

    /// <summary>
    /// The armed tool, or the explicit "none" - with the reason, when the
    /// last attempt to arm one was refused.
    /// </summary>
    public string ArmedToolText => ArmedTool is not null
        ? ArmedTool.Value.ToString()
        : ArmRefusal is null ? "none" : "none (refused: " + ArmRefusal + ")";

    /// <summary>
    /// The snapshot as labelled lines, for a reader who wants to know what
    /// the workspace holds: a trader reporting a fault, or a test.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> Describe() => new[]
    {
        new KeyValuePair<string, string>("session", Symbol + " · " + Period),
        new KeyValuePair<string, string>("bars", Bars.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        new KeyValuePair<string, string>("indicators", Indicators.Count == 0 ? "none" : string.Join(", ", Indicators)),
        new KeyValuePair<string, string>("scheme", Scheme.ToString()),
        new KeyValuePair<string, string>("last failure", LastFailureText),
        new KeyValuePair<string, string>("tool", ArmedToolText),
        new KeyValuePair<string, string>("drawings", Drawings + " (" + SelectedDrawings + " selected)"),
        new KeyValuePair<string, string>("replay", Replay),
        new KeyValuePair<string, string>("orders", Orders),
        new KeyValuePair<string, string>("last order act", LastOrderAct),
    };

    /// <summary>The same lines as one, each "label: value".</summary>
    public string DescribeOnOneLine()
    {
        var parts = new List<string>();
        foreach (KeyValuePair<string, string> line in Describe())
        {
            parts.Add(line.Key + ": " + line.Value);
        }

        return string.Join(" · ", parts);
    }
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
