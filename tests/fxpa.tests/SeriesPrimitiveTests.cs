using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Numeric contracts for the three plain-value primitives and for the
/// range they draw: the line, the histogram and the coloured area share
/// one implementation and one clip-to-index range.
/// </summary>
public class SeriesPrimitiveTests
{
    private const float ItemWidth = 4f;
    private const float ItemMargin = 2f;
    private const float Pitch = ItemWidth + ItemMargin;

    // One missing value in the middle of the run.
    private static readonly float[] Values = { 1f, 2f, float.NaN, float.NaN, 5f, 6f };

    // A unit whose first value is missing and whose second is not.
    private static readonly float[] WideUnitValues = { float.NaN, 7f, float.NaN, 4f };

    // A unit with nothing to draw.
    private static readonly float[] AllMissing = { float.NaN, float.NaN, float.NaN, float.NaN };

    private static RectF Clip(float width) => new(0f, 0f, width, 10f);

    [Fact]
    public void The_clip_range_snaps_down_and_up_to_whole_units()
    {
        // Six pixels of pitch: the clip runs from x = 7 to x = 24, and the
        // source snaps those to the item index 1 and the item index 4.
        (int start, int end) = SeriesPrimitives.GetDrawingRange(
            new RectF(7f, 0f, 17f, 10f), originX: 0f, unitsUnification: 1,
            ItemWidth, ItemMargin);
        Assert.Equal(1, start);
        Assert.Equal(4, end);

        // With three items to a unit the start snaps down to a whole unit
        // and the end snaps up to one.
        (int wideStart, int wideEnd) = SeriesPrimitives.GetDrawingRange(
            Clip(24f), originX: 0f, unitsUnification: 3, ItemWidth, ItemMargin);
        Assert.Equal(0, wideStart);
        Assert.Equal(6, wideEnd);
    }

    [Fact]
    public void Every_primitive_starts_one_unit_past_the_clips_first_snapped_index()
    {
        // Three items to a unit: the units 1 and 2 are skipped entirely and
        // the first drawn item joins index 0 with index 3.
        IReadOnlyList<LineSegment> segments = SeriesPrimitives.BuildLine(
            new float[] { 1f, 2f, 3f, 4f, 5f, 6f }, Clip(24f), originX: 0f,
            unitsUnification: 3, ItemWidth, ItemMargin);

        Assert.Single(segments);
        Assert.Equal(0f, segments[0].X1, 5);
        Assert.Equal(1f, segments[0].Y1, 5);

        // The source draws the line segment one pitch wide, whatever the
        // unification: the segment ends a single item past its start.
        Assert.Equal(6f, segments[0].X2, 5);
        Assert.Equal(4f, segments[0].Y2, 5);
    }

    [Fact]
    public void The_line_joins_consecutive_values_and_breaks_across_a_missing_one()
    {
        IReadOnlyList<LineSegment> segments = SeriesPrimitives.BuildLine(
            Values, Clip(24f), originX: 0f, unitsUnification: 1, ItemWidth, ItemMargin);

        // Only the first pair is drawable: the second pair runs into the
        // missing value and the third starts on one.
        Assert.Single(segments);
        Assert.Equal(0f, segments[0].X1, 5);
        Assert.Equal(1f, segments[0].Y1, 5);
        Assert.Equal(6f, segments[0].X2, 5);
        Assert.Equal(2f, segments[0].Y2, 5);
    }

    [Fact]
    public void The_histogram_bar_height_is_the_mean_of_the_units_finite_values()
    {
        IReadOnlyList<HistogramBar> bars = SeriesPrimitives.BuildHistogram(
            Values, Clip(24f), originX: 0f, unitsUnification: 1, ItemWidth, ItemMargin);

        // Two bars: the first unit averages 1 and 2, the second averages
        // the one finite value it holds.
        Assert.Equal(2, bars.Count);
        Assert.Equal(1.5000f, bars[0].Height, 4);
        Assert.Equal(2.0000f, bars[1].Height, 4);
    }

    [Fact]
    public void The_histogram_draws_no_bar_when_the_unit_has_no_finite_value()
    {
        IReadOnlyList<HistogramBar> bars = SeriesPrimitives.BuildHistogram(
            Values, Clip(24f), originX: 0f, unitsUnification: 1, ItemWidth, ItemMargin);

        // The third unit holds two missing values only - no bar for it.
        Assert.Equal(2, bars.Count);

        IReadOnlyList<HistogramBar> none = SeriesPrimitives.BuildHistogram(
            AllMissing, Clip(24f), originX: 0f, unitsUnification: 3, ItemWidth, ItemMargin);
        Assert.Empty(none);
    }

    [Fact]
    public void A_negative_mean_hangs_the_histogram_bar_downward()
    {
        IReadOnlyList<HistogramBar> bars = SeriesPrimitives.BuildHistogram(
            new float[] { -4f, -2f }, Clip(24f), originX: 0f, unitsUnification: 1,
            ItemWidth, ItemMargin);

        Assert.Single(bars);
        Assert.Equal(3.0000f, bars[0].Height, 4);
        Assert.Equal(-3.0000f, bars[0].Y, 4);
    }

    [Fact]
    public void The_filled_histogram_bar_spans_the_unit_and_the_outlined_one_spans_a_single_item()
    {
        IReadOnlyList<HistogramBar> bars = SeriesPrimitives.BuildHistogram(
            new float[] { 1f, 2f, 3f, 4f, 5f, 6f }, Clip(24f), originX: 0f,
            unitsUnification: 3, ItemWidth, ItemMargin);

        Assert.Single(bars);
        Assert.Equal(12f, bars[0].FillWidth, 5);      // three items of four pixels
        Assert.Equal(4f, bars[0].OutlineWidth, 5);    // one item
    }

    [Fact]
    public void The_area_replaces_a_missing_endpoint_with_the_next_present_value_in_the_unit()
    {
        IReadOnlyList<AreaSegment> areas = SeriesPrimitives.BuildArea(
            WideUnitValues, Clip(24f), originX: 0f, unitsUnification: 3, ItemWidth, ItemMargin);

        // The unit's first endpoint was missing; the next present value in
        // the unit (7) takes its place. The area spans the whole unit -
        // three items of six pixels - where the line segment spans one.
        Assert.Single(areas);
        Assert.Equal(0f, areas[0].X1, 5);
        Assert.Equal(7f, areas[0].Y1, 5);
        Assert.Equal(18f, areas[0].X2, 5);
        Assert.Equal(4f, areas[0].Y2, 5);
        Assert.Equal(0f, areas[0].BaselineY, 5);
    }

    [Fact]
    public void The_area_leaves_the_item_undrawn_when_no_value_resolves()
    {
        IReadOnlyList<AreaSegment> areas = SeriesPrimitives.BuildArea(
            AllMissing, Clip(24f), originX: 0f, unitsUnification: 3, ItemWidth, ItemMargin);

        Assert.Empty(areas);
    }
}
