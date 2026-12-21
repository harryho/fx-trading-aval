using Fxpa.Core.Charting;

namespace Fxpa.Core.Session;

/// <summary>
/// An analysis session: one symbol, its time period, its indicators and the
/// chart state it owns. The symbol alone decides the session's identity, so
/// two sessions for the same symbol are the same session. The surfaces read
/// and write this model and own no session arithmetic of their own.
/// </summary>
public sealed class AnalysisSession
{
    public AnalysisSession(Symbol symbol)
    {
        Symbol = symbol;
    }

    public Symbol Symbol { get; }

    /// <summary>
    /// The chart state this session owns: its pan, its zoom, its scheme and
    /// its crosshair. The chart host reads and writes this instance; it keeps
    /// no copy of its own.
    /// </summary>
    public ChartViewState View { get; } = new();
}
