using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;

namespace Fxpa.Core.Session;

/// <summary>
/// An analysis session: one symbol, its time period, its indicators and the
/// chart state it owns. The symbol alone decides the session's identity, so
/// two sessions for the same symbol are the same session. The surfaces read
/// and write this model and own no session arithmetic of their own.
/// </summary>
public sealed partial class AnalysisSession
{
    private readonly List<Bar> _sourceBars = new();
    private IReadOnlyList<Bar> _bars = Array.Empty<Bar>();
    private readonly Handlers<Action<AnalysisSession, Interval>> _periodChanged = new();

    public AnalysisSession(Symbol symbol)
    {
        Symbol = symbol;
        View.EndRoom = ChartShiftRoom;
    }

    public Symbol Symbol { get; }

    /// <summary>
    /// The chart state this session owns: its pan, its zoom, its scheme and
    /// its crosshair. The chart host reads and writes this instance; it keeps
    /// no copy of its own.
    /// </summary>
    public ChartViewState View { get; } = new();

    /// <summary>
    /// The session's time period: one of the source's eight intervals. The
    /// shortest is the default. The source splits this across the data
    /// provider and a mirror flag on the session; the rewrite keeps one
    /// value here and announces every change.
    /// </summary>
    public Interval Period { get; private set; } = Interval.MIN1;

    /// <summary>The bars the session draws, re-bucketed to the period.</summary>
    public IReadOnlyList<Bar> Bars => _bars;

    /// <summary>Raised when the period changes, with the new interval.</summary>
    public event Action<AnalysisSession, Interval>? PeriodChanged
    {
        add
        {
            if (value is not null)
            {
                _periodChanged.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _periodChanged.Remove(value);
            }
        }
    }

    /// <summary>
    /// The bars the session is built from, at their own granularity. The
    /// session re-buckets them rather than re-reading them.
    /// </summary>
    public void LoadBars(IReadOnlyList<Bar> bars)
    {
        _replay?.Abandon();
        _sourceBars.Clear();
        _sourceBars.AddRange(bars);
        HistoryOwed = false;
        ClearFailedLoad();
        _bars = IntervalBucketer.Bucket(_sourceBars, Period);
        RecomputeIndicators();

        // The load is the source's initial update: the view is owed a fit.
        _fitOwed = true;
        RaiseDataUpdated(DataUpdateKind.Initial);
    }

    /// <summary>
    /// The file the session's bars were read from, or none for the
    /// bundled history.
    /// </summary>
    public string? FeedFile { get; private set; }

    /// <summary>
    /// The period of the bars the session is fed: a minute for the
    /// bundled history, and the file's own for bars from a file. The
    /// chart shows no shorter period, which the bars cannot be cut into.
    /// </summary>
    public Interval FeedPeriod { get; private set; } = Interval.MIN1;

    /// <summary>
    /// Whether the session is owed its bundled history: its bars were a
    /// file's, and the file has been let go.
    /// </summary>
    public bool HistoryOwed { get; private set; }

    /// <summary>
    /// Feeds the session bars read from a file, of the file's period, and
    /// charts them at that period.
    /// </summary>
    public void LoadFile(IReadOnlyList<Bar> bars, string file, Interval period)
    {
        FeedFile = file;
        FeedPeriod = period;
        if (Period != period)
        {
            Period = period;
            RaisePeriodChanged(period);
        }

        LoadBars(bars);
    }

    /// <summary>
    /// Lets the file the bars came from go: the chart is owed its bundled
    /// history the next time it is shown.
    /// </summary>
    public void ForgetFile()
    {
        if (FeedFile is null)
        {
            return;
        }

        FeedFile = null;
        FeedPeriod = Interval.MIN1;
        HistoryOwed = true;
    }

    /// <summary>Whether the chart can show a period: none shorter than its bars' own.</summary>
    public bool Shows(Interval interval) => AppConst.AppTimeSpans[interval] >= AppConst.AppTimeSpans[FeedPeriod];

    /// <summary>
    /// Changes the session's period. The bars are re-bucketed to the new
    /// period and the change is announced. A period shorter than the
    /// bars' own is not taken.
    /// </summary>
    public void SetPeriod(Interval interval)
    {
        if (!Shows(interval))
        {
            return;
        }

        Period = interval;
        _bars = IntervalBucketer.Bucket(Feedstock, interval);
        RecomputeIndicators();
        RaisePeriodChanged(interval);

        // The re-bucketed bars are a new series under the view the old
        // one was fitted to, so the view is owed a fit again.
        _fitOwed = true;
        RaiseDataUpdated(DataUpdateKind.Later);
    }

    /// <summary>
    /// Recomputes the session's indicators over the re-bucketed bars. The
    /// source's indicators refresh when the provider raises its values
    /// update; the rewrite has no such stream, so the period change
    /// recomputes them here - the same observable, reached the rewrite's way.
    /// </summary>
    private void RecomputeIndicators()
    {
        foreach (SessionIndicator indicator in _indicators)
        {
            try
            {
                indicator.Recompute();
            }
            catch (Exception failure)
            {
                // The failure is recorded, and the period change still stands.
                RecordFailure("indicator computation", failure.Message);
            }
        }
    }

    /// <summary>
    /// Announces the new period to the handlers holding the announcement.
    /// </summary>
    private void RaisePeriodChanged(Interval interval)
    {
        foreach (Action<AnalysisSession, Interval> handler in _periodChanged.All)
        {
            handler(this, interval);
        }
    }
}
