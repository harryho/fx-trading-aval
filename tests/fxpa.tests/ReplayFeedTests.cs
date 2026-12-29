using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Trading;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The replay feed: a bar series played back as four prices a bar, in an
/// order that depends on nothing but the bar. The same history always
/// gives the same ticks, so every rule above it can be proven without a
/// clock.
/// </summary>
public class ReplayFeedTests
{
    private static readonly DateTime Start = new(2010, 12, 30, 9, 0, 0);

    private static List<Bar> Three() => new()
    {
        new Bar(Start, 1.5000, 1.5010, 1.4990, 1.5005, 0d),
        new Bar(Start.AddMinutes(1), 1.5005, 1.5008, 1.4980, 1.4985, 0d),
        new Bar(Start.AddMinutes(2), 1.4985, 1.4985, 1.4985, 1.4985, 0d),
    };

    private static ReplayFeed Feed(int leadIn = 1)
    {
        var feed = new ReplayFeed(Three(), spread: 0.0002);
        feed.Start(leadIn);
        return feed;
    }

    private static int Play(ReplayFeed feed, int ticks)
    {
        int played = 0;
        while (played < ticks && feed.Step())
        {
            played++;
        }

        return played;
    }

    [Fact]
    public void The_start_shows_the_lead_in_whole_and_quotes_its_last_close()
    {
        ReplayFeed feed = Feed();

        Assert.Equal(Three().Take(1), feed.Revealed);
        Assert.Equal(new Quote(Start, 1.5005, 1.5007), feed.Current);
        Assert.Equal(1, feed.Position);
        Assert.Equal(3, feed.Length);
        Assert.False(feed.AtEnd);
    }

    [Fact]
    public void A_falling_bar_plays_open_high_low_close()
    {
        ReplayFeed feed = Feed();
        var bids = new List<double>();
        var forming = new List<Bar>();
        for (int tick = 0; tick < ReplayFeed.TicksPerBar; tick++)
        {
            Assert.True(feed.Step());
            bids.Add(feed.Current.Bid);
            forming.Add(feed.Revealed[feed.Revealed.Count - 1]);
        }

        Assert.Equal(new[] { 1.5005, 1.5008, 1.4980, 1.4985 }, bids);

        // The bar being formed holds what has been played of it, under
        // the bar's own time, and ends as the history's own bar.
        DateTime time = Start.AddMinutes(1);
        Assert.Equal(new Bar(time, 1.5005, 1.5005, 1.5005, 1.5005, 0d), forming[0]);
        Assert.Equal(new Bar(time, 1.5005, 1.5008, 1.5005, 1.5008, 0d), forming[1]);
        Assert.Equal(new Bar(time, 1.5005, 1.5008, 1.4980, 1.4980, 0d), forming[2]);
        Assert.Equal(Three()[1], forming[3]);
        Assert.Equal(2, feed.Position);
    }

    [Fact]
    public void A_rising_bar_plays_open_low_high_close()
    {
        List<Bar> history = Three();
        history.Reverse(0, 2);
        var feed = new ReplayFeed(history, spread: 0d);
        feed.Start(1);
        var bids = new List<double>();
        for (int tick = 0; tick < ReplayFeed.TicksPerBar; tick++)
        {
            Assert.True(feed.Step());
            bids.Add(feed.Current.Bid);
        }

        Assert.Equal(new[] { 1.5000, 1.4990, 1.5010, 1.5005 }, bids);
    }

    [Fact]
    public void A_lead_in_is_held_between_one_bar_and_the_whole_history()
    {
        // There is no chart of no bars, and nothing to play past the end.
        ReplayFeed none = Feed(leadIn: 0);
        Assert.Equal(1, none.Position);
        Assert.False(none.AtEnd);

        ReplayFeed all = Feed(leadIn: 99);
        Assert.Equal(3, all.Position);
        Assert.True(all.AtEnd);
        Assert.False(all.Step());
    }

    [Fact]
    public void The_last_move_is_the_way_the_bid_last_changed()
    {
        ReplayFeed feed = Feed();
        Assert.Equal(0, feed.LastMove);

        // The second bar opens where the first closed: no move yet.
        var moves = new List<int>();
        while (feed.Step())
        {
            moves.Add(feed.LastMove);
        }

        // 1.5005, up to 1.5008, down to 1.4980, up to 1.4985; then the
        // third bar's four ticks at 1.4985 change nothing.
        Assert.Equal(new[] { 0, 1, -1, 1, 1, 1, 1, 1 }, moves);

        feed.Start(1);
        Assert.Equal(0, feed.LastMove);
    }

    [Fact]
    public void The_ask_stands_the_spread_above_the_bid_and_the_time_is_the_bars()
    {
        ReplayFeed feed = Feed();
        feed.Step();
        feed.Step();

        Assert.Equal(1.5008, feed.Current.Bid);
        Assert.Equal(1.5010, feed.Current.Ask);
        Assert.Equal(Start.AddMinutes(1), feed.Current.Time);
    }

    [Fact]
    public void The_end_is_the_history_itself_and_a_step_there_plays_nothing()
    {
        ReplayFeed feed = Feed();

        Assert.Equal(3, Play(feed, 3));
        Assert.Equal(2, feed.Position);
        Assert.False(feed.AtEnd);

        // Five are left of the two bars' eight.
        Assert.Equal(5, Play(feed, 100));
        Assert.True(feed.AtEnd);
        Assert.Equal(Three(), feed.Revealed);
        Assert.Equal(1.4985, feed.Current.Bid);

        Assert.False(feed.Step());
        Assert.Equal(Three(), feed.Revealed);
        Assert.Equal(3, feed.Position);
        Assert.Equal(3, feed.Length);
    }

    [Fact]
    public void The_ticks_to_the_bars_end_are_four_between_bars_and_fewer_inside_one()
    {
        ReplayFeed feed = Feed();
        Assert.Equal(4, feed.TicksToBarEnd);

        feed.Step();
        Assert.Equal(3, feed.TicksToBarEnd);

        // Played to its end the bar is the history's own, and the next
        // is a whole bar away.
        Assert.Equal(3, Play(feed, feed.TicksToBarEnd));
        Assert.Equal(Three().Take(2), feed.Revealed);
        Assert.Equal(4, feed.TicksToBarEnd);

        feed.Start(2);
        feed.Step();
        feed.Step();
        feed.Start(1);
        Assert.Equal(4, feed.TicksToBarEnd);
    }

    [Fact]
    public void The_same_history_gives_the_same_ticks_every_time()
    {
        AppConst.InitAppSettings();
        List<Bar> bars = DrawingFixture.BundledBars();

        static List<Quote> Ticks(List<Bar> history)
        {
            var feed = new ReplayFeed(history, Instruments.Spread(Symbol.GBPUSD));
            feed.Start(3000);
            var quotes = new List<Quote>();
            while (feed.Step())
            {
                quotes.Add(feed.Current);
            }

            Assert.Equal(history, feed.Revealed);
            return quotes;
        }

        List<Quote> first = Ticks(bars);
        List<Quote> second = Ticks(bars);

        Assert.Equal(300 * ReplayFeed.TicksPerBar, first.Count);
        Assert.Equal(first, second);
        Assert.All(first, quote => Assert.Equal(0.0002, quote.Ask - quote.Bid, 10));
    }

    [Fact]
    public void A_pip_a_point_a_spread_and_a_lot_are_the_instruments_own()
    {
        Assert.Equal(0.0001, Instruments.PipSize(Symbol.GBPUSD));
        Assert.Equal(0.00001, Instruments.PointSize(Symbol.GBPUSD), 12);
        Assert.Equal(0.0002, Instruments.Spread(Symbol.GBPUSD), 12);
        Assert.Equal(0.01, Instruments.PipSize(Symbol.USDJPY));
        Assert.Equal(0.02, Instruments.Spread(Symbol.USDJPY), 12);
        Assert.Equal(100000d, Instruments.LotSize);
        Assert.Equal("USD", Instruments.QuoteCurrency(Symbol.GBPUSD));
        Assert.Equal("JPY", Instruments.QuoteCurrency(Symbol.USDJPY));
        Assert.Equal("USD", Instruments.QuoteCurrency(Symbol.GOLD));
    }
}
