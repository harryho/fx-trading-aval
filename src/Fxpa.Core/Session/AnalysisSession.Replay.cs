using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Trading;

namespace Fxpa.Core.Session;

/// <summary>
/// The session's side of its replay: the price it quotes, where a replay
/// starts, and the bars it draws while one is under way.
/// </summary>
public sealed partial class AnalysisSession
{
    private SessionReplay? _replay;
    private bool _followOwed;
    private bool _readableOwed;

    /// <summary>The replay of this session's history: the one home of its state.</summary>
    public SessionReplay Replay => _replay ??= new SessionReplay(this);

    /// <summary>
    /// The session's price now: the replay's last tick while one is
    /// under way, and otherwise the close of the history's newest bar.
    /// The charted price is the bid, and the ask stands the symbol's
    /// spread above it. A session with no bars has no price.
    /// </summary>
    public Quote? Quote
    {
        get
        {
            if (_replay?.Quote is { } played)
            {
                return played;
            }

            if (_sourceBars.Count == 0)
            {
                return null;
            }

            Bar newest = _sourceBars[_sourceBars.Count - 1];
            return new Quote(newest.Time, newest.Close, Math.Round(newest.Close + Instruments.Spread(Symbol), 10));
        }
    }

    /// <summary>The bars the period is bucketed from: those played so far while a replay is under way.</summary>
    private IReadOnlyList<Bar> Feedstock => _replay?.Revealed ?? _sourceBars;

    /// <summary>A copy of the loaded history, for a replay to play.</summary>
    internal IReadOnlyList<Bar> HistoryToReplay() => _sourceBars.ToArray();

    /// <summary>
    /// How many of the history's bars a new replay shows before it plays
    /// anything. A view scrolled back from the newest bar is the
    /// trader's choice of a start: the replay shows the bars up to the
    /// plot's right edge and plays the ones that were ahead of it. A
    /// view that shows the newest bar has nothing ahead of it, and the
    /// replay starts at the first bar of the history's last day - half
    /// way through a history of a single day.
    /// </summary>
    internal int ReplayStart()
    {
        if (!View.EndsAtTheLimit)
        {
            RectF window = View.DrawingSpaceWindow();
            int shown = (int)(Math.Min(window.Right, View.DisplayLimit.Right) / View.Pitch);
            if (shown >= 1 && shown < _bars.Count)
            {
                DateTime ahead = _bars[shown].Time;
                int count = 0;
                while (count < _sourceBars.Count && _sourceBars[count].Time < ahead)
                {
                    count++;
                }

                return count;
            }
        }

        DateTime lastDay = _sourceBars[_sourceBars.Count - 1].Time.Date;
        int first = _sourceBars.Count - 1;
        while (first > 0 && _sourceBars[first - 1].Time.Date == lastDay)
        {
            first--;
        }

        return first > 0 ? first : Math.Max(1, _sourceBars.Count / 2);
    }

    /// <summary>
    /// Draws the bars the replay now shows, or the whole history once it
    /// has stopped. A view that ended at the newest bar is owed the new
    /// newest bar, and so is the view of a replay that has just started,
    /// restarted or stopped; a view scrolled back is left where it is.
    /// A replay that has just started is owed bars wide enough to read
    /// as well.
    /// </summary>
    internal void ShowReplay(bool follow, bool readable = false)
    {
        _followOwed = _followOwed || follow || View.EndsAtTheLimit;
        _readableOwed = _readableOwed || readable;
        _bars = IntervalBucketer.Bucket(Feedstock, Period);
        RecomputeIndicators();
        RaiseDataUpdated(DataUpdateKind.Tick);
    }
}
