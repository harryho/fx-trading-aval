using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for panning: the pixel delta, the four-way clamp, and
/// the two negate cases - one per axis, each refusing the drag that would
/// push the window further past the limit it already fills.
/// </summary>
public class ChartPanTests
{
    private static ChartViewState State()
        => new()
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 597f, 435f),
            DisplayLimit = new RectF(0f, 0f, 800f, 100f),
        };

    [Fact]
    public void Panning_moves_the_view_by_the_pixel_delta_and_is_not_rescaled_by_the_zoom()
    {
        ChartViewState state = State();
        state.Pan(new Pt(50f, 0f), applySpaceLimit: false);
        Assert.Equal(50f, state.ViewPan, 5);

        state.Pan(new Pt(0f, -7f), applySpaceLimit: false);
        Assert.Equal(-7f, state.ViewPanY, 5);

        // A zoom never re-scales a pan: the drag stays the offset the zoom
        // is added to, not a factor the zoom multiplies.
        ChartViewState zoomed = State();
        zoomed.Zoom(new Pt(400f, 0f), 3f);
        float afterZoom = zoomed.ViewPan;
        zoomed.Pan(new Pt(10f, 0f), applySpaceLimit: false);
        Assert.Equal(afterZoom + 10f, zoomed.ViewPan, 5);
        Assert.Equal(-790f, zoomed.ViewPan, 5);
    }

    [Fact]
    public void Panning_is_clamped_on_the_left_edge()
    {
        ChartViewState state = State();
        state.Pan(new Pt(200f, 0f), applySpaceLimit: true);
        Assert.Equal(0f, state.ViewPan, 5);
    }

    [Fact]
    public void Panning_is_clamped_at_the_right_edge_by_the_limit_correction()
    {
        ChartViewState state = State();
        state.Pan(new Pt(-300f, 0f), applySpaceLimit: true);

        // The window (597 wide) is narrower than the limit (800), so the
        // correction pins the window's right edge at the limit's right
        // edge: 300 + 597 - 800 = 97 drawing units back.
        Assert.Equal(-203f, state.ViewPan, 5);
    }

    [Fact]
    public void The_right_edge_negates_the_drag_when_the_window_fills_the_limit()
    {
        ChartViewState state = State();
        state.Zoom(new Pt(300f, 0f), 0.5f);
        state.Zoom(new Pt(300f, 0f), 0.5f);
        state.Zoom(new Pt(300f, 0f), 0.5f);
        Assert.Equal(0.125f, state.ViewZoom, 5);

        // At the floor the window (597 / 0.125 = 4776) is wider than the
        // limit. Parked so its left edge sits inside the limit ([300, 5076]
        // against [0, 800]), a leftward drag reaches the right edge's
        // special case and is undone rather than corrected: the negate
        // restores the pan the park left exactly.
        state.Pan(new Pt(-300f, 0f), applySpaceLimit: false);
        state.Pan(new Pt(-10f, 0f), applySpaceLimit: true);
        Assert.Equal(-37.5f, state.ViewPan, 5);
    }

    [Fact]
    public void Panning_is_clamped_on_the_top_edge()
    {
        ChartViewState state = State();

        // The automatic price fit fills the limit vertically, so a downward
        // drag past the top edge is corrected straight back.
        state.Pan(new Pt(0f, 10f), applySpaceLimit: true);
        Assert.Equal(0f, state.ViewPanY, 5);
    }

    [Fact]
    public void The_bottom_edge_correction_clamps_a_short_window()
    {
        ChartViewState state = State();
        state.ZoomVertical(new Pt(0f, 50f), 2f);

        // The zoom parks the view at 217.5 and the window is 50 drawing
        // units tall against a 100-unit limit. Dragging up 220 pixels puts
        // its bottom below the limit; the correction lifts it back.
        state.Pan(new Pt(0f, -220f), applySpaceLimit: true);
        Assert.Equal(0f, state.ViewPanY, 5);
    }

    [Fact]
    public void The_bottom_edge_negates_an_upward_drag_when_the_window_is_taller_than_the_limit()
    {
        ChartViewState state = State();
        state.ZoomVertical(new Pt(0f, 50f), 0.25f);

        // The zoom parks the view at -163.125 and the window is now 400
        // units tall against a 100-unit limit. Drag up 330 with the limit
        // off, then nudge with the limit on: the bottom edge's special case
        // refuses the drag that would push the window further past the limit
        // it already fills, and only that one.
        state.Pan(new Pt(0f, -330f), applySpaceLimit: false);

        // An upward drag is refused: the translation just made is undone.
        state.Pan(new Pt(0f, -1f), applySpaceLimit: true);
        Assert.Equal(-493.125f, state.ViewPanY, 5);

        // A downward drag is not refused: it brings the data back into view.
        state.Pan(new Pt(0f, 1f), applySpaceLimit: true);
        Assert.Equal(-493.125f + 1f, state.ViewPanY, 5);
    }
}
