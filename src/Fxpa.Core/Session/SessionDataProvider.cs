using System.Collections.Generic;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;

namespace Fxpa.Core.Session;

/// <summary>
/// The data provider an indicator reads: the session's own bars, by the
/// same price-source names the source's provider uses.
/// </summary>
public sealed class SessionDataProvider : IDataProvider
{
    private readonly AnalysisSession _session;

    public SessionDataProvider(AnalysisSession session)
    {
        _session = session;
    }

    public int DataUnitCount => _session.Bars.Count;

    public double[] GetDataValues(Bar.DataValueSourceEnum valueEnum)
        => GetDataValues(valueEnum, 0, DataUnitCount);

    public double[] GetDataValues(Bar.DataValueSourceEnum valueEnum, int startingIndex, int indexCount)
    {
        var values = new double[indexCount];
        IReadOnlyList<Bar> bars = _session.Bars;

        for (int i = 0; i < indexCount; i++)
        {
            int index = startingIndex + i;
            values[i] = index < bars.Count ? Value(bars[index], valueEnum) : 0d;
        }

        return values;
    }

    private static double Value(Bar bar, Bar.DataValueSourceEnum source) => source switch
    {
        Bar.DataValueSourceEnum.High => bar.High,
        Bar.DataValueSourceEnum.Low => bar.Low,
        Bar.DataValueSourceEnum.Average => bar.Average,
        Bar.DataValueSourceEnum.Open => bar.Open,
        Bar.DataValueSourceEnum.Volume => bar.Volume,
        _ => bar.Close,
    };
}
