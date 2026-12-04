using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Fxpa.Core.Data;

public static class CdlLoader
{
    /// <summary>
    /// Loads a bundled ".cdl" bar file (format yyyyMMdd,HHmmss,open,high,
    /// low,close). Rows that fail to parse are skipped silently — that
    /// behaviour is part of the ported contract and is pinned by the
    /// fixture test (5,320 rows in, 3,300 bars out).
    /// </summary>
    public static bool Load(string fileName, out List<Bar> bars)
    {
        bars = new List<Bar>();
        try
        {
            using TextReader reader = new StreamReader(fileName);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                try
                {
                    string[] parts = line.Split(',');
                    string date = parts[0].Trim();
                    string time = parts[1].Trim();
                    var timeValue = new DateTime(
                        int.Parse(date.Substring(0, 4)),
                        int.Parse(date.Substring(4, 2)),
                        int.Parse(date.Substring(6, 2)),
                        int.Parse(time.Substring(0, 2)),
                        int.Parse(time.Substring(2, 2)),
                        int.Parse(time.Substring(4, 2)));
                    bars.Add(new Bar(
                        timeValue,
                        double.Parse(parts[2].Trim(), NumberFormatInfo.InvariantInfo),
                        double.Parse(parts[3].Trim(), NumberFormatInfo.InvariantInfo),
                        double.Parse(parts[4].Trim(), NumberFormatInfo.InvariantInfo),
                        double.Parse(parts[5].Trim(), NumberFormatInfo.InvariantInfo),
                        0d));
                }
                catch (Exception)
                {
                    // Malformed row: silently skipped, as in the source loader.
                }
            }

            return true;
        }
        catch (Exception)
        {
            bars.Clear();
            return false;
        }
    }
}
