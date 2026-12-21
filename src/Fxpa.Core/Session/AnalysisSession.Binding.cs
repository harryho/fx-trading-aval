using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;

namespace Fxpa.Core.Session;

/// <summary>
/// How a session's data changed. The source distinguishes the initial
/// update from the later ones, and only the initial one re-fits the
/// drawing space.
/// </summary>
public enum DataUpdateKind
{
    Initial,
    Later,
}

/// <summary>
/// What the chart host shows for a session: the session's price bars, the
/// indicators' series in their own panes and the panes' layout. The host
/// binds this; it owns no session arithmetic.
/// </summary>
public sealed record SessionBinding(
    IReadOnlyList<Bar> Bars,
    IReadOnlyList<OverlaySeries> Overlays,
    IReadOnlyList<PaneLayout> Panes,
    bool Initial);

/// <summary>
/// The session's binding rule: what the host shows, and the fit that
/// rides the source's own initial update.
/// </summary>
public sealed partial class AnalysisSession
{
    private bool _initialBind = true;
    private readonly Handlers<Action<AnalysisSession, DataUpdateKind>> _dataUpdated = new();

    /// <summary>Raised when the session's data changes.</summary>
    public event Action<AnalysisSession, DataUpdateKind>? DataUpdated
    {
        add
        {
            if (value is not null)
            {
                _dataUpdated.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _dataUpdated.Remove(value);
            }
        }
    }

    /// <summary>
    /// What the chart host shows for this session: the price bars, the
    /// indicators' series in their own panes and the panes' layout.
    /// </summary>
    public SessionBinding Bind(int hostHeight)
    {
        var overlays = new List<OverlaySeries>();
        foreach (SessionPane pane in _panes)
        {
            foreach (SessionIndicator indicator in pane.Indicators)
            {
                foreach (IndicatorOutput output in indicator.Outputs)
                {
                    overlays.Add(new OverlaySeries(output.Identity, output.Values, pane.Key, output.Colour));
                }
            }
        }

        var binding = new SessionBinding(_bars, overlays, PaneLayouts(hostHeight), _initialBind);
        _initialBind = false;
        return binding;
    }

    /// <summary>
    /// Fits the session's view to the drawing space. The source fits when
    /// the session's data first arrives and only then, so the fit rides
    /// the binding's own initial flag.
    /// </summary>
    public void ApplyFit(SessionBinding binding)
    {
        if (!binding.Initial)
        {
            return;
        }

        View.FitToScreen(horizontal: true, vertical: true);
    }

    /// <summary>
    /// Announces the data update to the handlers holding the announcement.
    /// The core resolves no call by name: the handlers are the ones this
    /// session holds.
    /// </summary>
    private void RaiseDataUpdated(DataUpdateKind kind)
    {
        foreach (Action<AnalysisSession, DataUpdateKind> handler in _dataUpdated.All)
        {
            handler(this, kind);
        }
    }
}
