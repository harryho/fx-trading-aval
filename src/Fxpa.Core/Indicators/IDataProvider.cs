using Fxpa.Core.Data;

namespace Fxpa.Core.Indicators;

/// <summary>
/// The slice of the data-provider surface indicators consume: bar counts
/// and per-source value series.
/// </summary>
public interface IDataProvider
{
    int DataUnitCount { get; }

    double[] GetDataValues(Bar.DataValueSourceEnum valueEnum);

    double[] GetDataValues(Bar.DataValueSourceEnum valueEnum, int startingIndex, int indexCount);
}
