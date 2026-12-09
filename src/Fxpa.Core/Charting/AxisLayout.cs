using System;
using System.Collections.Generic;
using System.Globalization;

namespace Fxpa.Core.Charting;

/// <summary>One grid line in a pane's drawing space.</summary>
public readonly record struct GridLine(float X1, float Y1, float X2, float Y2);

/// <summary>One X-axis tick and its label, in the pane's pixel space.</summary>
public readonly record struct XAxisTick(
    float PixelX,
    float LabelY,
    float TickBottomY,
    int BarIndex,
    string Label);

/// <summary>One Y-axis label and its tick, in the pane's pixel space.</summary>
public readonly record struct YAxisLabel(
    float LabelX,
    float LabelY,
    float Value,
    string Text,
    float TickLeftX,
    float TickRightX);

/// <summary>
/// The axis and grid layout rules: the price ladder's spacing, the grid's
/// two independent spacings, the X ticks and their labels, and the
/// margins.
/// </summary>
public static class AxisLayout
{
    public const string PriceLabelFormat = " #0.#####;-#0.#####; Zero";
    public const string SampleString = "00.00000";
    public const float XAxisLabelSpacingInItems = 20f;
    public const float GridVerticalSpacingInItems = 10f;
    public const float XTickLength = 5f;
    public const float YLabelInset = 3f;
    public const float YTickLength = 5f;

    /// <summary>
    /// The plot area's left margin: the measured width of the fixed
    /// sample string, plus five.
    /// </summary>
    public static int ComputeLeftMargin(int measuredSampleWidth) => measuredSampleWidth + 5;

    public static int BottomMarginFor(bool hasAxisLabels) => hasAxisLabels ? 20 : 8;

    public static int TopMarginFor(bool showSeriesLabels) => showSeriesLabels ? 30 : 5;

    /// <summary>
    /// The short date-time a time-based series' X label shows.
    /// </summary>
    public static string FormatShortDateTime(DateTime value)
        => value.Day.ToString("00", CultureInfo.InvariantCulture) + "/"
         + value.Month.ToString(CultureInfo.InvariantCulture) + "/"
         + value.Year.ToString(CultureInfo.InvariantCulture) + " "
         + value.Hour.ToString("00", CultureInfo.InvariantCulture) + ":"
         + value.Minute.ToString("00", CultureInfo.InvariantCulture);

    /// <summary>
    /// The X ticks and their labels: spaced every twenty items, snapped to
    /// a multiple of that spacing, and labelled with the bar's short
    /// date-time when a time-based series is present and with the bar's
    /// index when none is.
    /// </summary>
    public static IReadOnlyList<XAxisTick> BuildXAxisTicks(
        RectF drawingSpaceLimit,
        float totalItemWidth,
        float xAxisLabelSpacing,
        IReadOnlyList<DateTime>? barTimes,
        ChartTransform transform,
        PixelRect plotArea,
        int originIndex = 0)
    {
        var ticks = new List<XAxisTick>();
        float actualXSpacing = xAxisLabelSpacing * totalItemWidth;

        float xStart = (int)(drawingSpaceLimit.X / actualXSpacing);
        xStart = xStart * actualXSpacing;

        for (float i = xStart; i < drawingSpaceLimit.X + drawingSpaceLimit.Width; i += actualXSpacing)
        {
            Pt point = transform.DrawingSpaceToActualSpace(new Pt(i, 0f), true);
            if (point.X > plotArea.X - 10f && point.X < plotArea.X + plotArea.Width)
            {
                int localIndex = (int)(i / totalItemWidth);
                int index = originIndex + localIndex;
                string message = string.Empty;
                if (barTimes == null)
                {
                    message = index.ToString(CultureInfo.InvariantCulture);
                }
                else if (barTimes.Count > localIndex)
                {
                    message = FormatShortDateTime(barTimes[localIndex]);
                }

                ticks.Add(new XAxisTick(
                    point.X,
                    plotArea.Bottom,
                    plotArea.Bottom + XTickLength,
                    index,
                    message));
            }
        }

        return ticks;
    }

    /// <summary>
    /// The price labels and their ticks: spaced by the horizontal grid
    /// spacing, snapped to a multiple of it and rounded to the decimal
    /// count that spacing's own digits imply.
    /// </summary>
    public static IReadOnlyList<YAxisLabel> BuildYAxisLabels(
        RectF drawingSpaceLimit,
        float yAxisLabelSpacing,
        int leftMargin,
        int measuredSampleWidth,
        ChartTransform transform,
        PixelRect plotArea)
    {
        var labels = new List<YAxisLabel>();
        float actualYSpacing = yAxisLabelSpacing;
        int maxDecimalPlaces = actualYSpacing.ToString(CultureInfo.InvariantCulture).Length - 1;

        float yStart = (int)(drawingSpaceLimit.Y / actualYSpacing);
        yStart = yStart * actualYSpacing;
        yStart = (float)Math.Round(yStart, maxDecimalPlaces);

        for (float i = yStart; i < drawingSpaceLimit.Y + drawingSpaceLimit.Height; i += actualYSpacing)
        {
            i = (float)Math.Round(i, maxDecimalPlaces);
            Pt point = transform.DrawingSpaceToActualSpace(new Pt(0f, i), true);
            if (point.Y > plotArea.Y && point.Y < plotArea.Y + plotArea.Height)
            {
                labels.Add(new YAxisLabel(
                    leftMargin - measuredSampleWidth - YLabelInset,
                    point.Y,
                    i,
                    i.ToString(PriceLabelFormat, CultureInfo.InvariantCulture),
                    leftMargin - YTickLength,
                    leftMargin));
            }
        }

        return labels;
    }

    /// <summary>
    /// The grid lines: the vertical ones every ten items, the horizontal
    /// ones at the price spacing, each snapped to a multiple of its own
    /// spacing and drawn over the clip rectangle.
    /// </summary>
    public static IReadOnlyList<GridLine> BuildGridLines(
        RectF drawingSpaceLimit,
        RectF clipRectangle,
        float verticalSpacingInItems,
        float totalItemWidth,
        float horizontalSpacing)
    {
        var lines = new List<GridLine>();

        float actualSpacing = verticalSpacingInItems * totalItemWidth;
        float starting = (int)(drawingSpaceLimit.X / actualSpacing);
        starting = starting * actualSpacing;

        float spaceTop = drawingSpaceLimit.Y + drawingSpaceLimit.Height;
        float spaceRight = drawingSpaceLimit.X + drawingSpaceLimit.Width;
        float clipTop = clipRectangle.Y + clipRectangle.Height;
        float clipRight = clipRectangle.X + clipRectangle.Width;

        for (float x = starting; x <= spaceRight; x += actualSpacing)
        {
            if (x >= clipRectangle.X && x <= clipRectangle.X + clipRectangle.Width + actualSpacing)
            {
                float top = Math.Max(drawingSpaceLimit.Y, clipRectangle.Y);
                float bottom = Math.Min(spaceTop, clipTop);
                lines.Add(new GridLine(x, top, x, bottom));
            }
        }

        float horizontalActual = horizontalSpacing;
        float horizontalStarting = (int)(drawingSpaceLimit.Y / horizontalActual);
        horizontalStarting = horizontalStarting * horizontalActual;

        for (float y = horizontalStarting; y <= spaceTop; y += horizontalActual)
        {
            if (y >= clipRectangle.Y && y <= clipRectangle.Y + clipRectangle.Height)
            {
                float left = Math.Min(drawingSpaceLimit.X, clipRectangle.X);
                float right = Math.Max(spaceRight, clipRight);
                lines.Add(new GridLine(left, y, right, y));
            }
        }

        return lines;
    }
}
