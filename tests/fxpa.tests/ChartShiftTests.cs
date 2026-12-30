using System;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The room a view keeps right of its newest bar: the view's own rule
/// in numbers, and the session's, which keeps the room while a replay
/// is under way and at no other time.
/// </summary>
public class ChartShiftTests
{
    private const int ChartWidth = 720;
    private const int ChartHeight = 539;

    private static ChartViewState State(float seriesWidth = 8000f)
        => new()
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 600f, 400f),
            DisplayLimit = new RectF(0f, 1.0f, seriesWidth, 0.5f),
        };

    private static float EndPixel(ChartViewState state)
        => state.PixelAt(new Pt(state.DisplayLimit.Right, 1.0f)).X;

    [Fact]
    public void A_view_that_keeps_room_ends_that_many_pixels_short_of_the_plots_right_edge()
    {
        ChartViewState state = State();
        Assert.Equal(0f, state.EndRoom);
        state.ScrollToEnd();
        Assert.Equal(643f, EndPixel(state), 3);

        state.EndRoom = 48f;
        Assert.False(state.EndsAtTheLimit);
        state.ScrollToEnd();
        Assert.Equal(595f, EndPixel(state), 3);
        Assert.True(state.EndsAtTheLimit);

        // Half a pixel either way is the end still, and more is not.
        state.Pan(new Pt(0.5f, 0f), applySpaceLimit: false);
        Assert.True(state.EndsAtTheLimit);
        state.Pan(new Pt(1f, 0f), applySpaceLimit: false);
        Assert.False(state.EndsAtTheLimit);
        state.EndAtTheLimit();
        Assert.Equal(595f, EndPixel(state), 3);
    }

    [Fact]
    public void A_drag_and_a_zoom_hold_the_end_at_the_room_and_no_further_from_the_edge()
    {
        ChartViewState state = State();
        state.EndRoom = 48f;
        state.ScrollToEnd();

        // Towards the newest bar: there is none beyond it, and the room is not widened.
        state.PanAcross(new Pt(-30f, 0f), applySpaceLimit: true);
        Assert.Equal(595f, EndPixel(state), 3);
        Assert.True(state.EndsAtTheLimit);

        // Back into the history, and forward again as far as the end.
        state.PanAcross(new Pt(100f, 0f), applySpaceLimit: true);
        Assert.Equal(695f, EndPixel(state), 3);
        Assert.False(state.EndsAtTheLimit);
        state.PanAcross(new Pt(-70f, 0f), applySpaceLimit: true);
        Assert.Equal(625f, EndPixel(state), 3);
        state.PanAcross(new Pt(-200f, 0f), applySpaceLimit: true);
        Assert.Equal(595f, EndPixel(state), 3);

        // A free drag is held by nothing.
        state.PanAcross(new Pt(-200f, 0f), applySpaceLimit: false);
        Assert.Equal(395f, EndPixel(state), 3);
        state.EndAtTheLimit();

        // A zoom keeps the end where the room puts it, in and out.
        RectF window = state.DrawingSpaceWindow();
        state.ZoomAcross(new Pt(window.X, window.Top), 2f, endKept: true);
        Assert.Equal(595f, EndPixel(state), 3);
        window = state.DrawingSpaceWindow();
        state.ZoomAcross(new Pt(window.X, window.Top), 0.25f, endKept: true);
        Assert.Equal(595f, EndPixel(state), 3);
        Assert.True(state.EndsAtTheLimit);
    }

    [Fact]
    public void A_plot_that_changes_width_keeps_the_same_room_in_pixels()
    {
        ChartViewState state = State();
        state.EndRoom = 48f;
        state.ScrollToEnd();

        Assert.True(state.SyncGeometry(new PixelRect(43f, 5f, 900f, 400f), state.DisplayLimit));
        Assert.Equal(43f + 900f - 48f, EndPixel(state), 3);
        Assert.True(state.EndsAtTheLimit);

        // A view scrolled back keeps the bars it shows, as it always did.
        state.PanAcross(new Pt(300f, 0f), applySpaceLimit: true);
        float shown = state.DrawingSpaceWindow().Right;
        state.SyncGeometry(new PixelRect(43f, 5f, 600f, 400f), state.DisplayLimit);
        Assert.Equal(shown, state.DrawingSpaceWindow().Right, 1);
        Assert.False(state.EndsAtTheLimit);
    }

    [Fact]
    public void A_series_the_plot_holds_whole_with_its_room_is_not_scrolled()
    {
        // Fifty bars in a plot of six hundred pixels.
        ChartViewState state = State(seriesWidth: 400f);
        state.EndRoom = 48f;
        state.ScrollToEnd();
        Assert.Equal(443f, EndPixel(state), 3);

        // Seventy: wider than the plot less its room, and so brought to the room.
        ChartViewState wider = State(seriesWidth: 560f);
        wider.EndRoom = 48f;
        wider.ScrollToEnd();
        Assert.Equal(595f, EndPixel(wider), 3);
    }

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

    /// <summary>One paint pass as the chart host runs it, and a second where the first moved the view.</summary>
    private static void Painted(AnalysisSession session, ChartHostBinding host)
    {
        DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        if (session.ApplyFit(host.Binding!))
        {
            DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        }
    }

    /// <summary>How many pixels of the plot lie right of the newest bar's right edge.</summary>
    private static float Room(AnalysisSession session)
    {
        ChartViewState view = session.View;
        return view.PlotArea.Right - view.PixelAt(new Pt(session.Bars.Count * view.Pitch, 0f)).X;
    }

    [Fact]
    public void The_chart_keeps_room_right_of_its_newest_bar_with_a_replay_under_way_and_with_none()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        Assert.True(session.ChartShift);

        // The whole history, before any replay.
        Assert.Equal(AnalysisSession.ChartShiftRoom, session.View.EndRoom);
        Assert.Equal(48f, Room(session), 1);
        Assert.True(session.View.EndsAtTheLimit);

        session.Replay.Play();
        Painted(session, host);
        Assert.Equal(AnalysisSession.ChartShiftRoom, session.View.EndRoom);
        Assert.Equal(48f, Room(session), 1);
        Assert.True(session.View.EndsAtTheLimit);

        // Each bar played is followed with the same room.
        for (int bar = 0; bar < 3; bar++)
        {
            session.Replay.StepBar();
            Painted(session, host);
            Assert.Equal(48f, Room(session), 1);
        }

        // A view scrolled back is left where the trader put it.
        session.DragView(new Pt(200f, 0f), free: false);
        Painted(session, host);
        session.Replay.StepBar();
        Painted(session, host);
        Assert.False(session.View.EndsAtTheLimit);
        Assert.True(Room(session) < -100f);

        // Dragged forward again it stops at the room, and follows from there.
        session.DragView(new Pt(-600f, 0f), free: false);
        Assert.Equal(48f, Room(session), 1);
        session.Replay.StepBar();
        Painted(session, host);
        Assert.Equal(48f, Room(session), 1);

        // The whole history keeps the same room: where the view stands,
        // its bars run on through what was the replay's room, and a
        // drag to its newest bar stops the room short of the plot's edge.
        session.Replay.Stop();
        Painted(session, host);
        Assert.Equal(AnalysisSession.ChartShiftRoom, session.View.EndRoom);
        Assert.Equal(3300, session.Bars.Count);
        Assert.True(Room(session) < 0f, "the plot is empty right of the history's bars");
        session.DragView(new Pt(-100000f, 0f), free: false);
        Assert.Equal(48f, Room(session), 1);
        Assert.True(session.View.EndsAtTheLimit);

        // One switch, with no replay as with one: off, the view that
        // ended at the newest bar ends at the plot's edge, and on again
        // it has its room back.
        session.SetChartShift(false);
        Painted(session, host);
        Assert.Equal(0f, session.View.EndRoom);
        Assert.Equal(0f, Room(session), 1);
        session.SetChartShift(true);
        Painted(session, host);
        Assert.Equal(48f, Room(session), 1);
    }

    [Fact]
    public void A_replay_stopped_at_the_historys_end_keeps_its_room()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.Replay.Play();
        session.Replay.SetSpeed(60);
        while (session.Replay.IsPlaying)
        {
            session.Replay.Pulse();
        }

        Painted(session, host);
        Assert.True(session.Replay.AtEnd);
        Assert.Equal(48f, Room(session), 1);

        // There is no bar to come in where the room was: the history's
        // chart ends where the replay's did.
        float pan = session.View.ViewPan;
        session.Replay.Stop();
        Painted(session, host);
        Assert.Equal(48f, Room(session), 1);
        Assert.Equal(pan, session.View.ViewPan);
        Assert.True(session.View.EndsAtTheLimit);
    }

    [Fact]
    public void A_view_with_few_bars_is_fitted_with_the_room_kept_at_its_end()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(40));
        var host = new ChartHostBinding();
        host.Bind(session, ChartHeight);
        Painted(session, host);

        // Forty bars do not fill the plot: they are spread from its left
        // edge to the room, and not into it.
        ChartViewState view = session.View;
        Assert.Equal(view.PlotArea.X, view.PixelAt(new Pt(0f, 0f)).X, 1);
        Assert.Equal(48f, Room(session), 1);

        session.SetChartShift(false);
        session.FitView();
        Assert.Equal(0f, Room(session), 1);
    }

    [Fact]
    public void With_the_chart_shift_off_a_replay_ends_at_the_plots_edge_and_turning_it_on_makes_the_room()
    {
        AnalysisSession session = Fitted(out ChartHostBinding host);
        session.SetChartShift(false);
        session.Replay.Play();
        Painted(session, host);
        Assert.Equal(0f, session.View.EndRoom);
        Assert.Equal(0f, Room(session), 1);
        session.Replay.StepBar();
        Painted(session, host);
        Assert.Equal(0f, Room(session), 1);

        session.SetChartShift(true);
        Painted(session, host);
        Assert.Equal(48f, Room(session), 1);

        session.SetChartShift(false);
        Painted(session, host);
        Assert.Equal(0f, Room(session), 1);

        // A view scrolled back is not moved by the switch.
        session.DragView(new Pt(200f, 0f), free: false);
        float pan = session.View.ViewPan;
        session.SetChartShift(true);
        Painted(session, host);
        Assert.Equal(pan, session.View.ViewPan);
        Assert.False(session.View.EndsAtTheLimit);
    }

    [Fact]
    public void The_chart_shift_is_the_workspaces_choice_and_every_session_it_shows_takes_it()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        int announced = 0;
        editor.Changed += _ => announced++;
        Assert.True(editor.ChartShift);

        AnalysisSession pound = editor.Bind(Symbol.GBPUSD);
        Assert.True(pound.ChartShift);

        announced = 0;
        editor.ToggleChartShift();
        Assert.False(editor.ChartShift);
        Assert.False(pound.ChartShift);
        Assert.Equal(1, announced);

        AnalysisSession euro = editor.Bind(Symbol.EURUSD);
        Assert.False(euro.ChartShift);
        editor.ToggleChartShift();
        Assert.True(euro.ChartShift);

        // The session that was not shown takes the choice when it is shown again.
        Assert.False(pound.ChartShift);
        Assert.Same(pound, editor.Bind(Symbol.GBPUSD));
        Assert.True(pound.ChartShift);
    }

    [Fact]
    public void The_limit_on_the_view_is_the_workspaces_choice_and_every_session_it_shows_takes_it()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        Assert.True(editor.LimitView);

        AnalysisSession pound = editor.Bind(Symbol.GBPUSD);
        Assert.True(pound.View.LimitedView);

        editor.ToggleLimitView();
        Assert.False(editor.LimitView);
        Assert.False(pound.View.LimitedView);

        AnalysisSession euro = editor.Bind(Symbol.EURUSD);
        Assert.False(euro.View.LimitedView);
        editor.ToggleLimitView();
        Assert.True(euro.View.LimitedView);

        // The session that was not shown takes the choice when it is shown again.
        Assert.False(pound.View.LimitedView);
        Assert.Same(pound, editor.Bind(Symbol.GBPUSD));
        Assert.True(pound.View.LimitedView);
    }
}
