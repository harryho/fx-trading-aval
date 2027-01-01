using System;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// A paint maps every corner of every bar from the drawing space to
/// pixels. One point is mapped to the same bits as the matrix maps it
/// in an array, and the mapping takes nothing from the heap.
/// </summary>
public class PointMappingTests
{
    private static ChartTransform Transform()
    {
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(1f, 813.7f);
        transform.TranslateDrawingSpaceTransform(40.5f, 1243.25f, TransformOrder.Append);
        transform.TranslateDrawingSpaceTransform(-311.4f, 7.3f, TransformOrder.Append);
        transform.ScaleDrawingSpaceTransform(0.37f, 1.9f, TransformOrder.Prepend);
        return transform;
    }

    private static readonly Pt[] Points =
    {
        new(0f, 0f), new(8f, 1.5476f), new(26399.5f, 1.61234f), new(-13.25f, 0.0001f), new(1e6f, -3.3f), new(0.1f, 0.2f),
    };

    [Fact]
    public void One_point_is_mapped_to_the_bits_the_matrix_gives_it_in_an_array()
    {
        ChartTransform transform = Transform();
        Matrix2x3 matrix = transform.DrawingSpaceTransform;
        foreach (Pt point in Points)
        {
            Pt asPoint = transform.DrawingSpaceToActualSpace(point, true);
            Pt inArray = matrix.TransformPoints(new[] { point })[0];
            Assert.Equal(BitConverter.SingleToInt32Bits(inArray.X), BitConverter.SingleToInt32Bits(asPoint.X));
            Assert.Equal(BitConverter.SingleToInt32Bits(inArray.Y), BitConverter.SingleToInt32Bits(asPoint.Y));

            Pt asVector = transform.DrawingSpaceToActualSpace(point, false);
            Pt vectorInArray = matrix.TransformVectors(new[] { point })[0];
            Assert.Equal(BitConverter.SingleToInt32Bits(vectorInArray.X), BitConverter.SingleToInt32Bits(asVector.X));
            Assert.Equal(BitConverter.SingleToInt32Bits(vectorInArray.Y), BitConverter.SingleToInt32Bits(asVector.Y));
        }

        // The translation is in the one and not in the other, or the two modes would be one.
        Assert.NotEqual(
            transform.DrawingSpaceToActualSpace(Points[1], true).X, transform.DrawingSpaceToActualSpace(Points[1], false).X);
    }

    [Fact]
    public void Mapping_a_point_to_pixels_takes_nothing_from_the_heap()
    {
        ChartTransform transform = Transform();
        float sum = 0f;
        for (int warm = 0; warm < 100; warm++)
        {
            sum += DrawingSpace.ToPixels(transform, Points[warm % Points.Length]).X;
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            sum += DrawingSpace.ToPixels(transform, Points[i % Points.Length]).Y;
        }

        long taken = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, taken);
        Assert.False(float.IsNaN(sum));
    }
}
