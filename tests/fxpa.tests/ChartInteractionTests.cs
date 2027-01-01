using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the chart's view state: zooming about a centre,
/// the one-pixel-per-bar floor, unbounded zoom-in, and the composed
/// mapping the drawing model consumes.
/// </summary>
public class ChartInteractionTests
{
    private const float ItemWidth = 6f;
    private const float ItemMargin = 2f;

    private static ChartViewState State()
    {
        var state = new ChartViewState
        {
            ItemWidth = ItemWidth,
            ItemMargin = ItemMargin,
            PlotArea = new PixelRect(43f, 5f, 597f, 435f),
            DisplayLimit = new RectF(0f, 0f, 800f, 100f),
        };
        return state;
    }

    private static float PixelX(ChartViewState state, float drawingX)
        => state.PlotArea.X + state.ViewPan + state.ViewZoom * drawingX;

    [Fact]
    public void Zooming_about_a_centre_keeps_the_centres_pixel_fixed()
    {
        ChartViewState state = State();
        Pt centre = new(200f, 0f);
        float before = PixelX(state, centre.X);

        state.Zoom(centre, 2f);

        Assert.Equal(before, PixelX(state, centre.X), 5);
        Assert.Equal(43f - 200f + 400f, PixelX(state, centre.X), 5);

        // The clamped case: a zoom-out that would cross the floor stops at
        // the floor and the centre's pixel stays exactly where it was.
        float atZoom = PixelX(state, centre.X);
        state.Zoom(centre, 0.05f);

        Assert.Equal(0.125f, state.ViewZoom, 5);
        Assert.Equal(atZoom, PixelX(state, centre.X), 5);
    }

    [Fact]
    public void Zooming_multiplies_the_distance_between_neighbouring_bars()
    {
        ChartViewState state = State();

        float before = PixelX(state, 8f) - PixelX(state, 0f);
        Assert.Equal(8f, before, 5);

        state.Zoom(new Pt(0f, 0f), 2f);
        float after = PixelX(state, 8f) - PixelX(state, 0f);
        Assert.Equal(16f, after, 5);
    }

    [Fact]
    public void Zooming_out_stops_at_one_pixel_per_bar()
    {
        ChartViewState state = State();
        Pt centre = new(300f, 0f);

        state.Zoom(centre, 0.5f);
        state.Zoom(centre, 0.5f);
        state.Zoom(centre, 0.5f);
        Assert.Equal(1f, state.ViewZoom * state.Pitch, 5);
        float centrePixel = PixelX(state, centre.X);
        float bar0Pixel = PixelX(state, 0f);

        state.Zoom(centre, 0.5f);
        state.Zoom(centre, 0.5f);
        Assert.Equal(0.125f, state.ViewZoom, 5);
        Assert.True(state.ViewZoom * state.Pitch >= 1f, "the bar's pixel width fell below one pixel");

        // The clamped zoom-outs are exact no-ops: the view rests at the
        // floor and neither the scaling centre nor the content moves —
        // a clean stop, with no residual shift and no compounding walk.
        Assert.Equal(centrePixel, PixelX(state, centre.X), 5);
        Assert.Equal(bar0Pixel, PixelX(state, 0f), 5);
    }

    [Fact]
    public void Zooming_in_is_unbounded()
    {
        ChartViewState state = State();
        Pt centre = new(300f, 0f);

        for (int i = 0; i < 20; i++)
        {
            state.Zoom(centre, 2f);
        }

        Assert.Equal(1048576f, state.ViewZoom, 3);
    }

    [Fact]
    public void The_state_mapping_and_the_core_transform_agree()
    {
        ChartViewState state = State();
        state.Zoom(new Pt(200f, 0f), 1.5f);

        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));
        chart.MainPane.ItemWidth = ItemWidth;
        chart.MainPane.ItemMargin = ItemMargin;

        var bars = new List<Bar>();
        for (int i = 0; i < 100; i++)
        {
            bars.Add(new Bar(DateTime.Today.AddDays(i), 1.1d, 1.2d, 1.0d, 1.15d, 0d));
        }

        var request = new ChartSurfaceRequest
        {
            Bars = bars,
            FirstBar = 0,
            BarCount = 100,
            OriginIndex = 0,
            PixelWidth = 640,
            PixelHeight = 480,
            MeasuredSampleWidth = 38,
            ViewZoom = state.ViewZoom,
            ViewPan = state.ViewPan,
        };

        PaneSurface pane = new ChartSurfaceBuilder(chart).Build(request).Panes[0];
        Assert.Equal(state.PlotArea.X, pane.PlotArea.X);
        Assert.Equal(1.5f, state.ViewZoom, 5);

        foreach (float drawingX in new[] { 0f, 137f, 400f, 792f })
        {
            float expectedX = state.PlotArea.X + state.ViewPan + state.ViewZoom * drawingX;
            float actualX = DrawingSpace.ToPixels(pane.Transform, new Pt(drawingX, 0f)).X;
            Assert.Equal(expectedX, actualX, 4);
        }
    }

    [Fact]
    public void The_pointer_back_maps_to_the_drawing_point_the_forward_mapping_ate()
    {
        ChartViewState state = State();
        state.Zoom(new Pt(200f, 0f), 1.5f);
        state.ZoomVertical(new Pt(0f, 50f), 2f);

        Pt drawing = new(137f, 60f);
        float pixelX = state.PlotArea.X + state.ViewPan + state.ViewZoom * drawing.X;
        float pixelY = state.PlotArea.Y
            + state.PriceScale * state.DisplayLimit.Top
            + state.ViewPanY
            - state.ViewZoomY * state.PriceScale * drawing.Y;

        Pt back = state.DrawingPointAt(new Pt(pixelX, pixelY));
        Assert.Equal(drawing.X, back.X, 3);
        Assert.Equal(drawing.Y, back.Y, 3);
    }

    [Fact]
    public void The_wheel_dispatch_anchors_each_modifier_branch()
    {
        ChartViewState state = State();
        Pt pointer = new(200f, 100f);
        RectF window = state.DrawingSpaceWindow();
        var corner = new Pt(window.X, window.Top);
        Pt drawing = state.DrawingPointAt(pointer);

        WheelDecision plain = WheelDispatch.Decide(state, 1f, new GestureModifiers(false, false), pointer);
        Assert.Equal(WheelAction.Pan, plain.Action);
        Assert.Equal(-120f, plain.PanVector.X, 5);
        Assert.Equal(0f, plain.PanVector.Y, 5);

        WheelDecision control = WheelDispatch.Decide(state, 1f, new GestureModifiers(true, false), pointer);
        Assert.Equal(WheelAction.ZoomHorizontal, control.Action);
        Assert.Equal(corner.X, control.Anchor.X, 5);
        Assert.Equal(corner.Y, control.Anchor.Y, 5);

        WheelDecision shift = WheelDispatch.Decide(state, 1f, new GestureModifiers(false, true), pointer);
        Assert.Equal(WheelAction.ZoomVertical, shift.Action);
        Assert.Equal(window.X, shift.Anchor.X, 5);
        Assert.Equal(window.Y + (window.Height / 2f), shift.Anchor.Y, 5);
        Assert.True(shift.Anchor.Y < corner.Y - (window.Height / 4f), "the prices are zoomed about the plot's top");

        WheelDecision both = WheelDispatch.Decide(state, 1f, new GestureModifiers(true, true), pointer);
        Assert.Equal(WheelAction.ZoomBoth, both.Action);
        Assert.Equal(drawing.X, both.Anchor.X, 5);
        Assert.Equal(drawing.Y, both.Anchor.Y, 5);
    }

    [Fact]
    public void One_wheel_gesture_delta_is_bounded_at_eight_hundred()
    {
        ChartViewState state = State();
        Pt pointer = new(200f, 100f);

        WheelDecision notch = WheelDispatch.Decide(state, 1f, new GestureModifiers(false, false), pointer);
        Assert.Equal(-120f, notch.PanVector.X, 5);
        Assert.Equal(1.12f, notch.Scale, 5);

        WheelDecision bounded = WheelDispatch.Decide(state, 100f, new GestureModifiers(false, false), pointer);
        Assert.Equal(-800f, bounded.PanVector.X, 5);
        Assert.Equal(1.8f, bounded.Scale, 5);
    }

    [Fact]
    public void A_wheel_event_outside_the_plot_area_is_skipped()
    {
        ChartViewState state = State();

        WheelDecision outside = WheelDispatch.Decide(state, 1f, new GestureModifiers(false, false), new Pt(10f, 10f));
        Assert.Equal(WheelAction.None, outside.Action);
        Assert.Equal(1f, outside.Scale, 5);

        WheelDecision inside = WheelDispatch.Decide(state, 1f, new GestureModifiers(false, false), new Pt(200f, 100f));
        Assert.NotEqual(WheelAction.None, inside.Action);
    }

    [Fact]
    public void The_zoom_floor_is_one_pixel_per_bar_a_rewrite_owned_correction()
    {
        ChartViewState state = State();

        state.Zoom(new Pt(200f, 0f), 0.01f);

        // One pixel per bar is the rewrite's own floor. The source's clamp
        // fires only on magnification, so it is not a floor at all; read as
        // one it would leave a bar eight pixels wide, and it also clamped
        // the fit, which would break the fit's own rule.
        Assert.Equal(1f, state.ViewZoom * state.Pitch, 5);
        Assert.True(
            state.ViewZoom < 1f,
            "the floor must be tighter than the source's constant read as a floor would be");
    }
}
