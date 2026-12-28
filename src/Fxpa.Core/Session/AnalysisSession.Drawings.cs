using Fxpa.Core.Drawings;

namespace Fxpa.Core.Session;

public sealed partial class AnalysisSession
{
    private DrawingSet? _drawings;

    /// <summary>
    /// The drawings this session owns, the tool being built and the
    /// selection: the one home of each. They belong to the price pane and
    /// last as long as the session; nothing saves them.
    /// </summary>
    public DrawingSet Drawings => _drawings ??= new DrawingSet(this);
}
