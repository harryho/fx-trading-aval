using System;
using System.Collections.Generic;

namespace Fxpa.Core.Charting;

/// <summary>The shape a plain-value series is drawn in.</summary>
public enum SeriesPrimitiveKind
{
    Line,
    Histogram,
    ColoredArea,
}

/// <summary>A line segment in a pane's drawing space.</summary>
public readonly record struct LineSegment(float X1, float Y1, float X2, float Y2);

/// <summary>
/// A histogram bar in a pane's drawing space. The filled bar spans the
/// whole unit; the outlined bar spans a single item.
/// </summary>
public readonly record struct HistogramBar(
    float X,
    float Y,
    float Height,
    float FillWidth,
    float OutlineWidth,
    bool Filled,
    bool Outlined);

/// <summary>
/// A coloured area item in a pane's drawing space: the two endpoints of
/// the unit and the baseline the area is filled down to.
/// </summary>
public readonly record struct AreaSegment(
    float X1,
    float Y1,
    float X2,
    float Y2,
    float BaselineY);

/// <summary>
/// The drawing primitives every plain-value series is drawn through: the
/// line, the histogram and the coloured area, over one clip-to-index
/// range.
/// </summary>
public static class SeriesPrimitives
{
    /// <summary>
    /// The range of items the clip rectangle covers, snapped down and up to
    /// whole units.
    /// </summary>
    public static (int StartIndex, int EndIndex) GetDrawingRange(
        RectF clipRectangle,
        float originX,
        int unitsUnification,
        float itemWidth,
        float itemMargin)
    {
        float pitch = itemWidth + itemMargin;
        float xStartLocation = Math.Max(0f, originX + clipRectangle.X);
        float xEndLocation = originX + clipRectangle.X + clipRectangle.Width;

        int startingIndex = (int)(xStartLocation / pitch);
        startingIndex = startingIndex / unitsUnification;
        startingIndex = startingIndex * unitsUnification;

        int endingIndex = (int)(xEndLocation / pitch);
        int leftOver = endingIndex % unitsUnification;
        endingIndex = endingIndex / unitsUnification;
        endingIndex = endingIndex * unitsUnification;
        if (leftOver > 0)
        {
            endingIndex += unitsUnification;
        }

        return (startingIndex, endingIndex);
    }

    /// <summary>
    /// The line primitive: consecutive values joined, with no segment
    /// drawn over a missing value.
    /// </summary>
    public static IReadOnlyList<LineSegment> BuildLine(
        float[] values,
        RectF clipRectangle,
        float originX,
        int unitsUnification,
        float itemWidth,
        float itemMargin)
    {
        var segments = new List<LineSegment>();
        float pitch = itemWidth + itemMargin;
        float drawingX = 0f;
        (int startIndex, int endIndex) = GetDrawingRange(
            clipRectangle, originX, unitsUnification, itemWidth, itemMargin);

        for (int i = startIndex + unitsUnification;
             i < endIndex && i < values.Length + unitsUnification - 1;
             i += unitsUnification)
        {
            int actualIndex = i;
            int actualPreviousIndex = i - unitsUnification;
            if (actualIndex >= values.Length)
            {
                actualIndex = values.Length - 1;
            }

            float previousValue = values[actualPreviousIndex];
            float value = values[actualIndex];

            if (float.IsNaN(previousValue) == false && float.IsNaN(value) == false)
            {
                segments.Add(new LineSegment(
                    drawingX, previousValue,
                    drawingX + itemMargin + itemWidth, value));
            }

            drawingX = i * pitch;
        }

        return segments;
    }

    /// <summary>
    /// The histogram primitive: the height is the mean of the unit's
    /// finite, non-missing values, and no bar is drawn when the unit holds
    /// none.
    /// </summary>
    public static IReadOnlyList<HistogramBar> BuildHistogram(
        float[] values,
        RectF clipRectangle,
        float originX,
        int unitsUnification,
        float itemWidth,
        float itemMargin,
        bool filled = true,
        bool outlined = true)
    {
        var bars = new List<HistogramBar>();
        float pitch = itemWidth + itemMargin;
        float drawingX = 0f;
        (int startIndex, int endIndex) = GetDrawingRange(
            clipRectangle, originX, unitsUnification, itemWidth, itemMargin);

        for (int i = startIndex + unitsUnification;
             i < endIndex && i < values.Length + unitsUnification - 1;
             i += unitsUnification)
        {
            int actualIndex = i;
            int actualPreviousIndex = i - unitsUnification;
            if (actualIndex >= values.Length)
            {
                actualIndex = values.Length - 1;
            }

            int unificationCount = actualIndex - actualPreviousIndex;
            double heightSum = 0d;
            int actualSumCount = 0;

            for (int j = actualPreviousIndex; j <= actualIndex; j++)
            {
                if (float.IsNaN(values[j]) || float.IsInfinity(values[j]))
                {
                    continue;
                }

                heightSum += values[j];
                actualSumCount++;
            }

            if (actualSumCount != 0)
            {
                float height = (float)(heightSum / actualSumCount);
                float y = 0f;
                if (height < 0f)
                {
                    y += height;
                    height = -height;
                }

                bars.Add(new HistogramBar(
                    drawingX, y, height,
                    itemWidth * unificationCount, itemWidth,
                    filled, outlined));
            }

            drawingX = i * pitch;
        }

        return bars;
    }

    /// <summary>
    /// The area primitive: the unit is filled between its two endpoints,
    /// and a missing endpoint takes the next present value in the unit.
    /// </summary>
    public static IReadOnlyList<AreaSegment> BuildArea(
        float[] values,
        RectF clipRectangle,
        float originX,
        int unitsUnification,
        float itemWidth,
        float itemMargin)
    {
        var areas = new List<AreaSegment>();
        float pitch = itemWidth + itemMargin;
        float drawingX = 0f;
        (int startIndex, int endIndex) = GetDrawingRange(
            clipRectangle, originX, unitsUnification, itemWidth, itemMargin);

        for (int i = startIndex + unitsUnification;
             i < endIndex && i < values.Length + unitsUnification - 1;
             i += unitsUnification)
        {
            int actualIndex = i;
            int actualPreviousIndex = i - unitsUnification;
            if (actualIndex >= values.Length)
            {
                actualIndex = values.Length - 1;
            }

            float indexValue = values[actualIndex];
            float previousItemIndexValue = values[actualPreviousIndex];
            int unificationCount = actualIndex - actualPreviousIndex;

            for (int j = actualPreviousIndex; j <= actualIndex; j++)
            {
                if (float.IsNaN(previousItemIndexValue))
                {
                    previousItemIndexValue = values[j];
                }
                else if (float.IsNaN(indexValue))
                {
                    indexValue = values[j];
                }
            }

            if (float.IsNaN(indexValue) == false && float.IsNaN(previousItemIndexValue) == false)
            {
                areas.Add(new AreaSegment(
                    drawingX, previousItemIndexValue,
                    drawingX + pitch * unificationCount, indexValue,
                    0f));
            }

            drawingX = i * pitch;
        }

        return areas;
    }
}
