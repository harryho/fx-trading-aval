using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the rule that keeps a series' end at the plot's
/// right edge: a zoom keeps the end of a view that ends there, no zoom and
/// no limited pan leaves plot empty beyond it, and everywhere else a zoom
/// keeps its centre.
/// </summary>
public class ChartViewEndTests
{
    private static ChartViewState State(float seriesWidth = 8000f)
        => new()
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 600f, 400f),
            DisplayLimit = new RectF(0f, 1.0f, seriesWidth, 0.5f),
        };

    private static float PixelX(ChartViewState state, float drawingX)
        => state.PixelAt(new Pt(drawingX, 1.0f)).X;

    /// <summary>
    /// The drawing-space point at the plot's top-left corner, where the
    /// menu's zooms and the wheel's with Control held are centred.
    /// </summary>
    private static Pt Corner(ChartViewState state)
    {
        RectF window = state.DrawingSpaceWindow();
        return new Pt(window.X, window.Top);
    }

    [Fact]
    public void A_view_ends_at_its_limit_while_the_series_end_is_within_half_a_pixel_of_the_plots_right_edge()
    {
        // At rest the plot shows the first 600 units of 8000.
        ChartViewState state = State();
        Assert.False(state.EndsAtTheLimit);

        state.ScrollToEnd();
        Assert.True(state.EndsAtTheLimit);

        // Half a pixel past the edge, and half a pixel short of it.
        state.Pan(new Pt(0.5f, 0f), applySpaceLimit: false);
        Assert.True(state.EndsAtTheLimit);
        state.Pan(new Pt(-1f, 0f), applySpaceLimit: false);
        Assert.True(state.EndsAtTheLimit);

        // A pixel and a half short of it, and as far past it.
        state.Pan(new Pt(-1f, 0f), applySpaceLimit: false);
        Assert.False(state.EndsAtTheLimit);
        state.Pan(new Pt(3f, 0f), applySpaceLimit: false);
        Assert.False(state.EndsAtTheLimit);
    }

    [Fact]
    public void A_zoom_of_a_view_that_ends_at_its_limit_keeps_the_end_at_the_plots_right_edge()
    {
        // Four pixels a bar: the newest 150 bars of a thousand.
        ChartViewState state = State();
        state.Zoom(new Pt(0f, 0f), 0.5f);
        state.ScrollToEnd();
        Assert.Equal(43f, PixelX(state, 6800f), 3);
        Assert.Equal(643f, PixelX(state, 8000f), 3);

        // In: about the corner alone, the newest 75 bars would leave by
        // the right edge. The end stays and the plot holds the newer half
        // of what it held.
        state.ZoomAcross(Corner(state), 2f, endKept: true);

        Assert.Equal(1f, state.ViewZoom, 5);
        Assert.Equal(643f, PixelX(state, 8000f), 3);
        Assert.Equal(43f, PixelX(state, 7400f), 3);

        // Out: about the corner alone, the series would end 450 pixels
        // short of the edge. The end stays and older bars come in from
        // the left.
        state.ZoomAcross(Corner(state), 0.25f, endKept: true);

        Assert.Equal(0.25f, state.ViewZoom, 5);
        Assert.Equal(643f, PixelX(state, 8000f), 3);
        Assert.Equal(43f, PixelX(state, 5600f), 3);
        Assert.True(state.EndsAtTheLimit);
    }

    [Fact]
    public void A_zoom_out_that_leaves_the_plot_wider_than_the_series_puts_the_empty_plot_on_the_left()
    {
        // A hundred bars, fitted: the series fills the plot edge to edge.
        ChartViewState state = State(seriesWidth: 800f);
        state.FitToScreen(true, true);
        Assert.Equal(0.75f, state.ViewZoom, 5);
        Assert.True(state.EndsAtTheLimit);

        state.ZoomAcross(Corner(state), 0.5f, endKept: true);

        // Half as wide, and the series keeps the plot's right half.
        Assert.Equal(0.375f, state.ViewZoom, 5);
        Assert.Equal(343f, PixelX(state, 0f), 3);
        Assert.Equal(643f, PixelX(state, 800f), 3);

        // Zoomed in again it fills the plot as it did.
        state.ZoomAcross(Corner(state), 2f, endKept: true);

        Assert.Equal(0.75f, state.ViewZoom, 5);
        Assert.Equal(43f, PixelX(state, 0f), 3);
        Assert.Equal(643f, PixelX(state, 800f), 3);
    }

    [Fact]
    public void Away_from_the_limit_a_zoom_keeps_its_centre()
    {
        // Among the older bars: the plot shows the units 2000 to 3200.
        ChartViewState state = State();
        state.Zoom(new Pt(0f, 0f), 0.5f);
        state.Pan(new Pt(-1000f, 0f), applySpaceLimit: false);
        Assert.False(state.EndsAtTheLimit);
        Assert.Equal(2000f, state.DrawingSpaceWindow().X, 3);

        state.ZoomAcross(Corner(state), 2f, endKept: true);

        Assert.Equal(1f, state.ViewZoom, 5);
        Assert.Equal(2000f, state.DrawingSpaceWindow().X, 3);

        state.ZoomAcross(Corner(state), 0.25f, endKept: true);

        Assert.Equal(0.25f, state.ViewZoom, 5);
        Assert.Equal(2000f, state.DrawingSpaceWindow().X, 3);
        Assert.Equal(4400f, state.DrawingSpaceWindow().Right, 3);
    }

    [Fact]
    public void A_zoom_out_that_would_pass_the_limit_ends_at_it()
    {
        // Eight pixels a bar, 400 units short of the series' end.
        ChartViewState state = State();
        state.Pan(new Pt(-7000f, 0f), applySpaceLimit: false);
        Assert.Equal(7600f, state.DrawingSpaceWindow().Right, 3);

        // Twice as much in view from the same left edge would reach 200
        // units past the end, and leave 100 pixels of the plot empty.
        state.ZoomAcross(Corner(state), 0.5f, endKept: true);

        Assert.Equal(0.5f, state.ViewZoom, 5);
        Assert.Equal(643f, PixelX(state, 8000f), 3);
        Assert.Equal(6800f, state.DrawingSpaceWindow().X, 3);
    }

    [Fact]
    public void A_zoom_about_a_centre_of_the_traders_choosing_keeps_that_centre_at_the_limit_too()
    {
        ChartViewState state = State();
        state.Zoom(new Pt(0f, 0f), 0.5f);
        state.ScrollToEnd();
        Assert.Equal(343f, PixelX(state, 7400f), 3);

        // In, about the bar half way across: it stays where it is and
        // the newest bars leave by the right edge.
        state.ZoomAcross(new Pt(7400f, 1.25f), 2f, endKept: false);

        Assert.Equal(1f, state.ViewZoom, 5);
        Assert.Equal(343f, PixelX(state, 7400f), 3);
        Assert.Equal(943f, PixelX(state, 8000f), 3);
        Assert.False(state.EndsAtTheLimit);

        // Out about the same bar would leave 150 pixels empty beyond the
        // series' end. No zoom leaves that: the view ends at the limit.
        state.ZoomAcross(new Pt(7400f, 1.25f), 0.25f, endKept: false);

        Assert.Equal(0.25f, state.ViewZoom, 5);
        Assert.Equal(643f, PixelX(state, 8000f), 3);
    }

    [Fact]
    public void At_the_floor_a_zoom_out_moves_nothing_and_one_that_crosses_it_stops_there_with_the_end_kept()
    {
        // One pixel a bar: the newest 600 bars of a thousand.
        ChartViewState state = State();
        state.Zoom(new Pt(0f, 0f), 0.125f);
        state.ScrollToEnd();
        float pan = state.ViewPan;

        state.ZoomAcross(Corner(state), 0.5f, endKept: true);

        Assert.Equal(0.125f, state.ViewZoom, 6);
        Assert.Equal(pan, state.ViewPan, 3);

        // From a little above the floor the zoom stops at it.
        ChartViewState other = State();
        other.Zoom(new Pt(0f, 0f), 0.2f);
        other.ScrollToEnd();

        other.ZoomAcross(Corner(other), 0.5f, endKept: true);

        Assert.Equal(0.125f, other.ViewZoom, 6);
        Assert.Equal(643f, PixelX(other, 8000f), 2);
        Assert.Equal(43f, PixelX(other, 3200f), 2);
    }

    [Fact]
    public void A_limited_pan_leaves_a_series_the_plot_holds_whole_at_the_plots_right_edge()
    {
        // A hundred bars drawn half the plot wide, in its right half.
        ChartViewState state = State(seriesWidth: 800f);
        state.FitToScreen(true, true);
        state.ZoomAcross(Corner(state), 0.5f, endKept: true);
        Assert.Equal(343f, PixelX(state, 0f), 3);

        // Nothing lies beyond either edge of the plot. The limit alone
        // would carry the series to the plot's left edge and leave its
        // right half empty.
        state.PanAcross(new Pt(-120f, 0f), applySpaceLimit: true);

        Assert.Equal(343f, PixelX(state, 0f), 3);
        Assert.Equal(643f, PixelX(state, 800f), 3);

        state.PanAcross(new Pt(120f, 0f), applySpaceLimit: true);

        Assert.Equal(343f, PixelX(state, 0f), 3);
        Assert.Equal(643f, PixelX(state, 800f), 3);
    }

    [Fact]
    public void A_free_pan_is_the_traders_own_and_may_leave_the_limit()
    {
        ChartViewState state = State(seriesWidth: 800f);
        state.FitToScreen(true, true);
        state.ZoomAcross(Corner(state), 0.5f, endKept: true);

        state.PanAcross(new Pt(-120f, 0f), applySpaceLimit: false);

        Assert.Equal(223f, PixelX(state, 0f), 3);
        Assert.Equal(523f, PixelX(state, 800f), 3);
        Assert.False(state.EndsAtTheLimit);
    }

    [Fact]
    public void Where_the_series_is_wider_than_the_plot_a_limited_pan_is_the_limits_own()
    {
        // Among the older bars of a series the plot cannot hold, the
        // limit's four clamps decide and the end rule adds nothing: to
        // the series' end and past it, a little way back, and past its
        // start.
        foreach (float drag in new[] { -900f, -200f, 150f, 5000f })
        {
            ChartViewState limited = State();
            limited.Zoom(new Pt(0f, 0f), 0.5f);
            limited.Pan(new Pt(-3000f, 0f), applySpaceLimit: false);
            ChartViewState across = State();
            across.Zoom(new Pt(0f, 0f), 0.5f);
            across.Pan(new Pt(-3000f, 0f), applySpaceLimit: false);

            limited.Pan(new Pt(drag, 7f), applySpaceLimit: true);
            across.PanAcross(new Pt(drag, 7f), applySpaceLimit: true);

            Assert.Equal(limited.ViewPan, across.ViewPan, 4);
            Assert.Equal(limited.ViewPanY, across.ViewPanY, 4);
        }
    }
}
