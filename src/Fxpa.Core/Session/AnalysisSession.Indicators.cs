using System;
using System.Collections.Generic;
using Fxpa.Core.Indicators;

namespace Fxpa.Core.Session;

/// <summary>
/// The session's indicator set: an indicator is computed before it joins,
/// the joining and the leaving are announced, and a removed indicator
/// leaves no series behind.
/// </summary>
public sealed partial class AnalysisSession
{
    private readonly List<SessionIndicator> _indicators = new();
    private readonly Handlers<Action<AnalysisSession, SessionIndicator>> _indicatorAdded = new();
    private readonly Handlers<Action<AnalysisSession, SessionIndicator>> _indicatorRemoved = new();

    /// <summary>The indicators on this session, in the order they joined.</summary>
    public IReadOnlyList<SessionIndicator> Indicators => _indicators;

    /// <summary>
    /// The series the session's indicators produce: one per result set, in
    /// the order the indicators joined.
    /// </summary>
    public IReadOnlyList<IndicatorOutput> Series
    {
        get
        {
            var series = new List<IndicatorOutput>();
            foreach (SessionIndicator indicator in _indicators)
            {
                series.AddRange(indicator.Outputs);
            }

            return series;
        }
    }

    /// <summary>Raised when an indicator joins the session.</summary>
    public event Action<AnalysisSession, SessionIndicator>? IndicatorAdded
    {
        add
        {
            if (value is not null)
            {
                _indicatorAdded.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _indicatorRemoved.Remove(value);
            }
        }
    }

    /// <summary>Raised when an indicator leaves the session.</summary>
    public event Action<AnalysisSession, SessionIndicator>? IndicatorRemoved
    {
        add
        {
            if (value is not null)
            {
                _indicatorRemoved.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _indicatorRemoved.Remove(value);
            }
        }
    }

    /// <summary>
    /// Adds an indicator to the session. The indicator is computed first,
    /// so a failed computation never leaves a half-added indicator behind.
    /// </summary>
    public SessionIndicator AddIndicator(Indicator indicator)
    {
        indicator.Initialize(new SessionDataProvider(this));
        indicator.Calculate();

        var sessionIndicator = new SessionIndicator(this, indicator);
        _indicators.Add(sessionIndicator);
        RaiseIndicatorAdded(sessionIndicator);
        return sessionIndicator;
    }

    /// <summary>
    /// Removes an indicator from the session and announces the removal.
    /// </summary>
    public bool RemoveIndicator(SessionIndicator indicator)
    {
        if (!_indicators.Remove(indicator))
        {
            return false;
        }

        RaiseIndicatorRemoved(indicator);
        return true;
    }

    /// <summary>
    /// Announces the joining indicator to the handlers holding the
    /// announcement. The core resolves no call by name: the handlers are the
    /// ones this session holds.
    /// </summary>
    private void RaiseIndicatorAdded(SessionIndicator indicator)
    {
        foreach (Action<AnalysisSession, SessionIndicator> handler in _indicatorAdded.All)
        {
            handler(this, indicator);
        }
    }

    /// <summary>
    /// Announces the leaving indicator to the handlers holding the
    /// announcement.
    /// </summary>
    private void RaiseIndicatorRemoved(SessionIndicator indicator)
    {
        foreach (Action<AnalysisSession, SessionIndicator> handler in _indicatorRemoved.All)
        {
            handler(this, indicator);
        }
    }
}
