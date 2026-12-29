using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the two rules that keep a view on its bars: the
/// scroll that brings a series' end to the plot's right edge, and the
/// follow that scales the view with a plot whose size has changed.
/// </summary>
public class ChartViewFollowTests
{
    private static ChartViewState State()
        => new()
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 600f, 400f),
            DisplayLimit = new RectF(0f, 1.0f, 8000f, 0.5f),
        };

    private static float PixelX(ChartViewState state, float drawingX)
        => state.PixelAt(new Pt(drawingX, 1.0f)).X;

    [Fact]
    public void The_scroll_brings_the_end_of_a_series_wider_than_the_plot_to_its_right_edge()
    {
        // At rest the plot shows the series' first 600 units of 8000.
        ChartViewState state = State();
        state.ScrollToEnd();

        Assert.Equal(1f, state.ViewZoom, 5);
        Assert.Equal(643f, PixelX(state, 8000f), 3);
        Assert.Equal(43f, PixelX(state, 7400f), 3);

        // From anywhere in the series the scroll lands on the same view.
        state.Pan(new Pt(1000f, 0f), applySpaceLimit: false);
        state.ScrollToEnd();

        Assert.Equal(643f, PixelX(state, 8000f), 3);
    }

    [Fact]
    public void The_scroll_leaves_a_series_the_plot_holds_whole_where_it_is()
    {
        ChartViewState state = State();
        state.DisplayLimit = new RectF(0f, 1.0f, 400f, 0.5f);
        state.ScrollToEnd();

        // The series starts at the plot's left edge and ends inside it;
        // pulled to the right edge it would open a gap on the left.
        Assert.Equal(43f, PixelX(state, 0f), 3);
        Assert.Equal(443f, PixelX(state, 400f), 3);

        state.FitToScreen(true, true);
        state.ScrollToEnd();

        Assert.Equal(43f, PixelX(state, 0f), 3);
        Assert.Equal(643f, PixelX(state, 400f), 3);
    }

    [Fact]
    public void A_plot_that_changes_width_keeps_the_same_bars_in_view()
    {
        ChartViewState state = State();
        state.Zoom(new Pt(0f, 0f), 0.5f);
        state.Pan(new Pt(-700f, 0f), applySpaceLimit: false);
        RectF before = state.DrawingSpaceWindow();
        Assert.Equal(1400f, before.X, 3);
        Assert.Equal(1200f, before.Width, 3);

        bool followed = state.SyncGeometry(new PixelRect(43f, 5f, 900f, 400f), state.DisplayLimit);

        // Half as wide again: the scale and the offset grow by that much,
        // so the plot's two edges show the bars they showed.
        Assert.True(followed);
        Assert.Equal(0.75f, state.ViewZoom, 5);
        Assert.Equal(1400f, state.DrawingSpaceWindow().X, 3);
        Assert.Equal(1200f, state.DrawingSpaceWindow().Width, 3);
        Assert.Equal(900f, state.PlotArea.Width);

        followed = state.SyncGeometry(new PixelRect(43f, 5f, 450f, 400f), state.DisplayLimit);

        Assert.True(followed);
        Assert.Equal(0.375f, state.ViewZoom, 5);
        Assert.Equal(1400f, state.DrawingSpaceWindow().X, 3);
        Assert.Equal(1200f, state.DrawingSpaceWindow().Width, 3);
    }

    [Fact]
    public void A_plot_too_narrow_for_its_bars_at_a_pixel_each_keeps_the_newest_of_them()
    {
        // Fitted and scrolled, a thousand bars show their newest 600 at a
        // pixel each.
        ChartViewState state = State();
        state.FitToScreen(true, true);
        state.ScrollToEnd();
        Assert.Equal(0.125f, state.ViewZoom, 5);
        Assert.Equal(3200f, state.DrawingSpaceWindow().X, 3);

        bool followed = state.SyncGeometry(new PixelRect(43f, 5f, 300f, 400f), state.DisplayLimit);

        // Half the width cannot hold them at half a pixel each: the scale
        // stays at the floor, the newest 300 keep the right edge and the
        // older 300 give way.
        Assert.True(followed);
        Assert.Equal(0.125f, state.ViewZoom, 5);
        Assert.Equal(343f, PixelX(state, 8000f), 3);
        Assert.Equal(5600f, state.DrawingSpaceWindow().X, 3);
    }

    [Fact]
    public void A_plot_that_changes_height_keeps_the_same_prices_in_view()
    {
        ChartViewState state = State();
        state.Pan(new Pt(0f, 40f), applySpaceLimit: false);
        RectF before = state.DrawingSpaceWindow();

        bool followed = state.SyncGeometry(new PixelRect(43f, 5f, 600f, 800f), state.DisplayLimit);

        // Twice as tall: the vertical offset doubles with the scale, so
        // the plot's top and bottom show the prices they showed.
        Assert.True(followed);
        Assert.Equal(80f, state.ViewPanY, 3);
        Assert.Equal(before.Y, state.DrawingSpaceWindow().Y, 4);
        Assert.Equal(before.Top, state.DrawingSpaceWindow().Top, 4);
        Assert.Equal(before.X, state.DrawingSpaceWindow().X, 3);
    }

    [Fact]
    public void The_first_geometry_and_an_unchanged_plot_move_nothing()
    {
        var state = new ChartViewState();
        var plot = new PixelRect(43f, 5f, 600f, 400f);

        // A view that has never been painted has no size to follow from.
        Assert.False(state.SyncGeometry(plot, new RectF(0f, 1.0f, 8000f, 0.5f)));
        Assert.Equal(plot, state.PlotArea);
        Assert.Equal(8000f, state.DisplayLimit.Width);
        Assert.Equal(1f, state.ViewZoom, 5);
        Assert.Equal(0f, state.ViewPan, 5);

        // The same plot over a new series is the fit's business, not the
        // follow's.
        Assert.False(state.SyncGeometry(plot, new RectF(0f, 1.0f, 400f, 0.5f)));
        Assert.Equal(400f, state.DisplayLimit.Width);
        Assert.Equal(1f, state.ViewZoom, 5);
        Assert.Equal(0f, state.ViewPan, 5);
    }
}
