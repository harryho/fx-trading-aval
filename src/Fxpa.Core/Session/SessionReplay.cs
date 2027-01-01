using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Trading;

namespace Fxpa.Core.Session;

/// <summary>
/// A session's replay of its own history: whether one is under way,
/// whether it is playing, how fast, and how far it has come. It is the
/// one home of that state. It holds no clock: a host sends it a pulse
/// four times a second, and a pulse while playing plays as many ticks as
/// the speed asks for. A bar, to a step, a speed and the place, is the
/// chart's bar at the session's period, however many of the history's
/// bars it holds.
/// </summary>
public sealed class SessionReplay
{
    public const int PulsesPerSecond = 4;

    private readonly AnalysisSession _session;
    private readonly Handlers<Action<SessionReplay>> _changed = new();
    private ReplayFeed? _feed;
    private IReadOnlyList<Bar> _history = Array.Empty<Bar>();
    private int[] _chartBarStarts = Array.Empty<int>();
    private Interval _chartBarsAt;
    private int _startedAt;

    internal SessionReplay(AnalysisSession session)
    {
        _session = session;
    }

    /// <summary>The speeds a trader may choose, in the chart's bars a second.</summary>
    public static IReadOnlyList<int> Speeds { get; } = new[] { 1, 2, 5, 10, 30, 60 };

    /// <summary>
    /// Whether a replay is under way: the session then draws the bars
    /// played so far and not its whole history.
    /// </summary>
    public bool IsActive => _feed is not null;

    public bool IsPlaying { get; private set; }

    /// <summary>Whether a replay under way has played its last bar.</summary>
    public bool AtEnd => _feed is { AtEnd: true };

    public int Speed { get; private set; } = Speeds[0];

    /// <summary>How many of the history's bars are shown, the one being formed included.</summary>
    public int Position => _feed?.Position ?? 0;

    public int Length => _feed?.Length ?? 0;

    /// <summary>
    /// Which way the bid last moved: one for a rise, minus one for a
    /// fall, nothing before it has moved.
    /// </summary>
    public int LastMove => _feed?.LastMove ?? 0;

    /// <summary>
    /// The replay in a line for the trader: its state, the time it has
    /// reached and its place, counted in the chart's bars. Nothing while
    /// no replay is under way.
    /// </summary>
    public string Status => _feed is null ? string.Empty : "Replay " + Reached(_feed);

    /// <summary>
    /// The same without its first word and with the speed after it, for
    /// the diagnostics; the explicit "off" while no replay is under way.
    /// </summary>
    public string Place => _feed is null ? "off" : Reached(_feed) + " · " + SpeedLabel(Speed);

    /// <summary>
    /// Raised when the replay's state or its place changes: a start, a
    /// pulse, a step, a pause, a new speed, a restart and a stop.
    /// </summary>
    public event Action<SessionReplay>? Changed
    {
        add
        {
            if (value is not null)
            {
                _changed.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _changed.Remove(value);
            }
        }
    }

    internal IReadOnlyList<Bar>? Revealed => _feed?.Revealed;

    internal Quote? Quote => _feed?.Current;

    public static string SpeedLabel(int speed) => speed == 1 ? "1 bar/s" : speed + " bars/s";

    /// <summary>
    /// Plays. With no replay under way this starts one first; the answer
    /// is whether the replay is then playing - it is not where the
    /// session holds no bars or the replay has reached its end.
    /// </summary>
    public bool Play()
    {
        if (!Begin() || AtEnd)
        {
            return false;
        }

        IsPlaying = true;
        RaiseChanged();
        return true;
    }

    public void Pause()
    {
        if (!IsPlaying)
        {
            return;
        }

        IsPlaying = false;
        RaiseChanged();
    }

    /// <summary>
    /// Plays one of the chart's bars and leaves the replay paused: the
    /// rest of the bar being formed, or the next bar whole. With no
    /// replay under way this starts one first. The answer is whether
    /// anything was played.
    /// </summary>
    public bool StepBar()
    {
        if (!Begin())
        {
            return false;
        }

        IsPlaying = false;
        (_, int end) = ChartBarAhead();
        int played = Play((end - Ahead - 1) * ReplayFeed.TicksPerBar + _feed!.TicksToBarEnd);
        RaiseChanged();
        return played > 0;
    }

    /// <summary>
    /// The host's pulse. While playing it plays a quarter second's share
    /// of the chart's bars the speed asks for, measured on the bar the
    /// pulse starts in, and pauses at the history's end; the answer is
    /// how many ticks were played.
    /// </summary>
    public int Pulse()
    {
        if (!IsPlaying || _feed is null)
        {
            return 0;
        }

        (int first, int end) = ChartBarAhead();
        int played = Play(Speed * (end - first) * ReplayFeed.TicksPerBar / PulsesPerSecond);
        if (_feed.AtEnd)
        {
            IsPlaying = false;
        }

        RaiseChanged();
        return played;
    }

    /// <summary>Chooses one of the offered speeds; any other is refused.</summary>
    public bool SetSpeed(int barsPerSecond)
    {
        bool offered = false;
        foreach (int speed in Speeds)
        {
            offered |= speed == barsPerSecond;
        }

        if (!offered)
        {
            return false;
        }

        Speed = barsPerSecond;
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// Goes back to where the replay under way began, paused. The answer
    /// is whether there was one.
    /// </summary>
    public bool Restart()
    {
        if (_feed is null)
        {
            return false;
        }

        IsPlaying = false;
        _feed.Start(_startedAt);

        // The orders were filled at times the replay has gone back before.
        _session.ClearOrders();
        _session.ForgetTradersPrices();
        _session.ShowReplay(follow: true);
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// Ends the replay: the open orders are closed at its last price,
    /// and the session draws its whole history again, where the replay
    /// stood.
    /// </summary>
    public void Stop()
    {
        if (_feed is null)
        {
            return;
        }

        _session.CloseOrdersAtTheStop(_feed.Current);
        _feed = null;
        IsPlaying = false;
        _session.ShowTheHistoryWhereTheReplayStood();
        RaiseChanged();
    }

    /// <summary>
    /// Drops a replay whose history the session is replacing, with its
    /// orders, and shows nothing: the load that follows does.
    /// </summary>
    internal void Abandon()
    {
        if (_feed is null)
        {
            return;
        }

        _feed = null;
        IsPlaying = false;
        _session.ClearOrders();
        RaiseChanged();
    }

    /// <summary>
    /// Plays up to that many ticks, one at a time, and shows the bars
    /// they leave; the answer is how many were played.
    /// </summary>
    private int Play(int ticks)
    {
        int played = 0;
        while (played < ticks && _feed!.Step())
        {
            // A stop or a target is met by the tick that reaches it,
            // not by the last tick of a pulse.
            _session.SweepOrders(_feed.Current);
            played++;
        }

        _session.NoteOrdersClosedByTicks();
        if (played > 0)
        {
            _session.ShowReplay(follow: false);
        }

        return played;
    }

    private string Reached(ReplayFeed feed)
    {
        string state = feed.AtEnd ? "ended" : IsPlaying ? "playing" : "paused";
        return state + " · "
               + AxisLayout.FormatShortDateTime(feed.Current.Time)
               + " · bar " + _session.Bars.Count.ToString("N0", CultureInfo.InvariantCulture)
               + " of " + ChartBarStarts().Length.ToString("N0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The history's bar the next tick is played into: the one being
    /// formed, or the one after the last whole one.
    /// </summary>
    private int Ahead => _feed!.Position - (_feed.TicksToBarEnd < ReplayFeed.TicksPerBar ? 1 : 0);

    /// <summary>
    /// The stretch of the history that makes the chart's bar the next
    /// tick is played into: its first bar, and the first bar after it.
    /// </summary>
    private (int First, int End) ChartBarAhead()
    {
        int[] starts = ChartBarStarts();
        int chartBar = Array.BinarySearch(starts, Ahead);
        if (chartBar < 0)
        {
            chartBar = ~chartBar - 1;
        }

        int end = chartBar + 1 < starts.Length ? starts[chartBar + 1] : _history.Count;
        return (starts[chartBar], end);
    }

    /// <summary>
    /// Where in the history each of the chart's bars begins at the
    /// session's period. The whole history is bucketed as the chart
    /// buckets it, so a bar here is the bar the chart will draw; it is
    /// bucketed again only when the period has changed.
    /// </summary>
    private int[] ChartBarStarts()
    {
        if (_chartBarStarts.Length == 0 || _chartBarsAt != _session.Period)
        {
            IReadOnlyList<Bar> chartBars = IntervalBucketer.Bucket(_history, _session.Period);
            var starts = new int[chartBars.Count];
            int bar = 0;
            for (int i = 0; i < starts.Length; i++)
            {
                while (_history[bar].Time < chartBars[i].Time)
                {
                    bar++;
                }

                starts[i] = bar;
            }

            _chartBarStarts = starts;
            _chartBarsAt = _session.Period;
        }

        return _chartBarStarts;
    }

    private bool Begin()
    {
        if (_feed is not null)
        {
            return true;
        }

        _history = _session.HistoryToReplay();
        if (_history.Count == 0)
        {
            return false;
        }

        _chartBarStarts = Array.Empty<int>();
        _startedAt = _session.ReplayStart();
        _feed = new ReplayFeed(_history, Instruments.Spread(_session.Symbol));
        _feed.Start(_startedAt);
        _session.ClearOrders();
        _session.ShowReplay(follow: true, readable: true);
        return true;
    }

    private void RaiseChanged()
    {
        foreach (Action<SessionReplay> handler in _changed.All)
        {
            handler(this);
        }
    }
}
