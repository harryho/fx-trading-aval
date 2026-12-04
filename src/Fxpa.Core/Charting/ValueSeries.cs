namespace Fxpa.Core.Charting;

public class ValueSeries
{
    private readonly float[] _values;

    public ValueSeries(string name, params float[] values)
    {
        Name = name;
        _values = values;
    }

    public string Name { get; }

    public int MaximumIndex => _values.Length;

    public float GetTotalMinimum(int startIndex, int endIndex)
    {
        float min = float.MaxValue;
        for (int i = startIndex; i < endIndex && i < _values.Length; i++)
        {
            if (double.IsNaN(_values[i]) == false)
            {
                min = Math.Min(_values[i], min);
            }
        }

        return min;
    }

    public float GetTotalMaximum(int startIndex, int endIndex)
    {
        float max = float.MinValue;
        for (int i = startIndex; i < endIndex && i < _values.Length; i++)
        {
            if (double.IsNaN(_values[i]) == false)
            {
                max = Math.Max(_values[i], max);
            }
        }

        return max;
    }
}
