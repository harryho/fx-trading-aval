using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace Fxpa.Core.Charting;

/// <summary>
/// A plain-value series bound to a pane for drawing: the values a computed
/// result set produced, in that result set's own order. The values are
/// missing up to the set's warm-up index, exactly as the core's result
/// sets hold them.
/// </summary>
public sealed record OverlaySeries(string Name, double[] Values);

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
    IReadOnlyList<YAxisLabel> YLabels);

/// <summary>What a chart draws: its panes and the price pane's drawing-space display limit.</summary>
public sealed record ChartSurface(IReadOnlyList<PaneSurface> Panes, RectF DrawingSpaceDisplayLimit);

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
        var panes = new List<PaneSurface>();
        panes.Add(BuildPricePane(request));

        foreach (OverlaySeries overlay in request.Overlays)
        {
            panes.Add(BuildOverlayPane(request, overlay));
        }

        return new ChartSurface(panes, _displayLimit);
    }

    private PaneSurface BuildPricePane(ChartSurfaceRequest request)
    {
        ChartPaneModel pane = _chart.MainPane;
        List<Bar> slice = Slice(request);

        // The left margin is the measured width of the fixed sample string
        // plus five.
        pane.LeftMargin = AxisLayout.ComputeLeftMargin(request.MeasuredSampleWidth);

        float yMin = float.MaxValue;
        float yMax = float.MinValue;
        var highs = new ValueSeries("high", Values(slice, bar => (float)bar.High));
        var lows = new ValueSeries("low", Values(slice, bar => (float)bar.Low));
        ChartScale.GetSingleSeriesMinMax(highs, null, null, ref yMin, ref yMax);
        ChartScale.GetSingleSeriesMinMax(lows, null, null, ref yMin, ref yMax);

        float pitch = pane.ItemWidth + pane.ItemMargin;
        int leftMargin = _chart.SharedLeftMargin;
        int topMargin = AxisLayout.TopMarginFor(request.ShowSeriesLabels);
        int bottomMargin = AxisLayout.BottomMarginFor(request.ShowAxisLabels);
        int paneHeight = request.PixelHeight - request.SubPaneHeight;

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
        float labelSpacing = PriceLadder.ComputeLabelSpacing(limit.Height);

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

        return new PaneSurface(
            pane.Name,
            plotArea,
            clip,
            transform,
            candles,
            volumeMarks,
            Array.Empty<LineSegment>(),
            AxisLayout.BuildGridLines(
                limit, clip, AxisLayout.GridVerticalSpacingInItems, pitch, labelSpacing),
            AxisLayout.BuildXAxisTicks(
                limit, pitch, AxisLayout.XAxisLabelSpacingInItems, times, transform, plotArea,
                request.OriginIndex),
            AxisLayout.BuildYAxisLabels(
                limit, labelSpacing, leftMargin, request.MeasuredSampleWidth, transform, plotArea));
    }

    private PaneSurface BuildOverlayPane(ChartSurfaceRequest request, OverlaySeries overlay)
    {
        if (request.SubPaneHeight <= 0)
        {
            throw new ArgumentException(
                "an overlay needs a sub pane height - it is what gives the overlay its own vertical scale",
                nameof(request));
        }

        ChartPaneModel main = _chart.MainPane;
        ChartPaneModel pane = _chart.AddSubPane(overlay.Name);

        // The left margin is the measured width of the fixed sample string
        // plus five.
        pane.LeftMargin = AxisLayout.ComputeLeftMargin(request.MeasuredSampleWidth);

        float[] values = new float[overlay.Values.Length];
        for (int i = 0; i < overlay.Values.Length; i++)
        {
            values[i] = (float)overlay.Values[i];
        }

        float yMin = float.MaxValue;
        float yMax = float.MinValue;
        var series = new ValueSeries(overlay.Name, values);
        ChartScale.GetSingleSeriesMinMax(series, null, null, ref yMin, ref yMax);

        float pitch = pane.ItemWidth + pane.ItemMargin;
        int leftMargin = _chart.SharedLeftMargin;
        int topMargin = AxisLayout.TopMarginFor(request.ShowSeriesLabels);
        int bottomMargin = AxisLayout.BottomMarginFor(request.ShowAxisLabels);
        int paneTop = request.PixelHeight - request.SubPaneHeight;

        var plotArea = new PixelRect(
            leftMargin,
            paneTop + topMargin,
            request.PixelWidth - leftMargin,
            request.SubPaneHeight - topMargin - bottomMargin);

        float yScale = plotArea.Height / (yMax - yMin);

        // The drawing space's X is already in pixels - the item pitch is
        // baked into the geometry, as in the source - so only the vertical
        // scale is applied here, exactly as the source's own drawing space
        // flips the Y and scales nothing else.
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(1f, yScale);
        transform.TranslateDrawingSpaceTransform(
            leftMargin, plotArea.Y + yMax * yScale, TransformOrder.Append);

        // The view's pan is a pixel offset and its zoom scales the drawing
        // coordinates: pixel = pan + zoom x bar.
        transform.TranslateDrawingSpaceTransform(request.ViewPan, request.ViewPanY, TransformOrder.Append);
        transform.ScaleDrawingSpaceTransform(request.ViewZoom, request.ViewZoomY, TransformOrder.Prepend);
        pane.Transform = transform;

        // The sub pane follows the main pane's horizontal scale and
        // translation; its own vertical scale stays its own.
        pane.SynchronizeXAxisWith(main);

        var limit = new RectF(0f, yMin, values.Length * pitch, yMax - yMin);
        RectF clip = ClipRectangle(transform, plotArea, pitch);
        float labelSpacing = PriceLadder.ComputeLabelSpacing(limit.Height);

        return new PaneSurface(
            pane.Name,
            plotArea,
            clip,
            transform,
            Array.Empty<CandleShape>(),
            Array.Empty<VolumeMark>(),
            SeriesPrimitives.BuildLine(values, clip, 0f, 1, pane.ItemWidth, pane.ItemMargin),
            AxisLayout.BuildGridLines(
                limit, clip, AxisLayout.GridVerticalSpacingInItems, pitch, labelSpacing),
            AxisLayout.BuildXAxisTicks(
                limit, pitch, AxisLayout.XAxisLabelSpacingInItems, null, transform, plotArea,
                request.OriginIndex),
            AxisLayout.BuildYAxisLabels(
                limit, labelSpacing, leftMargin, request.MeasuredSampleWidth, transform, plotArea));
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

    private static float[] Values(List<Bar> slice, Func<Bar, float> selector)
    {
        var values = new float[slice.Count];
        for (int i = 0; i < slice.Count; i++)
        {
            values[i] = selector(slice[i]);
        }

        return values;
    }
}
