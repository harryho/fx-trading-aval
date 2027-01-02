namespace Fxpa.Core.Charting;

/// <summary>
/// The chart's pixel and drawing space mapping. All pixel math of every
/// renderer goes through this type, so the mapping has exactly one home;
/// renderers own colours and strokes, never a second copy of this logic.
/// </summary>
public class ChartTransform
{
    private readonly Matrix2x3 _drawingSpaceTransform = new();

    public ChartTransform()
    {
        // Y is flipped: drawing grows bottom-up while pixels grow top-down.
        _drawingSpaceTransform.Scale(1f, -1f);
    }

    public Matrix2x3 DrawingSpaceTransform
    {
        get
        {
            var copy = new Matrix2x3();
            copy.SetElements(_drawingSpaceTransform.Elements);
            return copy;
        }
    }

    /// <summary>The pixel column drawing-space column nought falls on.</summary>
    public float OriginX => _drawingSpaceTransform.Elements[4];

    /// <summary>The pixels one drawing-space column takes across.</summary>
    public float ZoomX => _drawingSpaceTransform.Elements[0];

    public void ScaleDrawingSpaceTransform(float x, float y)
        => _drawingSpaceTransform.Scale(x, y);

    public void ScaleDrawingSpaceTransform(float x, float y, TransformOrder order)
        => _drawingSpaceTransform.Scale(x, y, order);

    public void TranslateDrawingSpaceTransform(float x, float y)
        => _drawingSpaceTransform.Translate(x, y);

    public void TranslateDrawingSpaceTransform(float x, float y, TransformOrder order)
        => _drawingSpaceTransform.Translate(x, y, order);

    public void SynchronizeDrawingSpaceXAxis(ChartTransform masterWrapper)
    {
        float[] elements = _drawingSpaceTransform.Elements;

        // Modify the matrix only in X direction.
        elements[0] = masterWrapper.DrawingSpaceTransform.Elements[0];
        elements[4] = masterWrapper.DrawingSpaceTransform.Elements[4];

        _drawingSpaceTransform.SetElements(elements);
    }

    public Pt ActualSpaceToDrawingSpace(Pt point, bool translationMode)
    {
        // Degenerate (non-invertible) transforms abandon the calculation
        // and yield the origin, exactly as the source wrapper does.
        if (_drawingSpaceTransform.IsInvertible == false)
        {
            return new Pt(0f, 0f);
        }

        var matrix = DrawingSpaceTransform;
        matrix.Invert();
        return Transform(matrix, point, translationMode);
    }

    // A paint maps every corner of every bar through here, so the
    // matrix is read where it is and no array is made for one point.
    public Pt DrawingSpaceToActualSpace(Pt point, bool translationMode)
        => Transform(_drawingSpaceTransform, point, translationMode);

    private static Pt Transform(Matrix2x3 matrix, Pt point, bool translationMode)
        => translationMode ? matrix.TransformPoint(point) : matrix.TransformVector(point);
}
