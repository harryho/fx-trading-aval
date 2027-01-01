using System;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Prices zoomed by hand, on the bundled history and with no chart host:
/// they stay through the trader's moves across, as MetaTrader 4's fixed
/// scale and TradingView's scale set by hand do, and go at a fit, at the
/// newest bar, with the limit held again and with another period.
/// </summary>
public class HandScaleTests
{
    private const int ChartWidth = 720;
    private const int ChartHeight = 539;

    private static AnalysisSession Bundled(out ChartHostBinding host)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.SetChartShift(false);
        session.LoadBars(DrawingFixture.BundledBars());
        host = new ChartHostBinding();
        host.Bind(session, ChartHeight);
        DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        session.ApplyFit(host.Binding!);
        return session;
    }

    private static Pt Inside(AnalysisSession session) => new(session.View.PlotArea.X + 100f, session.View.PlotArea.Y + 100f);

    private static RectF ZoomedIn(AnalysisSession session, int notches = 3)
    {
        for (int notch = 0; notch < notches; notch++)
        {
            Assert.True(session.WheelView(1f, new GestureModifiers(false, true), Inside(session)));
        }

        Assert.False(session.PricesFollowTheBars);
        return session.View.DrawingSpaceWindow();
    }

    private static void AssertThePricesStand(RectF set, RectF now, string when)
        => Assert.True(
            Math.Abs(now.Y - set.Y) <= 0.00002f && Math.Abs(now.Top - set.Top) <= 0.00002f,
            $"{when}: the prices went from {set.Y:0.00000}-{set.Top:0.00000} to {now.Y:0.00000}-{now.Top:0.00000}");

    [Fact]
    public void A_drag_across_keeps_prices_zoomed_by_hand_and_its_upright_part_carries_them_at_their_scale()
    {
        AnalysisSession session = Bundled(out _);
        ChartViewState view = session.View;
        RectF zoomed = ZoomedIn(session);

        session.DragView(new Pt(200f, 0f), free: false);
        RectF dragged = view.DrawingSpaceWindow();
        Assert.True(dragged.X < zoomed.X, "the drag moved no bar");
        AssertThePricesStand(zoomed, dragged, "a drag across");
        Assert.False(session.PricesFollowTheBars);

        // Down by fifty pixels: the plot shows prices fifty pixels'
        // worth higher, as high as it was before.
        session.DragView(new Pt(0f, 50f), free: false);
        RectF lowered = view.DrawingSpaceWindow();
        float perPixel = zoomed.Height / view.PlotArea.Height;
        Assert.Equal(zoomed.Y + (50f * perPixel), lowered.Y, 4);
        Assert.Equal(zoomed.Height, lowered.Height, 4);
        Assert.False(session.PricesFollowTheBars);
    }

    [Theory]
    [InlineData("wheel pan")]
    [InlineData("wheel zoom across")]
    [InlineData("menu zoom in")]
    [InlineData("menu zoom out")]
    public void A_move_across_by_the_wheel_or_the_menu_keeps_prices_zoomed_by_hand(string move)
    {
        AnalysisSession session = Bundled(out _);
        ChartViewState view = session.View;
        RectF fitted = view.DrawingSpaceWindow();
        session.ZoomView(new Pt(fitted.X + (fitted.Width / 2f), fitted.Y + (fitted.Height / 2f)), 4f);
        session.DragView(new Pt(200f, 0f), free: false);
        RectF zoomed = ZoomedIn(session);
        Pt inside = Inside(session);
        RectF across = view.DrawingSpaceWindow();
        Pt centre = new(across.X + (across.Width / 2f), across.Y + (across.Height / 2f));

        bool taken = move switch
        {
            "wheel pan" => session.WheelView(-1f, new GestureModifiers(false, false), inside),
            "wheel zoom across" => session.WheelView(1f, new GestureModifiers(true, false), inside),
            "menu zoom in" => Run(() => session.ZoomView(centre, 2f)),
            _ => Run(() => session.ZoomView(centre, 0.5f)),
        };

        Assert.True(taken);
        RectF moved = view.DrawingSpaceWindow();
        Assert.False(moved.X == across.X && moved.Width == across.Width, $"{move} moved no bar");
        AssertThePricesStand(zoomed, moved, move);
        Assert.False(session.PricesFollowTheBars);
    }

    private static bool Run(Action act)
    {
        act();
        return true;
    }

    [Theory]
    [InlineData("fit screen")]
    [InlineData("newest bar")]
    [InlineData("limit view held again")]
    [InlineData("another period")]
    public void A_fit_the_newest_bar_the_limit_held_again_and_another_period_let_prices_zoomed_by_hand_go(string route)
    {
        AnalysisSession session = Bundled(out ChartHostBinding host);
        ChartViewState view = session.View;
        session.DragView(new Pt(300f, 0f), free: false);
        RectF zoomed = ZoomedIn(session);

        switch (route)
        {
            case "fit screen":
                session.FitView();
                break;
            case "newest bar":
                session.GoToTheNewestBar();
                break;
            case "limit view held again":
                session.SetLimitedView(false);
                Assert.False(session.PricesFollowTheBars);
                session.SetLimitedView(true);
                break;
            default:
                session.SetPeriod(Interval.MIN5);
                host.Bind(session, ChartHeight);
                DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
                session.ApplyFit(host.Binding!);
                break;
        }

        Assert.True(session.PricesFollowTheBars, $"{route} kept the prices");
        RectF window = view.DrawingSpaceWindow();
        RectF limit = view.DisplayLimit;
        Assert.True(window.Y >= limit.Y - 0.00002f && window.Top <= limit.Top + 0.00002f, $"{route}: the prices are not the bars' own");
        Assert.False(Math.Abs(window.Y - zoomed.Y) <= 0.00002f && Math.Abs(window.Top - zoomed.Top) <= 0.00002f, $"{route}: the prices are still the ones the trader zoomed to");
    }

    [Fact]
    public void The_auto_fit_command_holds_the_prices_the_plot_shows_and_fits_held_prices_again()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.SetChartShift(false);
        session.LoadBars(DrawingFixture.BundledBars());
        var host = new ChartHostBinding();
        host.Bind(session, ChartHeight);
        DrawingFixture.Paint(session, out _, ChartWidth, ChartHeight).Dispose();
        session.ApplyFit(host.Binding!);
        ChartViewState view = session.View;
        int changes = 0;
        editor.Changed += _ => changes++;

        Assert.True(editor.AutoFitPrices);
        RectF fitted = view.DrawingSpaceWindow();
        editor.ToggleAutoFitPrices();
        Assert.False(editor.AutoFitPrices);
        Assert.Equal(1, changes);

        // Held where they were: a drag across now leaves them.
        session.DragView(new Pt(600f, 0f), free: false);
        AssertThePricesStand(fitted, view.DrawingSpaceWindow(), "held prices dragged across");

        editor.ToggleAutoFitPrices();
        Assert.True(editor.AutoFitPrices);
        Assert.Equal(2, changes);
        RectF refitted = view.DrawingSpaceWindow();
        Assert.False(Math.Abs(refitted.Y - fitted.Y) <= 0.00002f && Math.Abs(refitted.Top - fitted.Top) <= 0.00002f, "the prices were not fitted to the bars now in view");
    }

    [Fact]
    public void A_drag_up_or_down_with_the_limit_on_leaves_some_of_the_charts_own_prices_in_the_plot()
    {
        AnalysisSession session = Bundled(out _);
        ChartViewState view = session.View;
        ZoomedIn(session);
        RectF limit = view.DisplayLimit;
        float far = view.PlotArea.Height * 100f;

        session.DragView(new Pt(0f, far), free: false);
        RectF raised = view.DrawingSpaceWindow();
        Assert.True(raised.Top > limit.Top, "the drag down did not carry the prices up");
        Assert.True(raised.Y <= limit.Top + 1e-4f, $"the plot shows {raised.Y}..{raised.Top}, above every price of the chart's ({limit.Y}..{limit.Top})");

        session.DragView(new Pt(0f, -2f * far), free: false);
        RectF lowered = view.DrawingSpaceWindow();
        Assert.True(lowered.Y < limit.Y, "the drag up did not carry the prices down");
        Assert.True(lowered.Top >= limit.Y - 1e-4f, $"the plot shows {lowered.Y}..{lowered.Top}, below every price of the chart's ({limit.Y}..{limit.Top})");
        Assert.False(session.PricesFollowTheBars);

        // With Control held the drag goes where the trader takes it.
        session.DragView(new Pt(0f, -2f * far), free: true);
        Assert.True(view.DrawingSpaceWindow().Top < limit.Y, "a free drag was held to the chart's prices");
    }

    [Fact]
    public void A_plot_dragged_far_past_the_bars_has_upright_lines_no_further_than_the_ladders_reach()
    {
        AnalysisSession session = Bundled(out _);
        ChartViewState view = session.View;
        session.SetLimitedView(false);
        RectF limit = view.DisplayLimit;
        float reach = limit.Right + (limit.Width * ChartSurfaceBuilder.LadderReach);

        // Near the bars the lines run on into the room past them.
        session.DragView(new Pt(-view.PlotArea.Width, 0f), free: true);
        DrawingFixture.Paint(session, out ChartSurface near, ChartWidth, ChartHeight).Dispose();
        Assert.Contains(near.Panes[0].GridLines, line => line.X1 == line.X2 && line.X1 > limit.Right);

        // Far past the reach a paint draws none, rather than every line
        // between the bars and the plot.
        for (int drag = 0; drag < 100 && view.DrawingSpaceWindow().X <= reach; drag++)
        {
            session.DragView(new Pt(-view.PlotArea.Width * 1000f, 0f), free: true);
        }

        Assert.True(view.DrawingSpaceWindow().X > reach, "the drag did not carry the plot past the reach");

        DrawingFixture.Paint(session, out ChartSurface far, ChartWidth, ChartHeight).Dispose();
        float[] upright = far.Panes[0].GridLines.Where(line => line.X1 == line.X2).Select(line => line.X1).ToArray();
        Assert.True(upright.Length == 0, $"{upright.Length} upright lines past the reach, the first at {upright.FirstOrDefault()} and the reach at {reach}");
    }
}
