using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for fitting the drawing space to the screen: the
/// default fit, the one-pixel-per-bar floor, the invalid rectangles that
/// stop the operation, and a custom rectangle fitted on both axes.
/// </summary>
public class ChartFitTests
{
    private static ChartViewState State()
        => new()
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 597f, 435f),
            DisplayLimit = new RectF(0f, 0f, 800f, 100f),
        };

    private static float PixelX(ChartViewState state, float drawingX)
        => state.PlotArea.X + state.ViewPan + state.ViewZoom * drawingX;

    private static float PixelY(ChartViewState state, float drawingY)
        => state.PlotArea.Y + state.PriceScale * state.DisplayLimit.Top
           + state.ViewPanY
           - state.ViewZoomY * state.PriceScale * drawingY;

    [Fact]
    public void The_default_fit_fills_the_plot_area_with_the_display_limit()
    {
        ChartViewState state = State();
        state.Zoom(new Pt(400f, 0f), 4f);
        state.Pan(new Pt(-100f, 20f), applySpaceLimit: false);

        state.FitToScreen(true, true);

        Assert.Equal(43f, PixelX(state, 0f), 4);
        Assert.Equal(640f, PixelX(state, 800f), 3);
        Assert.Equal(5f, PixelY(state, 100f), 4);
        Assert.Equal(440f, PixelY(state, 0f), 4);
    }

    [Fact]
    public void The_fit_zoom_is_floored_at_one_pixel_per_bar()
    {
        ChartViewState state = State();
        state.DisplayLimit = new RectF(0f, 0f, 16000f, 100f);

        // 16 000 drawing units fit into 597 pixels only by shrinking the
        // bars below one pixel, so the floor holds the scale and the left
        // edge is still placed at the plot area's left edge.
        state.FitToScreen(true, true, state.DisplayLimit);

        Assert.Equal(0.125f, state.ViewZoom, 5);
        Assert.Equal(43f, PixelX(state, 0f), 4);
    }

    [Fact]
    public void An_invalid_rectangle_stops_the_operation()
    {
        foreach (var invalid in new[]
                 {
                     new RectF(0f, 0f, 0f, 50f),
                     new RectF(0f, 0f, 400f, float.NaN),
                     new RectF(0f, 0f, float.PositiveInfinity, 50f),
                 })
        {
            ChartViewState state = State();
            state.Zoom(new Pt(400f, 0f), 3f);
            float zoom = state.ViewZoom;
            float pan = state.ViewPan;
            float zoomY = state.ViewZoomY;
            float panY = state.ViewPanY;

            state.FitToScreen(true, true, invalid);

            Assert.Equal(zoom, state.ViewZoom, 5);
            Assert.Equal(pan, state.ViewPan, 5);
            Assert.Equal(zoomY, state.ViewZoomY, 5);
            Assert.Equal(panY, state.ViewPanY, 5);
        }
    }

    [Fact]
    public void A_custom_rectangle_is_fitted_on_the_requested_axes()
    {
        ChartViewState state = State();

        state.FitToScreen(true, true, new RectF(200f, 25f, 400f, 50f));

        Assert.Equal(43f, PixelX(state, 200f), 4);
        Assert.Equal(640f, PixelX(state, 600f), 3);
        Assert.Equal(440f, PixelY(state, 25f), 4);
        Assert.Equal(5f, PixelY(state, 75f), 4);
    }
}
