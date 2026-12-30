using System;

namespace Fxpa.Core.Charting;

/// <summary>
/// The chart's view state: the transform factors, the display limit, the
/// plot area, the crosshair and the appearance scheme, plus the rules that
/// change them. A host maps its input events onto these rules and owns no
/// chart arithmetic of its own. The mapping composes as
/// pixel = pan + zoom x bar: the pan is a pixel offset and the zoom
/// multiplies the drawing-space coordinates, so a zoom never re-scales a
/// pan and a pan never re-scales a zoom.
/// </summary>
public sealed class ChartViewState
{
    public float ViewZoom { get; private set; } = 1f;

    public float ViewPan { get; private set; }

    public float ViewZoomY { get; private set; } = 1f;

    public float ViewPanY { get; private set; }

    public RectF DisplayLimit { get; set; }

    public PixelRect PlotArea { get; set; }

    public bool ZoomLimitEnabled { get; set; } = true;

    public bool LimitedView { get; set; } = true;

    public bool CrosshairVisible { get; set; }

    public Pt CrosshairPosition { get; set; }

    public AppearanceScheme Scheme { get; private set; } = AppearanceScheme.DarkNatural;

    public SchemeAppearance Appearance { get; private set; }
        = AppearanceSchemes.AppearanceFor(AppearanceScheme.DarkNatural);

    public float ItemWidth { get; set; } = 6f;

    public float ItemMargin { get; set; } = 2f;

    public float Pitch => ItemWidth + ItemMargin;

    /// <summary>
    /// The plot area's pixels a view that ends at the display limit
    /// leaves empty right of it: the room a bar being formed is watched
    /// in. None, unless a host of the view asks for some.
    /// </summary>
    public float EndRoom { get; set; }

    /// <summary>
    /// The vertical scale the builder's automatic price fit uses: the plot
    /// area's height over the display limit's height.
    /// </summary>
    public float PriceScale
    {
        get
        {
            float height = DisplayLimit.Height;
            return height == 0f || float.IsNaN(height) || float.IsInfinity(height)
                ? 1f
                : PlotArea.Height / height;
        }
    }

    /// <summary>
    /// Zooms about a drawing-space centre by the factor, keeping the
    /// centre's pixel position fixed. The bar's pixel width may not fall
    /// below one pixel; zooming in is unbounded. A zoom that would cross
    /// the floor stops there and nothing shifts: the scale rests at the
    /// floor with the centre's pixel exactly where it was.
    /// </summary>
    public void Zoom(Pt centre, float factor)
    {
        float zNew = ViewZoom * factor;
        if (ZoomLimitEnabled && zNew * Pitch < 1f)
        {
            zNew = 1f / Pitch;
        }

        ViewPan += (ViewZoom - zNew) * centre.X;
        ViewZoom = zNew;
    }

    /// <summary>
    /// Zooms the vertical scale about a drawing-space centre by the
    /// factor, keeping the centre's pixel position fixed.
    /// </summary>
    public void ZoomVertical(Pt centre, float factor)
    {
        ViewPanY -= ViewZoomY * PriceScale * centre.Y * (1f - factor);
        ViewZoomY *= factor;
    }

    /// <summary>
    /// Pans by a pixel-space drag delta, then clamps the view to the
    /// display limit on all four sides when the limit applies. The drag
    /// delta stays a pixel offset whatever the zoom is.
    /// </summary>
    public void Pan(Pt dragVector, bool applySpaceLimit)
    {
        ViewPan += dragVector.X;
        ViewPanY += dragVector.Y;

        if (!applySpaceLimit)
        {
            return;
        }

        RectF screen = DrawingSpaceWindow();
        RectF limit = DisplayLimit;
        float pixelPerDrawingX = ViewZoom;
        float pixelPerDrawingY = ViewZoomY * PriceScale;

        // The room kept at the end is the limit's to this clamp: it
        // holds the view no nearer the newest bar than that.
        float limitWidth = limit.Width + EndRoom / pixelPerDrawingX;

        if (screen.X < limit.X)
        {
            ViewPan += (-limit.X + screen.X) * pixelPerDrawingX;
        }
        else if (screen.X + screen.Width > limit.X + limitWidth)
        {
            if (screen.Width < limitWidth)
            {
                ViewPan += (screen.X + screen.Width - limit.X - limitWidth) * pixelPerDrawingX;
            }
            else if (dragVector.X < 0)
            {
                // The window already fills the limit and the drag points
                // against it: undo the translation that was just made.
                ViewPan += -dragVector.X;
            }
        }

        if (screen.Y + screen.Height > limit.Y + limit.Height)
        {
            // The source's corrections are drawing-space translates; the Y
            // flip turns a translate by d into a pixel offset of -d.
            ViewPanY += -(-limit.Y - limit.Height + screen.Y + screen.Height) * pixelPerDrawingY;
        }
        else if (screen.Y < limit.Y)
        {
            if (screen.Height < limit.Height)
            {
                ViewPanY += -(screen.Y - limit.Y) * pixelPerDrawingY;
            }
            else if (dragVector.Y < 0)
            {
                // The window already fills the limit and the drag points
                // against it: undo the translation that was just made.
                ViewPanY += -dragVector.Y;
            }
        }
    }

    /// <summary>
    /// Scales the chosen rectangle of the drawing space to fill the plot
    /// area on the requested axes and places it there. The default
    /// rectangle is the display limit. A rectangle that is empty, infinite
    /// or not-a-number stops the operation without changing the view.
    /// </summary>
    public void FitToScreen(bool horizontal, bool vertical, RectF? fittingRectangle = null)
    {
        RectF rectangle = fittingRectangle ?? DisplayLimit;
        if (rectangle.Width == 0f || rectangle.Height == 0f
            || float.IsInfinity(rectangle.Width) || float.IsNaN(rectangle.Width)
            || float.IsInfinity(rectangle.Height) || float.IsNaN(rectangle.Height))
        {
            return;
        }

        if (vertical)
        {
            ViewZoomY = PlotArea.Height / (PriceScale * rectangle.Height);
            ViewPanY = PlotArea.Bottom - (PlotArea.Y + PriceScale * DisplayLimit.Top)
                       + ViewZoomY * PriceScale * rectangle.Y;
        }

        if (horizontal)
        {
            // A fit of the whole series leaves the room kept at its
            // end empty: a series too short to fill the plot is spread
            // from the plot's left edge to that room, and not into it.
            float width = fittingRectangle is null && PlotArea.Width > EndRoom ? PlotArea.Width - EndRoom : PlotArea.Width;
            ViewZoom = width / rectangle.Width;
            EnforceHorizontalFloor();

            // The placement puts the rectangle's left edge at the plot
            // area's left edge; the floor's pixel-space compensation is
            // absorbed by this placement, so the rectangle still starts
            // exactly there.
            ViewPan = -ViewZoom * rectangle.X;
        }
    }

    /// <summary>
    /// Turns the crosshair's visibility over. The double-click path and the
    /// menu item both land here, so the two always agree.
    /// </summary>
    public void ToggleCrosshair() => CrosshairVisible = !CrosshairVisible;

    /// <summary>
    /// Applies one of the presets. The custom preset changes nothing.
    /// </summary>
    public void SetAppearanceScheme(AppearanceScheme scheme)
    {
        if (scheme == AppearanceScheme.Custom)
        {
            return;
        }

        Scheme = scheme;
        Appearance = AppearanceSchemes.AppearanceFor(scheme);
    }

    /// <summary>
    /// The drawing-space rectangle the plot area currently shows: the
    /// inverse of the composed mapping over the plot area.
    /// </summary>
    public RectF DrawingSpaceWindow()
    {
        float left = -ViewPan / ViewZoom;
        float width = PlotArea.Width / ViewZoom;
        float top = (PriceScale * DisplayLimit.Top + ViewPanY) / (ViewZoomY * PriceScale);
        float bottom = (PriceScale * DisplayLimit.Top + ViewPanY - PlotArea.Height)
                       / (ViewZoomY * PriceScale);
        return new RectF(left, bottom, width, top - bottom);
    }

    /// <summary>
    /// The drawing-space point under a pixel-space pointer position: the
    /// inverse of the composed mapping.
    /// </summary>
    public Pt DrawingPointAt(Pt pointerPixel)
    {
        RectF window = DrawingSpaceWindow();
        return new Pt(
            window.X + (pointerPixel.X - PlotArea.X) / ViewZoom,
            window.Top - (pointerPixel.Y - PlotArea.Y) / (ViewZoomY * PriceScale));
    }

    /// <summary>
    /// The pixel a drawing-space point is shown at: the composed mapping
    /// itself, the inverse of the rule above.
    /// </summary>
    public Pt PixelAt(Pt drawingPoint)
    {
        RectF window = DrawingSpaceWindow();
        return new Pt(
            PlotArea.X + (drawingPoint.X - window.X) * ViewZoom,
            PlotArea.Y + (window.Top - drawingPoint.Y) * (ViewZoomY * PriceScale));
    }

    /// <summary>
    /// Brings the display limit's right edge to the plot area's right edge
    /// when the limit is drawn wider than the plot area, so the newest bars
    /// are the ones in view. A limit the plot area holds whole, with the
    /// room kept at its end, stays where it is.
    /// </summary>
    public void ScrollToEnd()
    {
        if (ViewZoom * DisplayLimit.Width > PlotArea.Width - EndRoom)
        {
            EndAtTheLimit();
        }
    }

    /// <summary>
    /// Whether the display limit's right edge is drawn at the plot area's
    /// right edge less the room kept there, to half a pixel: the view
    /// ends at the newest bar.
    /// </summary>
    public bool EndsAtTheLimit => Math.Abs(RoomToSpare) <= 0.5f;

    /// <summary>
    /// A zoom across that leaves no plot area empty right of the display
    /// limit: the zoom about the centre, and then the limit's right edge
    /// brought to the plot area's wherever the zoom left it short of it.
    /// With the end kept, a view that ended at the limit's right edge ends
    /// there after the zoom as well, whatever the centre: the newest bars
    /// stay in view and the older ones come and go at the left.
    /// </summary>
    public void ZoomAcross(Pt centre, float factor, bool endKept)
    {
        bool atTheEnd = endKept && EndsAtTheLimit;
        Zoom(centre, factor);
        if (atTheEnd || RoomToSpare > 0f)
        {
            EndAtTheLimit();
        }
    }

    /// <summary>
    /// A pan that, where the limit applies, leaves no plot area empty
    /// right of the display limit. The pan's own left-edge rule moves a
    /// limit the plot area holds whole to the plot area's left edge; this
    /// brings its right edge back to the plot area's.
    /// </summary>
    public void PanAcross(Pt dragVector, bool applySpaceLimit)
    {
        Pan(dragVector, applySpaceLimit);
        if (applySpaceLimit && RoomToSpare > 0f)
        {
            EndAtTheLimit();
        }
    }

    /// <summary>
    /// Takes the geometry the painter built. When the plot area's size has
    /// changed since the last pass the view scales with it, as the source
    /// scales its view by the control's own change of size: the bars and
    /// the prices in view stay the ones in view. The answer is whether the
    /// view changed, so the host knows the frame it painted is stale.
    /// </summary>
    public bool SyncGeometry(PixelRect plotArea, RectF displayLimit)
    {
        PixelRect before = PlotArea;

        // The room at the end is so many pixels whatever the plot's
        // width, so a view that kept it is brought back to it below.
        bool keptRoom = EndRoom > 0f && before.Width > 0f && EndsAtTheLimit;
        PlotArea = plotArea;
        DisplayLimit = displayLimit;

        bool widthChanged = before.Width > 0f && plotArea.Width > 0f && plotArea.Width != before.Width;
        if (widthChanged)
        {
            float rightEdge = (before.Width - ViewPan) / ViewZoom;
            float ratio = plotArea.Width / before.Width;
            ViewZoom *= ratio;
            ViewPan *= ratio;

            if (ZoomLimitEnabled && ViewZoom * Pitch < 1f)
            {
                // A narrower plot cannot hold the same bars at one pixel
                // each: the newest of them keep the right edge and the
                // oldest give way.
                ViewZoom = 1f / Pitch;
                ViewPan = plotArea.Width - ViewZoom * rightEdge;
            }

            if (keptRoom)
            {
                EndAtTheLimit();
            }
        }

        bool heightChanged = before.Height > 0f && plotArea.Height > 0f && plotArea.Height != before.Height;
        if (heightChanged)
        {
            ViewPanY *= plotArea.Height / before.Height;
        }

        return widthChanged || heightChanged;
    }

    /// <summary>
    /// The plot area's pixels right of the display limit's right edge
    /// beyond the room kept there; negative while the limit runs on
    /// into that room or past the plot area.
    /// </summary>
    private float RoomToSpare => PlotArea.Width - EndRoom - ViewPan - ViewZoom * DisplayLimit.Right;

    /// <summary>
    /// Brings the display limit's right edge to the plot area's right
    /// edge, less the room kept there, at the scale the view has,
    /// whichever is the wider.
    /// </summary>
    public void EndAtTheLimit() => ViewPan = PlotArea.Width - EndRoom - ViewZoom * DisplayLimit.Right;

    /// <summary>
    /// Holds the horizontal scale at the floor of one pixel per bar. The
    /// fit re-derives the pan offset from the clamped scale by its
    /// placement, so the offset needs no compensation here.
    /// </summary>
    private void EnforceHorizontalFloor()
    {
        if (!ZoomLimitEnabled || ViewZoom * Pitch >= 1f)
        {
            return;
        }

        ViewZoom = 1f / Pitch;
    }
}
