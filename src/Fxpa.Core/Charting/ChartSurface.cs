using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;

namespace Fxpa.Core.Charting;

/// <summary>
/// A plain-value series bound to a pane for drawing: the values a computed
/// result set produced, in that result set's own order. The pane the
/// series belongs to is named apart from the series itself, so one
/// indicator's result sets can share the one pane the indicator was given.
/// </summary>
public sealed record OverlaySeries(
    string Name,
    double[] Values,
    string? PaneName = null,
    string? Colour = null);

/// <summary>One overlay series as its pane draws it: its lines and its colour.</summary>
public sealed record OverlaySeriesSurface(string Name, string Colour, IReadOnlyList<LineSegment> Lines);

/// <summary>
/// One pane of the drawing space: the key its series group under, the
/// name it is drawn with, its height and the mode its right-drag uses.
/// </summary>
public sealed record PaneLayout(string Key, string Name, int Height, PaneRightDragMode RightDragMode);

/// <summary>Everything one pane draws.</summary>
public sealed record PaneSurface(
    string Name,
    PixelRect PlotArea,
    RectF ClipRectangle,
    ChartTransform Transform,
    IReadOnlyList<CandleShape> Candles,
    IReadOnlyList<VolumeMark> VolumeMarks,
    IReadOnlyList<LineSegment> OverlayLines,
    IReadOnlyList<GridLine> GridLines,
    IReadOnlyList<XAxisTick> XTicks,
    IReadOnlyList<YAxisLabel> YLabels)
{
    /// <summary>
    /// The overlay series this pane draws, each with the colour it is
    /// drawn in. The flat overlay-lines list holds the same series' lines.
    /// </summary>
    public IReadOnlyList<OverlaySeriesSurface> OverlaySeries { get; init; } = Array.Empty<OverlaySeriesSurface>();

    /// <summary>
    /// The drawings this pane paints, in pixels, in the order they were
    /// created. Only the price pane takes any.
    /// </summary>
    public IReadOnlyList<DrawingShape> Drawings { get; init; } = Array.Empty<DrawingShape>();

    /// <summary>The marks of the acts on the session's orders, in pixels. Only the price pane takes any.</summary>
    public IReadOnlyList<OrderMarkShape> OrderMarks { get; init; } = Array.Empty<OrderMarkShape>();

    /// <summary>
    /// Whether the pane prints the labels of its bottom axis. An
    /// indicator's pane does not, as the source's does not: its ticks are
    /// drawn bare, and the price pane's times serve the panes under it.
    /// </summary>
    public bool ShowXLabels { get; init; } = true;

    /// <summary>What the pane says at its plot's top-left corner, or nothing.</summary>
    public PaneTitle? Title { get; init; }

    /// <summary>The title's runs as they are drawn: fitted to the room left of the close mark.</summary>
    public IReadOnlyList<PlacedRun> TitleDrawn { get; init; } = Array.Empty<PlacedRun>();

    /// <summary>The close mark's square, for a pane that can be closed.</summary>
    public PixelRect? CloseBox { get; init; }

    /// <summary>The key of an indicator's pane; the price pane has none.</summary>
    public string? Key { get; init; }

    /// <summary>
    /// The bar across the top of an indicator's pane, when the chart
    /// draws one.
    /// </summary>
    public PixelRect? Splitter { get; init; }
}

/// <summary>What a chart draws: its panes and the price pane's drawing-space display limit.</summary>
public sealed record ChartSurface(IReadOnlyList<PaneSurface> Panes, RectF DrawingSpaceDisplayLimit)
{
    /// <summary>The crosshair as it was drawn over the panes, or none while it is switched off.</summary>
    public CrosshairSurface? Crosshair { get; init; }

    public DataBoxSurface? DataBox { get; init; }

    public int PixelHeight { get; init; }
}

/// <summary>What a chart is asked to draw.</summary>
public sealed record ChartSurfaceRequest
{
    public IReadOnlyList<Bar> Bars { get; init; } = Array.Empty<Bar>();

    public int FirstBar { get; init; }

    public int BarCount { get; init; }

    /// <summary>The absolute index of the first bar in the slice.</summary>
    public int OriginIndex { get; init; }

    public int PixelWidth { get; init; } = 1024;

    public int PixelHeight { get; init; } = 640;

    public int SubPaneHeight { get; init; }

    /// <summary>
    /// The measured width of the fixed sample string in the axis-label
    /// font. The measurement is the render layer's; the rule that turns it
    /// into the left margin is the core's.
    /// </summary>
    public int MeasuredSampleWidth { get; init; }

    /// <summary>
    /// The view's horizontal zoom, applied to the drawing coordinates.
    /// </summary>
    public float ViewZoom { get; init; } = 1f;

    /// <summary>
    /// The view's horizontal pan, a pixel offset applied last.
    /// </summary>
    public float ViewPan { get; init; }

    /// <summary>
    /// The view's vertical zoom, applied to the drawing coordinates.
    /// </summary>
    public float ViewZoomY { get; init; } = 1f;

    /// <summary>
    /// The view's vertical pan, a pixel offset applied last.
    /// </summary>
    public float ViewPanY { get; init; }

    public bool ShowAxisLabels { get; init; } = true;

    public bool ShowSeriesLabels { get; init; }

    public IReadOnlyList<OverlaySeries> Overlays { get; init; } = Array.Empty<OverlaySeries>();

    /// <summary>
    /// The panes the chart draws below the price pane, in order. A chart
    /// with no layout of its own gives every overlay a pane of its own.
    /// </summary>
    public IReadOnlyList<PaneLayout> Panes { get; init; } = Array.Empty<PaneLayout>();

    /// <summary>The price pane's drawings, in its drawing space.</summary>
    public IReadOnlyList<DrawingPlacement> Drawings { get; init; } = Array.Empty<DrawingPlacement>();

    /// <summary>The acts on the session's orders, each at the bar it happened in.</summary>
    public IReadOnlyList<OrderMark> OrderMarks { get; init; } = Array.Empty<OrderMark>();

    /// <summary>
    /// The measured size of a string in the drawings' font. The
    /// measurement is the render layer's; the rectangle it gives a text
    /// is the core's.
    /// </summary>
    public Func<string, TextExtent> MeasureDrawingText { get; init; } = DrawingText.Estimate;

    /// <summary>
    /// The panes' titles: the price pane's has no key, an indicator
    /// pane's carries its pane's. A pane with no title draws none.
    /// </summary>
    public IReadOnlyList<PaneTitle> Titles { get; init; } = Array.Empty<PaneTitle>();

    /// <summary>The measured width of a string in the titles' font; the render layer's, as the drawings' is.</summary>
    public Func<string, float> MeasureTitleText { get; init; } = text => text.Length * PaneTitles.FontSize * 0.6f;

    /// <summary>
    /// The height of the bar across the top of each indicator's pane,
    /// taken from that pane's own height; none draws no bar.
    /// </summary>
    public int SplitterHeight { get; init; }
}

/// <summary>
/// Builds what a chart draws: the panes' geometry, the candles, the volume
/// marks, the grid, the axes and the overlays.
/// </summary>
public sealed class ChartSurfaceBuilder
{
    private readonly ChartModel _chart;
    private RectF _displayLimit;

    public ChartSurfaceBuilder(ChartModel chart)
    {
        _chart = chart;
    }

    public ChartSurface Build(ChartSurfaceRequest request)
    {
        // The overlays are grouped by the pane they belong to: one
        // indicator's result sets share the one pane the indicator was
        // given, and the panes stack from the bottom up.
        var groups = request.Overlays
            .GroupBy(overlay => overlay.PaneName ?? overlay.Name)
            .ToList();

        var panes = new List<PaneSurface>();
        panes.Add(BuildPricePane(request, groups.Count));

        // The panes stack down to the chart's bottom edge, each at the
        // height its layout gives it.
        int paneTop = request.PixelHeight;
        foreach (var group in groups)
        {
            paneTop -= FindLayout(request, group.Key).Height;
        }

        foreach (var group in groups)
        {
            panes.Add(BuildOverlayPane(request, group.Key, group.ToList(), paneTop));
            paneTop += FindLayout(request, group.Key).Height;
        }

        return new ChartSurface(panes, _displayLimit) { PixelHeight = request.PixelHeight };
    }

    private PaneSurface BuildPricePane(ChartSurfaceRequest request, int subPaneCount)
    {
        ChartPaneModel pane = _chart.MainPane;
        List<Bar> slice = Slice(request);

        // The left margin is the measured width of the fixed sample string
        // plus five.
        pane.LeftMargin = AxisLayout.ComputeLeftMargin(request.MeasuredSampleWidth);

        ChartScale.TryPriceRange(slice, 0, slice.Count, out float yMin, out float yMax);

        float pitch = pane.ItemWidth + pane.ItemMargin;
        int leftMargin = _chart.SharedLeftMargin;
        int topMargin = AxisLayout.TopMarginFor(request.ShowSeriesLabels);
        int bottomMargin = AxisLayout.BottomMarginFor(request.ShowAxisLabels);
        int paneHeight = request.PixelHeight - TotalSubPaneHeight(request, subPaneCount);

        var plotArea = new PixelRect(
            leftMargin,
            topMargin,
            request.PixelWidth - leftMargin,
            paneHeight - topMargin - bottomMargin);

        float yScale = plotArea.Height / (yMax - yMin);

        // The drawing space's X is already in pixels - the item pitch is
        // baked into the geometry, as in the source - so only the vertical
        // scale is applied here, exactly as the source's own drawing space
        // flips the Y and scales nothing else.
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(1f, yScale);
        transform.TranslateDrawingSpaceTransform(
            leftMargin, topMargin + yMax * yScale, TransformOrder.Append);

        // The view's pan is a pixel offset and its zoom scales the drawing
        // coordinates: pixel = pan + zoom x bar.
        transform.TranslateDrawingSpaceTransform(request.ViewPan, request.ViewPanY, TransformOrder.Append);
        transform.ScaleDrawingSpaceTransform(request.ViewZoom, request.ViewZoomY, TransformOrder.Prepend);
        pane.Transform = transform;

        var limit = new RectF(0f, yMin, slice.Count * pitch, yMax - yMin);
        _displayLimit = limit;
        RectF clip = ClipRectangle(transform, plotArea, pitch);
        float labelSpacing = AxisLayout.PriceSpacingWithRoom(
            PriceLadder.ComputeLabelSpacing(limit.Height), transform.DrawingSpaceTransform.Elements[3]);
        RectF ladder = Ladder(limit, transform, plotArea);

        double maxVolume = 0d;
        foreach (Bar bar in slice)
        {
            maxVolume = Math.Max(maxVolume, bar.Volume);
        }

        var candles = new List<CandleShape>();
        var volumeMarks = new List<VolumeMark>();
        for (int i = 0; i < slice.Count; i++)
        {
            Bar bar = slice[i];
            int absoluteIndex = request.OriginIndex + i;
            bool isHigherPrev = absoluteIndex > 0
                && bar.Open > request.Bars[absoluteIndex - 1].Close;

            CandleShape? shape = CandleGeometry.TryBuild(
                bar, i, isHigherPrev, pane.ItemWidth, pane.ItemMargin);
            if (shape != null)
            {
                candles.Add(shape);
            }

            VolumeMark? mark = VolumeGeometry.TryBuild(bar.Volume, i * pitch, clip, maxVolume);
            if (mark != null)
            {
                volumeMarks.Add(mark.Value);
            }
        }

        var times = new List<DateTime>(slice.Count);
        foreach (Bar bar in slice)
        {
            times.Add(bar.Time);
        }

        var drawings = new List<DrawingShape>(request.Drawings.Count);
        foreach (DrawingPlacement placement in request.Drawings)
        {
            drawings.Add(DrawingShapes.Build(
                placement,
                point => DrawingSpace.ToPixels(transform, point),
                plotArea,
                request.MeasureDrawingText));
        }

        return Titled(new PaneSurface(
            pane.Name,
            plotArea,
            clip,
            transform,
            candles,
            volumeMarks,
            Array.Empty<LineSegment>(),
            AxisLayout.BuildGridLines(
                ladder, clip, AxisLayout.GridVerticalSpacingInItems, pitch, labelSpacing, transform),
            AxisLayout.BuildXAxisTicks(
                limit, pitch, AxisLayout.XAxisLabelSpacingInItems, times, transform, plotArea,
                request.OriginIndex),
            AxisLayout.BuildYAxisLabels(
                ladder, labelSpacing, leftMargin, request.MeasuredSampleWidth, transform, plotArea))
        {
            Drawings = drawings,
            OrderMarks = OrderMarkGeometry.Build(
                request.OrderMarks, slice, request.OriginIndex, pane.ItemWidth, pane.ItemMargin, transform, plotArea),
        }, TitleFor(request.Titles, null), request.MeasureTitleText);
    }

    private PaneSurface BuildOverlayPane(
        ChartSurfaceRequest request,
        string paneKey,
        IReadOnlyList<OverlaySeries> series,
        int paneTop)
    {
        PaneLayout layout = FindLayout(request, paneKey);

        if (layout.Height <= 0)
        {
            throw new ArgumentException(
                "an overlay needs a sub pane height - it is what gives the overlay its own vertical scale",
                nameof(request));
        }

        ChartPaneModel main = _chart.MainPane;
        ChartPaneModel pane = _chart.AddSubPane(layout.Name);
        pane.RightDragMode = layout.RightDragMode;

        // The left margin is the measured width of the fixed sample string
        // plus five.
        pane.LeftMargin = AxisLayout.ComputeLeftMargin(request.MeasuredSampleWidth);

        float yMin = float.MaxValue;
        float yMax = float.MinValue;
        var floatValues = new List<float[]>(series.Count);
        foreach (OverlaySeries overlay in series)
        {
            float[] values = new float[overlay.Values.Length];
            for (int i = 0; i < overlay.Values.Length; i++)
            {
                values[i] = (float)overlay.Values[i];
            }

            floatValues.Add(values);
            ChartScale.GetSingleSeriesMinMax(
                new ValueSeries(overlay.Name, values), null, null, ref yMin, ref yMax);
        }

        float pitch = pane.ItemWidth + pane.ItemMargin;
        int leftMargin = _chart.SharedLeftMargin;
        int topMargin = AxisLayout.TopMarginFor(request.ShowSeriesLabels);
        int bottomMargin = AxisLayout.BottomMarginFor(hasAxisLabels: false);

        int splitter = Math.Max(0, request.SplitterHeight);
        var plotArea = new PixelRect(
            leftMargin,
            paneTop + splitter + topMargin,
            request.PixelWidth - leftMargin,
            layout.Height - splitter - topMargin - bottomMargin);

        // The pane is scaled to its values in view, as the source fits
        // each pane under the price pane whenever the price pane's view
        // changes: the values from the bar at the plot's left edge up to,
        // and not including, the bar at its right edge. A stretch that
        // holds no value leaves the pane the whole series' range.
        float stretchLeft = Math.Max(0f, -request.ViewPan / request.ViewZoom);
        float stretchRight = Math.Min(
            floatValues[0].Length * pitch, (plotArea.Width - request.ViewPan) / request.ViewZoom);
        float low = float.MaxValue;
        float high = float.MinValue;
        for (int i = 0; i < floatValues.Count; i++)
        {
            ChartScale.GetSingleSeriesMinMax(
                new ValueSeries(series[i].Name, floatValues[i]),
                (int)(stretchLeft / pitch), (int)(stretchRight / pitch), ref low, ref high);
        }

        if (!(low < float.MaxValue && high > float.MinValue))
        {
            low = yMin;
            high = yMax;
        }

        float yScale = plotArea.Height / (high - low);

        // The drawing space's X is already in pixels - the item pitch is
        // baked into the geometry, as in the source - so only the vertical
        // scale is applied here, exactly as the source's own drawing space
        // flips the Y and scales nothing else.
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(1f, yScale);
        transform.TranslateDrawingSpaceTransform(
            leftMargin, plotArea.Y + high * yScale, TransformOrder.Append);

        // The view's pan is a pixel offset and its zoom scales the drawing
        // coordinates: pixel = pan + zoom x bar.
        transform.TranslateDrawingSpaceTransform(request.ViewPan, 0f, TransformOrder.Append);
        transform.ScaleDrawingSpaceTransform(request.ViewZoom, 1f, TransformOrder.Prepend);
        pane.Transform = transform;

        // The sub pane follows the main pane's horizontal scale and
        // translation; its own vertical scale stays its own, which is why
        // the view's vertical zoom and pan - the price pane's - are left
        // out of the two lines above.
        pane.SynchronizeXAxisWith(main);

        // The ladder's step is still the whole series', as the source
        // takes it from the display limit and not from the stretch in view.
        var limit = new RectF(0f, yMin, floatValues[0].Length * pitch, yMax - yMin);
        RectF clip = ClipRectangle(transform, plotArea, pitch);
        float labelSpacing = AxisLayout.PriceSpacingWithRoom(
            PriceLadder.ComputeLabelSpacing(limit.Height), transform.DrawingSpaceTransform.Elements[3]);
        RectF ladder = Ladder(limit, transform, plotArea);

        var surfaces = new List<OverlaySeriesSurface>(series.Count);
        var allLines = new List<LineSegment>();
        for (int i = 0; i < series.Count; i++)
        {
            IReadOnlyList<LineSegment> lines = SeriesPrimitives.BuildLine(
                floatValues[i], clip, 0f, 1, pane.ItemWidth, pane.ItemMargin);

            // The colour is the one the session's result set carries; the
            // identity-derived one is the default when it carries none.
            string colour = series[i].Colour ?? OverlayColours.For(series[i].Name);
            surfaces.Add(new OverlaySeriesSurface(series[i].Name, colour, lines));
            allLines.AddRange(lines);
        }

        return Titled(new PaneSurface(
            pane.Name,
            plotArea,
            clip,
            transform,
            Array.Empty<CandleShape>(),
            Array.Empty<VolumeMark>(),
            allLines,
            AxisLayout.BuildGridLines(
                ladder, clip, AxisLayout.GridVerticalSpacingInItems, pitch, labelSpacing, transform),
            AxisLayout.BuildXAxisTicks(
                limit, pitch, AxisLayout.XAxisLabelSpacingInItems, null, transform, plotArea,
                request.OriginIndex),
            AxisLayout.BuildYAxisLabels(
                ladder, labelSpacing, leftMargin, request.MeasuredSampleWidth, transform, plotArea))
        {
            OverlaySeries = surfaces,
            ShowXLabels = false,
            Key = paneKey,
            Splitter = splitter > 0 ? new PixelRect(0, paneTop, request.PixelWidth, splitter) : null,
        }, TitleFor(request.Titles, paneKey), request.MeasureTitleText);
    }

    /// <summary>
    /// The surface with other titles on its panes, fitted to the same
    /// rooms. A pointer that moves changes what the titles read and
    /// nothing else a pane draws, so a paint that follows the pointer
    /// asks for this and builds no pane again.
    /// </summary>
    public static ChartSurface Retitled(
        ChartSurface surface, IReadOnlyList<PaneTitle> titles, Func<string, float> measureTitleText)
    {
        var panes = new List<PaneSurface>(surface.Panes.Count);
        foreach (PaneSurface pane in surface.Panes)
        {
            panes.Add(Titled(pane, TitleFor(titles, pane.Key), measureTitleText));
        }

        return surface with { Panes = panes };
    }

    // The price pane has no key and no close mark, whatever its title says.
    private static PaneSurface Titled(PaneSurface pane, PaneTitle? title, Func<string, float> measureTitleText)
    {
        PixelRect? closeBox = pane.Key is not null && title is { Closable: true }
            ? PaneTitles.CloseBox(pane.PlotArea)
            : null;
        return pane with
        {
            Title = title,
            TitleDrawn = title is null
                ? Array.Empty<PlacedRun>()
                : PaneTitles.Fit(
                    title, PaneTitles.RoomLeft(pane.PlotArea), PaneTitles.RoomRight(pane.PlotArea, closeBox), measureTitleText),
            CloseBox = closeBox,
        };
    }

    private static PaneTitle? TitleFor(IReadOnlyList<PaneTitle> titles, string? paneKey)
    {
        foreach (PaneTitle title in titles)
        {
            if (title.PaneKey == paneKey)
            {
                return title;
            }
        }

        return null;
    }

    /// <summary>
    /// The layout of the pane the overlays group under. A chart with no
    /// layout of its own gives every overlay a pane of its own, named for
    /// it, as the source's picker does when the trader chooses "New
    /// Chart Area".
    /// </summary>
    private static PaneLayout FindLayout(ChartSurfaceRequest request, string paneKey)
    {
        foreach (PaneLayout layout in request.Panes)
        {
            if (layout.Key == paneKey)
            {
                return layout;
            }
        }

        return new PaneLayout(paneKey, paneKey, request.SubPaneHeight, PaneRightDragMode.None);
    }

    /// <summary>
    /// The height the panes below the price pane take.
    /// </summary>
    private static int TotalSubPaneHeight(ChartSurfaceRequest request, int subPaneCount)
    {
        if (request.Panes.Count == 0)
        {
            return request.SubPaneHeight * subPaneCount;
        }

        int total = 0;
        foreach (PaneLayout layout in request.Panes)
        {
            total += layout.Height;
        }

        return total;
    }

    /// <summary>
    /// How far past the display limit the grid and the labels are
    /// carried, in display limit heights.
    /// </summary>
    public const float LadderReach = 20f;

    /// <summary>
    /// The lowest and the highest value the grid and the labels are ever
    /// carried to: the reach past the display limit either way, and never
    /// under nought for a series that has no value there.
    /// </summary>
    public static (float Low, float High) LadderEnds(RectF limit)
    {
        float reach = limit.Height * LadderReach;
        float low = limit.Y - reach;
        return (limit.Y >= 0f ? Math.Max(low, 0f) : low, limit.Top + reach);
    }

    /// <summary>
    /// The values the grid's lines and the axis's labels run over: the
    /// display limit's, carried to the plot's own top or bottom where the
    /// plot shows values beyond them, as far as the ladder's ends, and
    /// across to the plot's right edge where it shows room past the
    /// newest bar, as far again. The source stops them at the limit,
    /// which leaves a plot that shows more bare there. A plot that shows
    /// no more than the limit gets the limit itself, so its lines and
    /// labels are to the bit what they were.
    /// </summary>
    private static RectF Ladder(RectF limit, ChartTransform transform, PixelRect plotArea)
    {
        if (plotArea.Height <= 0f || plotArea.Width <= 0f)
        {
            return limit;
        }

        RectF shown = DrawingSpace.ToDrawingSpace(transform, plotArea);
        float perPixel = shown.Height / plotArea.Height;
        float bottom = shown.Y < limit.Y - perPixel ? shown.Y : limit.Y;
        float top = shown.Top > limit.Top + perPixel ? shown.Top : limit.Top;
        float right = shown.Right > limit.Right + (shown.Width / plotArea.Width) ? shown.Right : limit.Right;

        // A plot dragged far from its bars is not followed all the way:
        // the count of lines between the limit and the plot has to stay
        // small, or a paint would not return.
        (float low, float high) = LadderEnds(limit);
        bottom = Math.Max(bottom, low);
        top = Math.Min(top, high);
        right = Math.Min(right, limit.Right + (limit.Width * LadderReach));
        return bottom == limit.Y && top == limit.Top && right == limit.Right
            ? limit
            : new RectF(limit.X, bottom, right - limit.X, top - bottom);
    }

    /// <summary>
    /// The clip rectangle: the plot area expanded by one item pitch on
    /// every side.
    /// </summary>
    private static RectF ClipRectangle(ChartTransform transform, PixelRect plotArea, float pitch)
        => DrawingSpace.ToDrawingSpace(
            transform,
            new PixelRect(
                plotArea.X - pitch,
                plotArea.Y - pitch,
                plotArea.Width + 2f * pitch,
                plotArea.Height + 2f * pitch));

    private static List<Bar> Slice(ChartSurfaceRequest request)
    {
        var slice = new List<Bar>();
        int end = Math.Min(request.Bars.Count, request.FirstBar + request.BarCount);
        for (int i = Math.Max(0, request.FirstBar); i < end; i++)
        {
            slice.Add(request.Bars[i]);
        }

        return slice;
    }
}
