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
    /// <summary>
    /// The room, in pixels, the chart keeps right of its newest bar
    /// while the chart shift is on: six bars at their natural width.
    /// </summary>
    public const float ChartShiftRoom = 48f;

    private SessionReplay? _replay;
    private bool _followOwed;
    private bool _readableOwed;
    private bool _settleOwed;
    private bool _pricesOwed;

    // The view a stopped replay left is the replay's and not the
    // trader's, until it is moved.
    private bool _viewIsAsStopLeftIt;

    // The prices the trader zoomed the plot to. They stand through every
    // drag and wheel step, a paint and a bar a replay plays inside them,
    // until a fit, the plot grows too narrow for its bars, other bars
    // come under the view, or a bar a replay plays in view leaves them.
    private (float Low, float High)? _tradersPrices;

    /// <summary>
    /// Drops the prices the trader zoomed to. A replay that goes back to
    /// its start shows bars that may lie far from them.
    /// </summary>
    internal void ForgetTradersPrices() => _tradersPrices = null;

    /// <summary>
    /// Whether the chart keeps room right of its newest bar, so the
    /// newest bar, the bar a replay is forming and the marks at it are
    /// not at the plot's very edge. One switch, with a replay under way
    /// and with none; the source's chart has no such room.
    /// </summary>
    public bool ChartShift { get; private set; } = true;

    public void SetChartShift(bool on)
    {
        ChartShift = on;
        KeepEndRoom();
    }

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
    /// anything. A view the trader has scrolled back from the newest bar
    /// is the trader's choice of a start: the replay shows the bars up to the
    /// plot's right edge and plays the ones that were ahead of it. A
    /// view that shows the newest bar has nothing ahead of it, and a
    /// view that stands where a stopped replay left it was not chosen:
    /// from either the replay starts at the first bar of the history's
    /// last day - half way through a history of a single day.
    /// </summary>
    internal int ReplayStart()
    {
        if (!View.EndsAtTheLimit && !_viewIsAsStopLeftIt)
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
    /// Gives the view the room the chart shift keeps, and takes it back
    /// when the shift is off. A view that ended at the newest bar is
    /// owed its new end.
    /// </summary>
    private void KeepEndRoom()
    {
        float room = ChartShift ? ChartShiftRoom : 0f;
        if (View.EndRoom == room)
        {
            return;
        }

        _followOwed = _followOwed || View.EndsAtTheLimit;
        View.EndRoom = room;
    }

    /// <summary>
    /// Draws the bars the replay now shows. A view that ended at the
    /// newest bar is owed the new newest bar, and so is the view of a
    /// replay that has just started or restarted; a view scrolled back
    /// is left where it is. A replay that has just started is owed bars
    /// wide enough to read as well.
    /// </summary>
    internal void ShowReplay(bool follow, bool readable = false)
    {
        _followOwed = _followOwed || follow || View.EndsAtTheLimit;
        _readableOwed = _readableOwed || readable;
        KeepEndRoom();
        _bars = IntervalBucketer.Bucket(Feedstock, Period);
        LetThePricesGoForTheFormingBar();
        RecomputeIndicators();
        RaiseDataUpdated(DataUpdateKind.Tick);
    }

    /// <summary>
    /// Lets prices zoomed to by hand go when the bar a replay is forming
    /// is in view, or the view is following it, and has left them: the
    /// bar the trader is watching is never off the plot. Only a bar
    /// played does this; a drag or a wheel step that leaves the bar off
    /// the prices is the trader's own look.
    /// </summary>
    private void LetThePricesGoForTheFormingBar()
    {
        if (_tradersPrices is not { } held || _bars.Count == 0)
        {
            return;
        }

        Bar forming = _bars[_bars.Count - 1];
        RectF window = View.DrawingSpaceWindow();
        float across = (_bars.Count - 0.5f) * View.Pitch;
        bool inView = _followOwed || (across >= window.X && across <= window.Right);
        if (inView && ((float)forming.High > held.High || (float)forming.Low < held.Low))
        {
            _tradersPrices = null;
            _pricesOwed = true;
        }
    }

    /// <summary>
    /// Draws the whole history again once the replay has stopped, with
    /// the view left where the replay stood: the bars the trader was
    /// watching and the marks of the orders just made stay in sight,
    /// and the bars the replay had not reached come in at their right.
    /// The next paint settles the view as a drag of no length would.
    /// The view is the replay's leaving and not a start the trader
    /// chose.
    /// </summary>
    internal void ShowTheHistoryWhereTheReplayStood()
    {
        _followOwed = false;
        _readableOwed = false;
        _settleOwed = true;
        _viewIsAsStopLeftIt = true;
        _tradersPrices = null;
        _bars = IntervalBucketer.Bucket(Feedstock, Period);
        RecomputeIndicators();
        RaiseDataUpdated(DataUpdateKind.Tick);
    }
}
