using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Fxpa.Core.Data;

/// <summary>
/// The source's CSV pair: import of dd.MM.yyyy,HH:mm,open,high,low,close,
/// volume and export of the same columns. The import fails whole on a
/// malformed row - the source's own semantics, distinct from the .cdl
/// reader's skip. Both halves parse and write with the invariant culture,
/// and the export pads its day and month - the form the source's own test
/// witness uses.
/// </summary>
public static class CsvFormat
{
    public static bool Load(string fileName, out List<Bar> bars)
    {
        bars = new List<Bar>();
        try
        {
            using var reader = new StreamReader(fileName);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] parts = line.Split(',');
                if (parts.Length != 7)
                {
                    bars.Clear();
                    return false;
                }

                string[] date = parts[0].Trim().Split('.');
                string[] time = parts[1].Trim().Split(':');
                if (date.Length < 3 || time.Length < 2)
                {
                    bars.Clear();
                    return false;
                }

                var moment = new DateTime(
                    int.Parse(date[2], CultureInfo.InvariantCulture),
                    int.Parse(date[1], CultureInfo.InvariantCulture),
                    int.Parse(date[0], CultureInfo.InvariantCulture),
                    int.Parse(time[0], CultureInfo.InvariantCulture),
                    int.Parse(time[1], CultureInfo.InvariantCulture),
                    0);

                bars.Add(new Bar(
                    moment,
                    double.Parse(parts[2].Trim(), CultureInfo.InvariantCulture),
                    double.Parse(parts[3].Trim(), CultureInfo.InvariantCulture),
                    double.Parse(parts[4].Trim(), CultureInfo.InvariantCulture),
                    double.Parse(parts[5].Trim(), CultureInfo.InvariantCulture),
                    double.Parse(parts[6].Trim(), CultureInfo.InvariantCulture)));
            }

            return true;
        }
        catch (Exception)
        {
            bars.Clear();
            return false;
        }
    }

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
                    bar.Time.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                    + "," + bar.Time.ToString("HH:mm", CultureInfo.InvariantCulture)
                    + "," + bar.Open.ToString(CultureInfo.InvariantCulture)
                    + "," + bar.High.ToString(CultureInfo.InvariantCulture)
                    + "," + bar.Low.ToString(CultureInfo.InvariantCulture)
                    + "," + bar.Close.ToString(CultureInfo.InvariantCulture)
                    + "," + bar.Volume.ToString(CultureInfo.InvariantCulture));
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
