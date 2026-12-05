namespace Fxpa.Core.Indicators;

/// <summary>
/// One named output line of an indicator.
/// </summary>
public class IndicatorResultSet
{
    private double[] _values;

    public IndicatorResultSet(string name, double[] values)
    {
        Name = name;
        _values = values;
    }

    public string Name { get; }

    public double[] Values => _values;

    public void Clear() => _values = new double[0];

    public void SetValues(double[] values) => _values = values;
}
