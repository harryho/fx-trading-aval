using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The session's replay, on the bundled history and with no window and
/// no clock: where it starts, what a pulse, a step, a stop and a restart
/// do to the bars the session draws, what the session quotes, and when
/// the view follows the newest bar.
/// </summary>
public class SessionReplayTests
{
    private const int ChartWidth = 720;
    private const int ChartHeight = 539;

    private const int LastDayStart = DrawingFixture.BundledLastDayStart;

    private static AnalysisSession Fitted(out ChartHostBinding host)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        host = new ChartHostBinding();
        host.Bind(session, ChartHeight);
        DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        Assert.True(session.ApplyFit(host.Binding!));
        return session;
    }

    /// <summary>One paint pass as the chart host runs it; the answer is whether the view then moved.</summary>
    private static bool Painted(AnalysisSession session, ChartHostBinding host)
    {
        DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        bool moved = session.ApplyFit(host.Binding!);
        if (moved)
        {
            DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        }

        return moved;
    }

    [Fact]
    public void Before_any_replay_the_session_quotes_its_newest_close()
    {
        AnalysisSession session = Fitted(out _);

        Assert.False(session.Replay.IsActive);
        Assert.False(session.Replay.IsPlaying);
        Assert.Equal(new Quote(new DateTime(2010, 12, 31, 20, 59, 0), 1.5592, 1.5594), session.Quote);
        Assert.Equal(0, session.Replay.LastMove);
        Assert.Equal(string.Empty, session.Replay.Status);

        // A session with no bars has no price, and nothing to play.
        var empty = new AnalysisSession(Symbol.USDJPY);
        Assert.Null(empty.Quote);
        Assert.False(empty.Replay.Play());
        Assert.False(empty.Replay.StepBar());
        Assert.False(empty.Replay.IsActive);
    }

    [Fact]
    public void Play_from_a_view_that_shows_the_newest_bar_starts_at_the_last_days_first_bar()
    {
        AnalysisSession session = Fitted(out _);
        List<Bar> history = DrawingFixture.BundledBars();
        Assert.Equal(new DateTime(2010, 12, 31).Date, history[LastDayStart].Time.Date);
        Assert.NotEqual(history[LastDayStart].Time.Date, history[LastDayStart - 1].Time.Date);

        Assert.True(session.Replay.Play());

        Assert.True(session.Replay.IsActive);
        Assert.True(session.Replay.IsPlaying);
        Assert.Equal(LastDayStart, session.Replay.Position);
        Assert.Equal(3300, session.Replay.Length);
        Assert.Equal(history.Take(LastDayStart), session.Bars);

        Bar shown = history[LastDayStart - 1];
        Assert.Equal(new Quote(shown.Time, shown.Close, Math.Round(shown.Close + 0.0002, 10)), session.Quote);
    }

    [Fact]
    public void Play_from_a_view_scrolled_back_starts_at_the_bar_at_its_right_edge()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);

        // A thousand columns back at a pixel a bar, from a view that
        // ended the chart shift's 48 short of the plot's right edge:
        // that edge stands 952 bars before the newest.
        session.DragView(new Pt(1000f, 0f), free: false);
        Painted(session, host);
        Assert.False(session.View.EndsAtTheLimit);
        RectF window = session.View.DrawingSpaceWindow();
        int atTheEdge = (int)(window.Right / session.View.Pitch);
        Assert.InRange(atTheEdge, 2346, 2350);

        Assert.True(session.Replay.Play());

        Assert.Equal(atTheEdge, session.Replay.Position);
        Assert.Equal(atTheEdge, session.Bars.Count);

        // The bars that were ahead of the edge are gone, and the view now
        // ends at the newest of those left.
        Assert.True(Painted(session, host));
        Assert.True(session.View.EndsAtTheLimit);
    }

    [Fact]
    public void A_pulse_plays_as_many_ticks_as_the_speed_while_playing_and_none_while_paused()
    {
        AnalysisSession session = Fitted(out _);
        List<Bar> history = DrawingFixture.BundledBars();
        Bar next = history[LastDayStart];
        session.Replay.Play();
        Assert.Equal(1, session.Replay.Speed);

        // At one bar a second a pulse is a quarter of a bar: the bar's
        // open first, as a bar of its own.
        Assert.Equal(1, session.Replay.Pulse());
        Assert.Equal(LastDayStart + 1, session.Bars.Count);
        Assert.Equal(new Bar(next.Time, next.Open, next.Open, next.Open, next.Open, 0d), session.Bars[LastDayStart]);
        Assert.Equal(next.Open, session.Quote!.Value.Bid);

        session.Replay.Pulse();
        session.Replay.Pulse();
        Assert.Equal(1, session.Replay.Pulse());
        Assert.Equal(next, session.Bars[LastDayStart]);
        Assert.Equal(LastDayStart + 1, session.Replay.Position);

        // Five bars a second: five ticks a pulse, a bar and a quarter.
        Assert.True(session.Replay.SetSpeed(5));
        Assert.Equal(5, session.Replay.Pulse());
        Assert.Equal(LastDayStart + 3, session.Bars.Count);
        Assert.Equal(history[LastDayStart + 1], session.Bars[LastDayStart + 1]);

        // A speed that is not offered is refused.
        Assert.False(session.Replay.SetSpeed(7));
        Assert.Equal(5, session.Replay.Speed);

        session.Replay.Pause();
        Assert.False(session.Replay.IsPlaying);
        Assert.True(session.Replay.IsActive);
        Assert.Equal(0, session.Replay.Pulse());
        Assert.Equal(LastDayStart + 3, session.Bars.Count);
    }

    [Fact]
    public void A_step_plays_one_bar_and_leaves_the_replay_paused()
    {
        AnalysisSession session = Fitted(out _);
        List<Bar> history = DrawingFixture.BundledBars();

        // The first step starts the replay, paused, and plays its first bar.
        Assert.True(session.Replay.StepBar());
        Assert.True(session.Replay.IsActive);
        Assert.False(session.Replay.IsPlaying);
        Assert.Equal(history.Take(LastDayStart + 1), session.Bars);

        // A step while playing pauses, and finishes the bar being formed.
        session.Replay.Play();
        session.Replay.Pulse();
        Assert.True(session.Replay.StepBar());
        Assert.False(session.Replay.IsPlaying);
        Assert.Equal(history.Take(LastDayStart + 2), session.Bars);
    }

    public static TheoryData<Interval> EveryPeriod()
    {
        var periods = new TheoryData<Interval>();
        foreach (Interval period in Enum.GetValues<Interval>())
        {
            periods.Add(period);
        }

        return periods;
    }

    [Theory]
    [MemberData(nameof(EveryPeriod))]
    public void A_step_finishes_the_charts_bar_at_every_period(Interval period)
    {
        AnalysisSession session = Fitted(out _);
        session.SetPeriod(period);
        IReadOnlyList<Bar> whole = IntervalBucketer.Bucket(DrawingFixture.BundledBars(), period);

        session.Replay.Play();
        session.Replay.Pause();
        int shown = session.Bars.Count;
        bool formed = session.Bars[shown - 1] == whole[shown - 1];

        // The chart's last bar is finished where the replay started
        // inside it, and otherwise the next one is played whole.
        Assert.True(session.Replay.StepBar());
        int after = formed ? shown + 1 : shown;
        Assert.Equal(whole.Take(after), session.Bars);

        // A step from inside a bar finishes that bar and goes no further.
        session.Replay.Play();
        session.Replay.Pulse();
        Assert.True(session.Replay.StepBar());
        Assert.False(session.Replay.IsPlaying);
        Assert.Equal(whole.Take(after + 1), session.Bars);
    }

    [Fact]
    public void On_an_hourly_chart_a_step_plays_the_hour_and_the_status_counts_hours()
    {
        AnalysisSession session = Fitted(out _);
        session.SetPeriod(Interval.MIN60);
        List<Bar> history = DrawingFixture.BundledBars();

        // The hours are counted from the history's first bar, at 14:40,
        // so the last day's first forty minutes are an hour's bar.
        Assert.True(session.Replay.StepBar());
        Assert.Equal(LastDayStart + 40, session.Replay.Position);
        Bar hour = session.Bars[session.Bars.Count - 1];
        Assert.Equal(new DateTime(2010, 12, 31, 9, 40, 0), hour.Time);
        Assert.Equal(history[LastDayStart].Open, hour.Open);
        Assert.Equal(history[LastDayStart + 39].Close, hour.Close);
        Assert.Equal("Replay paused · 31/12/2010 10:39 · bar 56 of 67", session.Replay.Status);

        Assert.True(session.Replay.StepBar());
        Assert.Equal(LastDayStart + 100, session.Replay.Position);
        Assert.Equal("Replay paused · 31/12/2010 11:39 · bar 57 of 67", session.Replay.Status);

        // The place is counted in the chart's bars at whatever period it
        // is read: the same replay on the one-minute chart.
        session.SetPeriod(Interval.MIN1);
        Assert.Equal("Replay paused · 31/12/2010 11:39 · bar 2,740 of 3,300", session.Replay.Status);
    }

    [Fact]
    public void The_speed_counts_the_charts_bars_so_four_pulses_at_one_bar_a_second_make_one()
    {
        AnalysisSession session = Fitted(out _);
        session.SetPeriod(Interval.MIN5);
        IReadOnlyList<Bar> whole = IntervalBucketer.Bucket(DrawingFixture.BundledBars(), Interval.MIN5);
        session.Replay.Play();
        int shown = session.Bars.Count;

        // A five-minute bar is five of the history's bars and twenty
        // ticks: a quarter of a second plays five of them.
        Assert.Equal(5, session.Replay.Pulse());
        Assert.Equal(shown + 1, session.Bars.Count);
        Assert.Equal(LastDayStart + 2, session.Replay.Position);
        Assert.Equal(5, session.Replay.Pulse());
        Assert.Equal(5, session.Replay.Pulse());
        Assert.Equal(5, session.Replay.Pulse());
        Assert.Equal(whole.Take(shown + 1), session.Bars);
        Assert.Equal(LastDayStart + 5, session.Replay.Position);

        // Two bars a second: half a bar a pulse.
        session.Replay.SetSpeed(2);
        Assert.Equal(10, session.Replay.Pulse());
        Assert.Equal(10, session.Replay.Pulse());
        Assert.Equal(whole.Take(shown + 2), session.Bars);

        // The last day's first hour bar holds forty of the history's bars,
        // and a quarter of a second plays a quarter of them.
        session.Replay.SetSpeed(1);
        session.SetPeriod(Interval.MIN60);
        Assert.Equal(40, session.Replay.Pulse());
    }

    [Fact]
    public void The_replay_ends_paused_on_the_whole_history_and_play_is_then_refused()
    {
        AnalysisSession session = Fitted(out _);
        session.Replay.Play();
        session.Replay.SetSpeed(60);

        int pulses = 0;
        while (session.Replay.IsPlaying)
        {
            session.Replay.Pulse();
            pulses++;
        }

        // 660 bars of four ticks, sixty ticks a pulse.
        Assert.Equal(44, pulses);
        Assert.True(session.Replay.AtEnd);
        Assert.True(session.Replay.IsActive);
        Assert.Equal(DrawingFixture.BundledBars(), session.Bars);
        Assert.False(session.Replay.Play());
        Assert.False(session.Replay.StepBar());
        Assert.False(session.Replay.IsPlaying);
    }

    [Fact]
    public void Stop_shows_the_whole_history_and_restart_goes_back_to_where_the_replay_began()
    {
        AnalysisSession session = Fitted(out _);
        session.Replay.Play();
        session.Replay.SetSpeed(10);
        session.Replay.Pulse();
        Assert.Equal(LastDayStart + 3, session.Bars.Count);

        Assert.True(session.Replay.Restart());
        Assert.Equal(LastDayStart, session.Bars.Count);
        Assert.False(session.Replay.IsPlaying);
        Assert.Equal(10, session.Replay.Speed);

        session.Replay.Stop();
        Assert.False(session.Replay.IsActive);
        Assert.Equal(3300, session.Bars.Count);
        Assert.Equal(1.5592, session.Quote!.Value.Bid);

        // With no replay under way there is nothing to restart or stop.
        Assert.False(session.Replay.Restart());
        session.Replay.Stop();
        Assert.Equal(3300, session.Bars.Count);
    }

    [Fact]
    public void Stop_leaves_the_view_where_the_replay_stood_and_the_next_replay_starts_the_last_day_again()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);
        session.Replay.SetSpeed(10);
        session.Replay.Pulse();
        Painted(session, host);

        // The replay follows its newest bar, the room's width short of the plot's edge.
        int reached = session.Bars.Count;
        Assert.Equal(LastDayStart + 3, reached);
        ChartViewState view = session.View;
        float pan = view.ViewPan;
        float zoom = view.ViewZoom;
        float PixelOfTheBarReached() => view.PixelAt(new Pt(reached * view.Pitch, 0f)).X;
        Assert.Equal(view.PlotArea.Right - AnalysisSession.ChartShiftRoom, PixelOfTheBarReached(), 1);

        session.Replay.Stop();
        Assert.True(Painted(session, host));

        // The whole history is drawn, and the bar the replay had
        // reached has not moved: the bars it had not reached have come
        // in right of it, where the room was.
        Assert.Equal(3300, session.Bars.Count);
        Assert.Equal(pan, view.ViewPan);
        Assert.Equal(zoom, view.ViewZoom);
        Assert.Equal(view.PlotArea.Right - AnalysisSession.ChartShiftRoom, PixelOfTheBarReached(), 1);
        Assert.False(view.EndsAtTheLimit);
        Assert.Equal(AnalysisSession.ChartShiftRoom, view.EndRoom);

        // The view is the replay's leaving and no start the trader
        // chose: a replay started now is the last day's again.
        session.Replay.Play();
        Assert.Equal(LastDayStart, session.Bars.Count);
        Assert.Equal(LastDayStart, session.Replay.Position);
        Assert.Empty(session.Orders.Orders);
    }

    public enum ViewMove
    {
        Drag,
        FreeDrag,
        WheelPan,
        WheelZoomAcross,
        WheelZoomPrices,
        WheelZoomBoth,
        MenuZoom,
    }

    [Theory]
    [InlineData(ViewMove.Drag)]
    [InlineData(ViewMove.FreeDrag)]
    [InlineData(ViewMove.WheelPan)]
    [InlineData(ViewMove.WheelZoomAcross)]
    [InlineData(ViewMove.WheelZoomPrices)]
    [InlineData(ViewMove.WheelZoomBoth)]
    [InlineData(ViewMove.MenuZoom)]
    public void A_view_the_trader_moves_after_a_stop_is_their_choice_of_a_start(ViewMove move)
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);
        session.Replay.SetSpeed(10);

        // Two pulses: after one, a zoom across leaves the plot's right
        // edge on the last day's first bar, where a replay starts by
        // its other rule too, and the fact would prove nothing.
        session.Replay.Pulse();
        session.Replay.Pulse();
        Painted(session, host);
        session.Replay.Stop();
        Painted(session, host);

        ChartViewState view = session.View;
        var inThePlot = new Pt(view.PlotArea.X + view.PlotArea.Width / 2f, view.PlotArea.Y + view.PlotArea.Height / 2f);
        switch (move)
        {
            case ViewMove.Drag:
                session.DragView(new Pt(200f, 0f), free: false);
                break;
            case ViewMove.FreeDrag:
                session.DragView(new Pt(200f, 0f), free: true);
                break;
            case ViewMove.WheelPan:
                Assert.True(session.WheelView(1f, new GestureModifiers(false, false), inThePlot));
                break;
            case ViewMove.WheelZoomAcross:
                Assert.True(session.WheelView(1f, new GestureModifiers(true, false), inThePlot));
                break;
            case ViewMove.WheelZoomPrices:
                Assert.True(session.WheelView(1f, new GestureModifiers(false, true), inThePlot));
                break;
            case ViewMove.WheelZoomBoth:
                Assert.True(session.WheelView(1f, new GestureModifiers(true, true), inThePlot));
                break;
            case ViewMove.MenuZoom:
                session.ZoomView(inThePlot, 2f);
                break;
        }

        Painted(session, host);
        Assert.False(view.EndsAtTheLimit);
        int atTheEdge = (int)(view.DrawingSpaceWindow().Right / view.Pitch);
        Assert.NotEqual(LastDayStart, atTheEdge);

        // The replay shows the bars up to the plot's right edge, by
        // the rule of a view scrolled back.
        session.Replay.Play();
        Assert.Equal(atTheEdge, session.Bars.Count);
    }

    [Fact]
    public void After_a_stop_a_drag_of_no_length_a_wheel_step_off_the_plot_and_a_new_plot_size_choose_no_start()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);
        session.Replay.Pulse();
        session.Replay.Stop();
        Painted(session, host);

        session.DragView(default, free: false);
        Assert.False(session.WheelView(1f, new GestureModifiers(false, false), new Pt(-5f, -5f)));
        DrawingFixture.Paint(session, out _, ChartWidth - 80, ChartHeight).Dispose();
        session.ApplyFit(host.Binding!);
        Assert.False(session.View.EndsAtTheLimit);

        session.Replay.Play();
        Assert.Equal(LastDayStart, session.Bars.Count);
    }

    [Fact]
    public void After_a_stop_a_fit_shows_the_newest_bar_and_the_next_replay_starts_the_last_day()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);
        session.Replay.Pulse();
        session.Replay.Stop();
        Painted(session, host);

        session.FitView();
        Painted(session, host);
        Assert.True(session.View.EndsAtTheLimit);

        session.Replay.Play();
        Assert.Equal(LastDayStart, session.Bars.Count);
    }

    [Fact]
    public void A_view_scrolled_back_while_the_replay_ran_is_the_replays_leaving_once_it_stops()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);
        session.DragView(new Pt(400f, 0f), free: false);
        Painted(session, host);
        session.Replay.Stop();
        Painted(session, host);
        Assert.False(session.View.EndsAtTheLimit);

        // The trader has not moved the chart since the stop.
        session.Replay.Play();
        Assert.Equal(LastDayStart, session.Bars.Count);
    }

    [Fact]
    public void A_stop_that_comes_before_the_last_ticks_were_painted_leaves_the_view_alone_too()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);
        float pan = session.View.ViewPan;

        // The view was owed the tick's new bar and never shown it: the
        // stop does not send it on to the history's newest instead.
        session.Replay.Pulse();
        session.Replay.Stop();
        Painted(session, host);

        Assert.Equal(pan, session.View.ViewPan);
        Assert.False(session.View.EndsAtTheLimit);
        Assert.Equal(3300, session.Bars.Count);
    }

    [Fact]
    public void A_view_scrolled_back_in_a_replay_is_left_there_when_it_stops()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);
        session.DragView(new Pt(200f, 0f), free: false);
        Painted(session, host);
        float pan = session.View.ViewPan;

        session.Replay.Stop();
        Painted(session, host);

        Assert.Equal(pan, session.View.ViewPan);
        Assert.Equal(3300, session.Bars.Count);
    }

    public enum StoodAt
    {
        ItsNewestBar,
        ItsNewestBarWithTheChartShiftOff,
        BarsTheTraderScrolledBackTo,
        PastItsNewestBarWithTheLimitOff,
    }

    /// <summary>The history's own chart, with no replay, taken to the place and the scale another view has.</summary>
    private static AnalysisSession TheHistoryAt(ChartViewState place, bool shift, bool limited)
    {
        AnalysisSession history = Fitted(out ChartHostBinding host);
        history.SetChartShift(shift);
        history.SetLimitedView(limited);
        Painted(history, host);
        while (history.View.ViewZoom < place.ViewZoom)
        {
            history.ZoomView(default, 2f);
        }

        history.DragView(new Pt(place.ViewPan - history.View.ViewPan, 0f), free: true);
        Painted(history, host);
        Assert.Equal(place.ViewZoom, history.View.ViewZoom);
        Assert.Equal(place.ViewPan, history.View.ViewPan);
        return history;
    }

    /// <summary>The bars a view shows, as the price fit counts them: every one whole between the plot's top and bottom.</summary>
    private static void AssertTheBarsInViewAreWhole(AnalysisSession session)
    {
        ChartViewState view = session.View;
        RectF window = view.DrawingSpaceWindow();
        int first = Math.Max(0, (int)(window.X / view.Pitch));
        int end = Math.Min(session.Bars.Count, (int)(window.Right / view.Pitch));
        Assert.True(end > first, "no bar is in view");
        for (int bar = first; bar < end; bar++)
        {
            float x = (bar + 0.5f) * view.Pitch;
            Assert.True(view.PixelAt(new Pt(x, (float)session.Bars[bar].High)).Y >= view.PlotArea.Y - 0.5f, $"bar {bar} runs over the plot's top");
            Assert.True(view.PixelAt(new Pt(x, (float)session.Bars[bar].Low)).Y <= view.PlotArea.Bottom + 0.5f, $"bar {bar} runs under the plot's bottom");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_line_that_ends_among_bars_a_replay_has_yet_to_play_has_no_room_made_for_that_end(bool shift)
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.SetChartShift(shift);
        Painted(session, host);
        ChartViewState view = session.View;

        // On the whole history, scrolled back to the day before and with
        // every price on the plot: a line from that day's last bar, under
        // the highest price of the days before, up into the last day and
        // over them.
        session.DragView(new Pt(200f, 0f), free: false);
        RectF back = view.DrawingSpaceWindow();
        view.ZoomVertical(new Pt(0f, back.Y + back.Height / 2f), 0.2f);
        DrawingFixture.Build(
            session,
            DrawingKind.Segment,
            view.PixelAt(new Pt((LastDayStart - 1) * view.Pitch, 1.5520f)),
            view.PixelAt(new Pt((LastDayStart + 400) * view.Pitch, 1.5700f)));
        IReadOnlyList<Pt> ends = session.Drawings.Placements()[0].Points;
        Pt from = ends[0].X < ends[1].X ? ends[0] : ends[1];
        Pt to = ends[0].X < ends[1].X ? ends[1] : ends[0];
        session.GoToTheNewestBar();
        Painted(session, host);

        for (int step = 0; step < 20; step++)
        {
            Assert.True(session.Replay.StepBar());
            Painted(session, host);

            RectF limit = view.DisplayLimit;
            RectF window = view.DrawingSpaceWindow();
            Assert.True(from.Y < limit.Top && to.Y > limit.Top && to.X > window.Right, "the line's end is among the bars played");

            // The prices in view are the bars' own and the line's as far
            // as the plot's right side: none the chart has no bar for.
            int first = (int)(window.X / view.Pitch);
            Assert.True(ChartScale.TryPriceRange(session.Bars, first, session.Bars.Count, out float low, out float high));
            float atTheSide = from.Y + (to.Y - from.Y) * (window.Right - from.X) / (to.X - from.X);
            Assert.Equal(Math.Max(high, atTheSide), window.Top, 4);
            Assert.Equal(low, window.Y, 4);
            Assert.True(window.Top <= limit.Top, $"step {step}: the plot shows prices over the highest the chart has a bar for");
            AssertTheBarsInViewAreWhole(session);
        }

        // Stopped, the whole history is back, the line's end with it.
        session.Replay.Stop();
        Painted(session, host);
        Assert.True(to.Y < view.DisplayLimit.Top);
    }

    /// <summary>
    /// The most the plot's highest price moves from one bar of these
    /// replays to the next: twenty-five pips. The bars alone move it
    /// nineteen, at a spike twenty-two bars in.
    /// </summary>
    private const float MostTheTopMovesInABar = 0.0025f;

    [Theory]
    [InlineData(2639, 1.5520f, 2740, 1.5700f, DrawingKind.Segment, true)]
    [InlineData(2620, 1.5530f, 2670, 1.5750f, DrawingKind.Segment, true)]
    [InlineData(2639, 1.5560f, 2680, 1.5700f, DrawingKind.Segment, true)]
    [InlineData(2639, 1.5560f, 2680, 1.5700f, DrawingKind.Segment, false)]
    [InlineData(2610, 1.5490f, 3040, 1.5750f, DrawingKind.FibonacciRetracement, true)]
    public void A_drawing_that_climbs_over_the_prices_a_replay_has_played_neither_lifts_the_plot_over_them_nor_makes_it_jump(
        int fromBar, float fromPrice, int toBar, float toPrice, DrawingKind kind, bool shift)
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.SetChartShift(shift);
        Painted(session, host);
        ChartViewState view = session.View;

        // Drawn on the whole history, scrolled back and with every price
        // on the plot: from the day before the last, or the last day's
        // first bars, up over every price played by then.
        session.DragView(new Pt(toBar > 3000 ? 110f : 260f, 0f), free: false);
        RectF back = view.DrawingSpaceWindow();
        view.ZoomVertical(new Pt(0f, back.Y + back.Height / 2f), 0.15f);
        DrawingFixture.Build(
            session,
            kind,
            view.PixelAt(new Pt(fromBar * view.Pitch, fromPrice)),
            view.PixelAt(new Pt(toBar * view.Pitch, toPrice)));
        session.GoToTheNewestBar();
        Painted(session, host);

        bool taken = false;
        float top = float.NaN;
        for (int step = 0; step < 120; step++)
        {
            Assert.True(session.Replay.StepBar());
            Painted(session, host);

            RectF limit = view.DisplayLimit;
            RectF window = view.DrawingSpaceWindow();
            Assert.True(
                window.Top <= limit.Top + 0.00002f && window.Y >= limit.Y - 0.00002f,
                $"bar {step}: the plot shows {window.Y:0.0000} to {window.Top:0.0000} and the chart has bars for {limit.Y:0.0000} to {limit.Top:0.0000}");
            if (step > 0)
            {
                Assert.True(
                    Math.Abs(window.Top - top) <= MostTheTopMovesInABar,
                    $"bar {step}: the plot's highest price went from {top:0.0000} to {window.Top:0.0000}");
            }

            int first = (int)(window.X / view.Pitch);
            Assert.True(ChartScale.TryPriceRange(session.Bars, first, session.Bars.Count, out _, out float high));
            taken = taken || window.Top > high + 0.0001f;
            top = window.Top;
            AssertTheBarsInViewAreWhole(session);
        }

        // The drawing did widen the prices, as far as the chart had bars.
        Assert.True(taken, "the drawing never widened the prices in view");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Prices_the_trader_zoomed_to_stay_through_a_replays_bars_and_a_drag_and_go_back_to_the_bars_at_a_fit(bool scrolledBack)
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        ChartViewState view = session.View;
        Assert.True(session.Replay.StepBar());
        Painted(session, host);
        if (scrolledBack)
        {
            session.DragView(new Pt(200f, 0f), free: false);
            Assert.False(view.EndsAtTheLimit);
        }

        RectF fitted = view.DrawingSpaceWindow();

        // Sixteen notches of the wheel with Shift held, about the plot's
        // middle: prices over the highest played and under the lowest.
        var inside = new Pt(view.PlotArea.X + 100f, view.PlotArea.Y + 100f);
        for (int notch = 0; notch < 16; notch++)
        {
            Assert.True(session.WheelView(-1f, new GestureModifiers(false, true), inside));
        }

        RectF set = view.DrawingSpaceWindow();
        Assert.True(set.Top > view.DisplayLimit.Top + 0.005f && set.Y < view.DisplayLimit.Y - 0.005f);
        Assert.Equal(fitted.Y + (fitted.Height / 2f), set.Y + (set.Height / 2f), 4);

        // Forty bars, one of them a spike that lifts the highest price
        // played: each is followed across, unless the view is scrolled
        // back, and the prices stand.
        float highest = view.DisplayLimit.Top;
        for (int bar = 0; bar < 40; bar++)
        {
            Assert.True(session.Replay.StepBar());
            Painted(session, host);
            RectF window = view.DrawingSpaceWindow();
            Assert.True(
                Math.Abs(window.Y - set.Y) <= 0.00002f && Math.Abs(window.Top - set.Top) <= 0.00002f,
                $"bar {bar}: the prices went from {set.Y:0.00000}-{set.Top:0.00000} to {window.Y:0.00000}-{window.Top:0.00000}");
            Assert.True(view.EndsAtTheLimit != scrolledBack, $"bar {bar}: the view is not where it was across");
        }

        Assert.True(view.DisplayLimit.Top > highest + 0.0005f, "no bar lifted the highest price played");

        // The trader drags the view across: the prices stand, as a
        // scale fixed by hand does. A fit makes them the bars' again.
        session.DragView(new Pt(40f, 0f), free: false);
        RectF dragged = view.DrawingSpaceWindow();
        Assert.True(Math.Abs(dragged.Y - set.Y) <= 0.00002f && Math.Abs(dragged.Top - set.Top) <= 0.00002f, "a drag across let the prices go");
        session.FitPrices();
        RectF back = view.DrawingSpaceWindow();
        Assert.True(back.Top <= view.DisplayLimit.Top + 0.00002f && back.Y >= view.DisplayLimit.Y - 0.00002f);
        AssertTheBarsInViewAreWhole(session);
    }

    public enum Route
    {
        ARestart,
        AStop,
        AnotherPeriod,
        AReload,
        FitScreen,
        End,
        TheLimitPutBackOn,
    }

    [Theory]
    [InlineData(Route.ARestart, 3)]
    [InlineData(Route.ARestart, -60)]
    [InlineData(Route.AStop, 3)]
    [InlineData(Route.AStop, -60)]
    [InlineData(Route.AnotherPeriod, 3)]
    [InlineData(Route.AReload, 3)]
    [InlineData(Route.FitScreen, 3)]
    [InlineData(Route.End, 3)]
    [InlineData(Route.TheLimitPutBackOn, 3)]
    public void Prices_the_trader_zoomed_to_are_forgotten_where_other_bars_come_under_the_view_or_a_fit_is_asked_for(Route route, int notches)
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        ChartViewState view = session.View;

        // A replay played to its end: its last bars lie well over the
        // ones it began with.
        Assert.True(session.Replay.StepBar());
        while (!session.Replay.AtEnd)
        {
            Assert.True(session.Replay.StepBar());
        }

        Painted(session, host);
        var inside = new Pt(view.PlotArea.X + 100f, view.PlotArea.Y + 100f);
        for (int notch = 0; notch < Math.Abs(notches); notch++)
        {
            session.WheelView(Math.Sign(notches), new GestureModifiers(false, true), inside);
        }

        RectF set = view.DrawingSpaceWindow();
        Painted(session, host);
        Assert.Equal(set.Y, view.DrawingSpaceWindow().Y, 5);
        Assert.Equal(set.Top, view.DrawingSpaceWindow().Top, 5);

        switch (route)
        {
            case Route.ARestart:
                Assert.True(session.Replay.Restart());
                break;
            case Route.AStop:
                session.Replay.Stop();
                break;
            case Route.AnotherPeriod:
                session.SetPeriod(Interval.MIN5);
                break;
            case Route.AReload:
                session.LoadBars(DrawingFixture.BundledBars());
                break;
            case Route.FitScreen:
                session.FitView();
                break;
            case Route.End:
                session.GoToTheNewestBar();
                break;
            case Route.TheLimitPutBackOn:
                session.SetLimitedView(false);
                Assert.Equal(set.Top, view.DrawingSpaceWindow().Top, 5);
                session.SetLimitedView(true);
                break;
        }

        Painted(session, host);
        RectF window = view.DrawingSpaceWindow();
        RectF limit = view.DisplayLimit;
        Assert.True(
            window.Y >= limit.Y - 0.00002f && window.Top <= limit.Top + 0.00002f,
            $"the plot shows {window.Y:0.00000} to {window.Top:0.00000} and the bars have {limit.Y:0.00000} to {limit.Top:0.00000}");
        Assert.False(Math.Abs(window.Y - set.Y) <= 0.00002f && Math.Abs(window.Top - set.Top) <= 0.00002f, "the prices are still the ones the trader zoomed to");
        AssertTheBarsInViewAreWhole(session);
    }

    [Fact]
    public void The_limit_told_again_as_it_is_leaves_the_prices_the_trader_zoomed_to()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        ChartViewState view = session.View;
        var inside = new Pt(view.PlotArea.X + 100f, view.PlotArea.Y + 100f);
        for (int notch = 0; notch < 6; notch++)
        {
            Assert.True(session.WheelView(-1f, new GestureModifiers(false, true), inside));
        }

        RectF set = view.DrawingSpaceWindow();

        // A session shown again is told the workspace's limit, which it
        // has already.
        session.SetLimitedView(true);
        Painted(session, host);
        Assert.Equal(set.Y, view.DrawingSpaceWindow().Y, 5);
        Assert.Equal(set.Top, view.DrawingSpaceWindow().Top, 5);

        session.SetLimitedView(false);
        session.SetLimitedView(false);
        Painted(session, host);
        Assert.Equal(set.Y, view.DrawingSpaceWindow().Y, 5);
        Assert.Equal(set.Top, view.DrawingSpaceWindow().Top, 5);
    }

    [Theory]
    [InlineData(StoodAt.ItsNewestBar)]
    [InlineData(StoodAt.ItsNewestBarWithTheChartShiftOff)]
    [InlineData(StoodAt.BarsTheTraderScrolledBackTo)]
    [InlineData(StoodAt.PastItsNewestBarWithTheLimitOff)]
    public void A_replay_stopped_part_way_leaves_the_bars_in_view_at_the_prices_the_history_shows_them_at(StoodAt stoodAt)
    {
        bool shift = stoodAt != StoodAt.ItsNewestBarWithTheChartShiftOff;
        bool limited = stoodAt != StoodAt.PastItsNewestBarWithTheLimitOff;
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.SetChartShift(shift);
        session.SetLimitedView(limited);
        Painted(session, host);
        session.Replay.Play();
        session.Replay.Pause();
        Painted(session, host);
        for (int bar = 0; bar < 34; bar++)
        {
            session.Replay.StepBar();
            Painted(session, host);
        }

        if (stoodAt == StoodAt.BarsTheTraderScrolledBackTo)
        {
            session.DragView(new Pt(200f, 0f), free: false);
            Painted(session, host);
        }
        else if (stoodAt == StoodAt.PastItsNewestBarWithTheLimitOff)
        {
            session.DragView(new Pt(-300f, 40f), free: false);
            Painted(session, host);
        }

        // The played part's prices span less than the whole history's,
        // and a view's scale is counted against the span of what is drawn.
        ChartViewState view = session.View;
        float spanPlayed = view.DisplayLimit.Height;
        float pan = view.ViewPan;

        session.Replay.Stop();
        Painted(session, host);

        Assert.Equal(3300, session.Bars.Count);
        Assert.Equal(pan, view.ViewPan);
        Assert.True(view.DisplayLimit.Height > spanPlayed, "the history spans no more than the part played");
        AssertTheBarsInViewAreWhole(session);

        // What the trader would see on scrolling the history to
        // this place by hand, and what the next drag would give.
        AnalysisSession history = TheHistoryAt(view, shift, limited);
        Assert.Equal(history.View.ViewZoomY, view.ViewZoomY, 4);
        Assert.InRange(view.ViewPanY, history.View.ViewPanY - 0.5f, history.View.ViewPanY + 0.5f);
        float scale = view.ViewZoomY;
        float offset = view.ViewPanY;
        session.DragView(default, free: false);
        Assert.Equal(scale, view.ViewZoomY);
        Assert.Equal(offset, view.ViewPanY);
    }

    [Fact]
    public void A_view_dragged_free_of_its_bars_is_held_to_them_again_when_the_replay_stops()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Painted(session, host);

        // With Control held a drag is not held to the bars: this one
        // goes on past the oldest of them.
        ChartViewState view = session.View;
        session.DragView(new Pt(100000f, 0f), free: true);
        Painted(session, host);
        Assert.True(view.DrawingSpaceWindow().Right < 0f, "the drag did not leave the bars");

        session.Replay.Stop();
        Painted(session, host);

        Assert.Equal(0f, view.DrawingSpaceWindow().X, 1);
        AssertTheBarsInViewAreWhole(session);
    }

    [Fact]
    public void The_period_buckets_the_bars_played_so_far_and_the_indicators_follow_them()
    {
        AnalysisSession session = Fitted(out _);
        session.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("Sma")));
        session.Replay.Play();
        session.SetPeriod(Interval.MIN5);

        IReadOnlyList<Bar> played = DrawingFixture.BundledBars().Take(LastDayStart).ToList();
        Assert.Equal(IntervalBucketer.Bucket(played, Interval.MIN5), session.Bars);
        int before = session.Bars.Count;

        // A tick moves the newest five-minute bar's close, or opens the
        // next one; the indicator is computed over the bars as they are.
        session.Replay.Pulse();
        Bar newest = session.Bars[session.Bars.Count - 1];
        Assert.Equal(session.Quote!.Value.Bid, newest.Close);
        Assert.InRange(session.Bars.Count, before, before + 1);
        Assert.Equal(session.Bars.Count, session.Indicators[0].Outputs[0].Values.Length);
        Assert.Equal(Interval.MIN5, session.Period);
    }

    [Fact]
    public void A_view_at_the_newest_bar_follows_the_replay_and_a_view_scrolled_back_stays()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Assert.True(Painted(session, host));
        float zoom = session.View.ViewZoom;

        // A bar more: the view keeps its scale and ends at the new bar,
        // with that bar inside its prices.
        session.Replay.SetSpeed(5);
        session.Replay.Pulse();
        Assert.True(Painted(session, host));
        Assert.True(session.View.EndsAtTheLimit);
        Assert.Equal(zoom, session.View.ViewZoom);
        RectF window = session.View.DrawingSpaceWindow();
        Bar newest = session.Bars[session.Bars.Count - 1];
        Assert.True(newest.High <= window.Top + 0.00002f && newest.Low >= window.Y - 0.00002f);

        // Scrolled back to look at older bars, the trader is left there.
        session.DragView(new Pt(300f, 0f), free: false);
        Painted(session, host);
        Assert.False(session.View.EndsAtTheLimit);
        RectF held = session.View.DrawingSpaceWindow();

        session.Replay.Pulse();
        Assert.False(Painted(session, host));
        Assert.Equal(held, session.View.DrawingSpaceWindow());

        // Back at the newest bar the view follows again.
        session.FitView();
        session.Replay.Pulse();
        Assert.True(Painted(session, host));
        Assert.True(session.View.EndsAtTheLimit);
    }

    [Fact]
    public void A_replay_that_starts_on_bars_a_pixel_wide_zooms_in_to_their_natural_width()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);

        // The fit of 3,300 bars rests at the floor of a pixel a bar.
        Assert.Equal(1f, session.View.ViewZoom * session.View.Pitch, 3);

        session.Replay.Play();
        Assert.True(Painted(session, host));

        // Three steps of the zoom: two, four, then eight pixels a bar.
        Assert.Equal(1f, session.View.ViewZoom, 3);
        Assert.True(session.View.EndsAtTheLimit);
        Bar newest = session.Bars[session.Bars.Count - 1];
        RectF window = session.View.DrawingSpaceWindow();
        Assert.True(newest.High <= window.Top + 0.00002f && newest.Low >= window.Y - 0.00002f);

        // The trader's own scale is theirs from then on: a zoom out
        // stays through the pulses, a restart and a stop.
        session.ZoomView(new Pt(window.Right, window.Y), 0.5f);
        float chosen = session.View.ViewZoom;
        session.Replay.Pulse();
        Painted(session, host);
        session.Replay.Restart();
        Painted(session, host);
        Assert.True(session.View.EndsAtTheLimit);
        session.Replay.Stop();
        Painted(session, host);
        Assert.Equal(chosen, session.View.ViewZoom);

        // A scale already wider than the natural one is left alone.
        session.ZoomView(new Pt(window.Right, window.Y), 8f);
        float wide = session.View.ViewZoom;
        session.Replay.Play();
        Painted(session, host);
        Assert.Equal(wide, session.View.ViewZoom);
    }

    [Fact]
    public void A_change_of_period_during_a_replay_ends_on_bars_wide_enough_to_watch()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        Assert.True(Painted(session, host));
        Assert.Equal(1f, session.View.ViewZoom, 3);

        // The hours played so far are few, and their fit is wider than
        // a bar's natural width: it is left as it is.
        session.SetPeriod(Interval.MIN60);
        Assert.True(Painted(session, host));
        Assert.True(session.View.ViewZoom > 1f, $"the hourly bars rest at a zoom of {session.View.ViewZoom}");
        Assert.True(session.View.EndsAtTheLimit);

        // The one-minute bars fit at a pixel each, and the zoom's own
        // three steps bring them to eight.
        session.SetPeriod(Interval.MIN1);
        Assert.True(Painted(session, host));
        Assert.Equal(1f, session.View.ViewZoom, 3);
        Assert.True(session.View.EndsAtTheLimit);
        Bar newest = session.Bars[session.Bars.Count - 1];
        RectF window = session.View.DrawingSpaceWindow();
        Assert.True(newest.High <= window.Top + 0.00002f && newest.Low >= window.Y - 0.00002f);

        // A fit that is no power of two below the natural width is
        // doubled until it is at least that, on a paused replay as on a
        // playing one.
        session.Replay.Pause();
        session.SetPeriod(Interval.MIN5);
        Assert.True(Painted(session, host));
        Assert.InRange(session.View.ViewZoom, 1f, 1.999f);
        Assert.True(session.View.EndsAtTheLimit);

        // A change of period no host has painted before the replay
        // stops owes the whole history its plain fit: a pixel a bar.
        session.SetPeriod(Interval.MIN1);
        session.Replay.Stop();
        Assert.True(Painted(session, host));
        Assert.Equal(3300, session.Bars.Count);
        Assert.Equal(1f, session.View.ViewZoom * session.View.Pitch, 3);

        // And with no replay a change of period is the fit and no more.
        session.SetPeriod(Interval.MIN5);
        Assert.True(Painted(session, host));
        Assert.True(session.View.ViewZoom < 1f, $"with no replay the fit was zoomed to {session.View.ViewZoom}");
    }

    [Fact]
    public void Each_pulse_is_announced_as_a_tick_and_a_load_ends_the_replay()
    {
        AnalysisSession session = Fitted(out _);
        var kinds = new List<DataUpdateKind>();
        int changes = 0;
        session.DataUpdated += (_, kind) => kinds.Add(kind);
        session.Replay.Changed += _ => changes++;

        session.Replay.Play();
        session.Replay.Pulse();
        session.Replay.Pause();

        Assert.Equal(new[] { DataUpdateKind.Tick, DataUpdateKind.Tick }, kinds);
        Assert.Equal(3, changes);

        session.LoadBars(DrawingFixture.BundledBars());
        Assert.False(session.Replay.IsActive);
        Assert.False(session.Replay.IsPlaying);
        Assert.Equal(3300, session.Bars.Count);
        Assert.Equal(DataUpdateKind.Initial, kinds[kinds.Count - 1]);
    }

    [Fact]
    public void A_replay_counts_the_bars_of_the_history_it_plays_and_not_of_the_one_before()
    {
        AppConst.InitAppSettings();
        var start = new DateTime(2010, 12, 30, 9, 0, 0);
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(Enumerable.Range(0, 6)
            .Select(minute => new Bar(start.AddMinutes(minute), 1.5000, 1.5000, 1.5000, 1.5000, 0d)).ToList());
        Assert.True(session.Replay.StepBar());
        Assert.Equal("Replay paused · 30/12/2010 09:03 · bar 4 of 6", session.Replay.Status);

        session.LoadBars(new List<Bar>
        {
            new(start, 1.5000, 1.5000, 1.5000, 1.5000, 0d),
            new(start.AddMinutes(1), 1.5000, 1.5010, 1.4990, 1.5005, 0d),
        });
        Assert.True(session.Replay.StepBar());
        Assert.Equal("Replay ended · 30/12/2010 09:01 · bar 2 of 2", session.Replay.Status);
    }

    [Fact]
    public void The_last_move_says_whether_the_bid_last_rose_or_fell()
    {
        AppConst.InitAppSettings();
        var start = new DateTime(2010, 12, 30, 9, 0, 0);
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(new List<Bar>
        {
            new(start, 1.5000, 1.5000, 1.5000, 1.5000, 0d),
            new(start.AddMinutes(1), 1.5000, 1.5010, 1.4990, 1.5005, 0d),
        });

        // The view has never been painted, so the replay starts as from
        // a view that shows the newest bar; a one-day history is started
        // half way through.
        session.Replay.Play();
        Assert.Equal(1, session.Replay.Position);
        Assert.Equal(0, session.Replay.LastMove);

        var moves = new List<int>();
        while (session.Replay.Pulse() > 0)
        {
            moves.Add(session.Replay.LastMove);
        }

        // Open 1.5000 is no move; the low is a fall; the high and the
        // close after it: a rise, then a fall.
        Assert.Equal(new[] { 0, -1, 1, -1 }, moves);
    }

    [Fact]
    public void The_status_reads_the_replays_state_its_time_and_its_place()
    {
        AnalysisSession session = Fitted(out _);
        Assert.Equal("off", session.Replay.Place);

        session.Replay.Play();
        Assert.Equal("Replay playing · 30/12/2010 23:59 · bar 2,640 of 3,300", session.Replay.Status);
        Assert.Equal("playing · 30/12/2010 23:59 · bar 2,640 of 3,300 · 1 bar/s", session.Replay.Place);
        Assert.Contains(" · replay: " + session.Replay.Place, session.Snapshot().DescribeOnOneLine());

        session.Replay.SetSpeed(10);
        session.Replay.Pulse();
        session.Replay.Pause();
        Assert.Equal("Replay paused · 31/12/2010 10:02 · bar 2,643 of 3,300", session.Replay.Status);
        Assert.Equal("paused · 31/12/2010 10:02 · bar 2,643 of 3,300 · 10 bars/s", session.Replay.Place);

        session.Replay.SetSpeed(60);
        session.Replay.Play();
        while (session.Replay.IsPlaying)
        {
            session.Replay.Pulse();
        }

        Assert.Equal("Replay ended · 31/12/2010 20:59 · bar 3,300 of 3,300", session.Replay.Status);

        session.Replay.Stop();
        Assert.Equal(string.Empty, session.Replay.Status);
        Assert.Equal("off", session.Replay.Place);
    }
}
