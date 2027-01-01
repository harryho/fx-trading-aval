namespace Fxpa.Core.Charting;

/// <summary>
/// Row-vector affine transform carrying the element order of the source
/// GDI+ Matrix (m11, m12, m21, m22, dx, dy): a point transforms as
/// x' = x*m11 + y*m21 + dx, y' = x*m12 + y*m22 + dy. Prepend composes the
/// new operation before the accumulated one, Append after it.
/// </summary>
public class Matrix2x3
{
    private float _m11 = 1f;
    private float _m12;
    private float _m21;
    private float _m22 = 1f;
    private float _dx;
    private float _dy;

    public float[] Elements => new[] { _m11, _m12, _m21, _m22, _dx, _dy };

    public bool IsInvertible
    {
        get
        {
            float determinant = _m11 * _m22 - _m12 * _m21;
            return determinant != 0f && !float.IsNaN(determinant);
        }
    }

    public void SetElements(float[] elements)
    {
        _m11 = elements[0];
        _m12 = elements[1];
        _m21 = elements[2];
        _m22 = elements[3];
        _dx = elements[4];
        _dy = elements[5];
    }

    public void Scale(float sx, float sy, TransformOrder order = TransformOrder.Prepend)
    {
        var op = new Matrix2x3 { _m11 = sx, _m22 = sy };
        Compose(op, order);
    }

    public void Translate(float tx, float ty, TransformOrder order = TransformOrder.Prepend)
    {
        var op = new Matrix2x3 { _dx = tx, _dy = ty };
        Compose(op, order);
    }

    public void Invert()
    {
        float determinant = _m11 * _m22 - _m12 * _m21;
        if (determinant == 0f || float.IsNaN(determinant))
        {
            throw new InvalidOperationException("transform is not invertible");
        }

        // Compute the inverse from the original elements first, then assign.
        float m11 = _m22 / determinant;
        float m12 = -_m12 / determinant;
        float m21 = -_m21 / determinant;
        float m22 = _m11 / determinant;
        float dx = (_m21 * _dy - _m22 * _dx) / determinant;
        float dy = (_m12 * _dx - _m11 * _dy) / determinant;
        _m11 = m11;
        _m12 = m12;
        _m21 = m21;
        _m22 = m22;
        _dx = dx;
        _dy = dy;
    }

    public Pt TransformPoint(Pt point)
        => new(point.X * _m11 + point.Y * _m21 + _dx, point.X * _m12 + point.Y * _m22 + _dy);

    public Pt TransformVector(Pt vector)
        => new(vector.X * _m11 + vector.Y * _m21, vector.X * _m12 + vector.Y * _m22);

    public Pt[] TransformPoints(Pt[] points)
    {
        var result = new Pt[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            result[i] = TransformPoint(points[i]);
        }

        return result;
    }

    public Pt[] TransformVectors(Pt[] vectors)
    {
        var result = new Pt[vectors.Length];
        for (int i = 0; i < vectors.Length; i++)
        {
            result[i] = TransformVector(vectors[i]);
        }

        return result;
    }

    private void Compose(Matrix2x3 op, TransformOrder order)
    {
        // (left · right) in row-vector convention.
        static Matrix2x3 Multiply(Matrix2x3 left, Matrix2x3 right) => new()
        {
            _m11 = left._m11 * right._m11 + left._m12 * right._m21,
            _m12 = left._m11 * right._m12 + left._m12 * right._m22,
            _m21 = left._m21 * right._m11 + left._m22 * right._m21,
            _m22 = left._m21 * right._m12 + left._m22 * right._m22,
            _dx = left._dx * right._m11 + left._dy * right._m21 + right._dx,
            _dy = left._dx * right._m12 + left._dy * right._m22 + right._dy,
        };

        var composed = order == TransformOrder.Prepend ? Multiply(op, this) : Multiply(this, op);
        SetElements(composed.Elements);
    }
}
