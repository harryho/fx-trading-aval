using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Fxpa.Core.Data;

/// <summary>
/// Writes bars in the source's .cdl export format:
/// yyyy-MM-dd HH:mm,open,close,low,high - minute granularity, no volume,
/// and only bars that carry data. The format is deliberately not the
/// loader's: the two were not round-trip compatible in the source either,
/// and that mismatch is pinned by the contracts rather than mended here.
/// </summary>
public static class CdlExporter
{
    public static bool Save(string fileName, IReadOnlyList<Bar> bars)
    {
        try
        {
            using var writer = new StreamWriter(fileName, false);
            foreach (Bar bar in bars)
            {
                if (!CarriesData(bar))
                {
                    continue;
                }

                writer.WriteLine(
                    bar.Time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                    + "," + bar.Open.ToString(CultureInfo.InvariantCulture)
                    + "," + bar.Close.ToString(CultureInfo.InvariantCulture)
                    + "," + bar.Low.ToString(CultureInfo.InvariantCulture)
                    + "," + bar.High.ToString(CultureInfo.InvariantCulture));
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool CarriesData(Bar bar)
        => !double.IsNaN(bar.Open) && !double.IsNaN(bar.High)
        && !double.IsNaN(bar.Low) && !double.IsNaN(bar.Close);
}
