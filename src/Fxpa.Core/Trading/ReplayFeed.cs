using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace Fxpa.Core.Trading;

/// <summary>
/// Plays a bar series back as prices: four a bar - its open, its two
/// extremes and its close - under the bar's own time. A bar that closes
/// at or above its open visits its low first, and one that closes below
/// it its high, so the order depends on nothing but the bar and the same
/// history always gives the same ticks. It holds no clock: whoever owns
/// it decides when the next tick is played.
/// </summary>
public sealed class ReplayFeed
{
    public const int TicksPerBar = 4;

    private readonly IReadOnlyList<Bar> _history;
    private readonly double _spread;
    private readonly List<Bar> _revealed = new();
    private int _whole;
    private int _played;

    public ReplayFeed(IReadOnlyList<Bar> history, double spread)
    {
        if (history.Count == 0)
        {
            throw new ArgumentException("a history of no bars cannot be played", nameof(history));
        }

        _history = history;
        _spread = spread;
        Start(1);
    }

    /// <summary>
    /// The bars played so far: every whole one, and last the one being
    /// formed, which holds what has been played of it.
    /// </summary>
    public IReadOnlyList<Bar> Revealed => _revealed;

    /// <summary>How many bars are shown, the one being formed included.</summary>
    public int Position => _revealed.Count;

    public int Length => _history.Count;

    public bool AtEnd => _whole == _history.Count;

    /// <summary>
    /// The price now: the last one played as the bid, and the ask the
    /// spread above it.
    /// </summary>
    public Quote Current
    {
        get
        {
            Bar newest = _revealed[_revealed.Count - 1];
            return new Quote(newest.Time, newest.Close, Math.Round(newest.Close + _spread, 10));
        }
    }

    /// <summary>
    /// Which way the bid last moved: one for a rise, minus one for a
    /// fall, nothing before it has moved. A tick at the price before it
    /// leaves the answer as it was.
    /// </summary>
    public int LastMove { get; private set; }

    /// <summary>
    /// How many ticks finish the bar being formed: a whole bar's when
    /// none is.
    /// </summary>
    public int TicksToBarEnd => TicksPerBar - _played;

    /// <summary>
    /// Goes back to the history's first bars shown whole, with nothing
    /// yet played after them: at least one bar, at most all of them.
    /// </summary>
    public void Start(int leadIn)
    {
        _whole = Math.Clamp(leadIn, 1, _history.Count);
        _played = 0;
        LastMove = 0;
        _revealed.Clear();
        for (int i = 0; i < _whole; i++)
        {
            _revealed.Add(_history[i]);
        }
    }

    /// <summary>Plays one tick; the answer is whether there was one to play.</summary>
    public bool Step()
    {
        if (AtEnd)
        {
            return false;
        }

        double before = _revealed[_revealed.Count - 1].Close;
        Bar bar = _history[_whole];
        _played++;
        Bar shown = _played == TicksPerBar ? bar : Formed(bar, _played);
        if (shown.Close != before)
        {
            LastMove = shown.Close > before ? 1 : -1;
        }

        if (_played == 1)
        {
            _revealed.Add(shown);
        }
        else
        {
            _revealed[_revealed.Count - 1] = shown;
        }

        if (_played == TicksPerBar)
        {
            _whole++;
            _played = 0;
        }

        return true;
    }

    private static Bar Formed(Bar bar, int played)
    {
        bool lowFirst = bar.Close >= bar.Open;
        double high = bar.Open;
        double low = bar.Open;
        double last = bar.Open;
        for (int tick = 1; tick < played; tick++)
        {
            last = (tick == 1) == lowFirst ? bar.Low : bar.High;
            high = Math.Max(high, last);
            low = Math.Min(low, last);
        }

        return new Bar(bar.Time, bar.Open, high, low, last, bar.Volume);
    }
}
