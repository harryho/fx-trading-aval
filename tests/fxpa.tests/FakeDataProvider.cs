using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;

namespace fxpa.tests;

/// <summary>
/// A minimal in-memory provider used to drive the indicator classes from
/// tests. It serves the same deterministic series the golden fixtures
/// were generated from; open is served as close, as the source's own
/// provider did, so the (O+H+L+C)/4 average matches the fixture
/// generator's convention.
/// </summary>
public sealed class FakeDataProvider : IDataProvider
{
    private readonly List<Bar> _units = new();

    public FakeDataProvider(double[] close, double[] high, double[] low, double[] volume, DateTime start)
    {
        for (int i = 0; i < close.Length; i++)
        {
            _units.Add(new Bar(start.AddMinutes(i), close[i], high[i], low[i], close[i], volume[i]));
        }
    }

    public int DataUnitCount => _units.Count;

    public double[] GetDataValues(Bar.DataValueSourceEnum valueEnum)
        => GetDataValues(valueEnum, 0, _units.Count);

    public double[] GetDataValues(Bar.DataValueSourceEnum valueEnum, int startingIndex, int indexCount)
    {
        int end = Math.Min(startingIndex + indexCount, _units.Count);
        var slice = _units.Skip(startingIndex).Take(Math.Max(0, end - startingIndex)).ToList();

        return valueEnum switch
        {
            Bar.DataValueSourceEnum.Open => slice.Select(b => b.Open).ToArray(),
            Bar.DataValueSourceEnum.High => slice.Select(b => b.High).ToArray(),
            Bar.DataValueSourceEnum.Low => slice.Select(b => b.Low).ToArray(),
            Bar.DataValueSourceEnum.Close => slice.Select(b => b.Close).ToArray(),
            Bar.DataValueSourceEnum.Volume => slice.Select(b => b.Volume).ToArray(),
            Bar.DataValueSourceEnum.Average => slice.Select(b => b.Average).ToArray(),
            _ => throw new NotSupportedException($"unsupported value source: {valueEnum}"),
        };
    }
}
