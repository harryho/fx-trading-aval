using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Fxpa.Core.Session;

/// <summary>
/// The wording of what the trader reads beside the chart: a value of an
/// indicator, a name the code spells as one word, and a setting of an
/// indicator.
/// </summary>
public static class ReadoutText
{
    // The settings whose own names do not read as a trader says them.
    // The library's names and the app's own indicators' are both here,
    // so a setting reads the same whichever kind of indicator has it.
    private static readonly Dictionary<string, string> Settings = new(StringComparer.Ordinal)
    {
        ["TimePeriod"] = "Period",
        ["TimePeriod1"] = "First period",
        ["TimePeriod2"] = "Second period",
        ["TimePeriod3"] = "Third period",
        ["Signal"] = "Signal period",
        ["NbDev"] = "Deviations",
        ["NbDevUp"] = "Deviations up",
        ["NbDevDn"] = "Deviations down",
        ["VFactor"] = "Volume factor",
        ["FastK_Period"] = "Fast %K period",
        ["FastKPeriod"] = "Fast %K period",
        ["FastD_Period"] = "Fast %D period",
        ["FastD_MAType"] = "Fast %D MA type",
        ["SlowK_Period"] = "Slow %K period",
        ["SlowKPeriod"] = "Slow %K period",
        ["SlowK_MAType"] = "Slow %K MA type",
        ["SlowD_Period"] = "Slow %D period",
        ["SlowDPeriod"] = "Slow %D period",
        ["SlowD_MAType"] = "Slow %D MA type",
        ["AccelerationInitLong"] = "Long start acceleration",
        ["AccelerationLong"] = "Long acceleration",
        ["AccelerationMaxLong"] = "Long maximum acceleration",
        ["AccelerationInitShort"] = "Short start acceleration",
        ["AccelerationShort"] = "Short acceleration",
        ["AccelerationMaxShort"] = "Short maximum acceleration",
    };

    /// <summary>What stands for a value that is not there.</summary>
    public const string Missing = "–";

    /// <summary>
    /// An indicator's value, to the decimals its size needs: two for one
    /// of ten or more, which an oscillator's level is; four for one of
    /// one or more, which a price is; five for a smaller one, which a
    /// difference of two prices is.
    /// </summary>
    public static string Value(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return Missing;
        }

        double size = Math.Abs(value);
        return value.ToString(size >= 10d ? "0.00" : size >= 1d ? "0.0000" : "0.00000", CultureInfo.InvariantCulture);
    }

    // The largest value of each sign at each size is written the longest of its kind, and the longest of those is the
    // widest. Of two as long, the one without a sign has a figure more, which is wider, so the signless kinds come first.
    public static string Widest(IReadOnlyList<double> values)
    {
        Span<double> largest = stackalloc double[6];
        largest.Fill(double.NaN);
        foreach (double value in values)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                continue;
            }

            double size = Math.Abs(value);
            int kind = (value < 0d ? 3 : 0) + (size >= 10d ? 2 : size >= 1d ? 1 : 0);
            if (!(largest[kind] >= size))
            {
                largest[kind] = size;
            }
        }

        string widest = Missing;
        for (int kind = 0; kind < largest.Length; kind++)
        {
            if (double.IsNaN(largest[kind]))
            {
                continue;
            }

            string text = Value(kind >= 3 ? -largest[kind] : largest[kind]);
            if (text.Length > widest.Length)
            {
                widest = text;
            }
        }

        return widest;
    }

    /// <summary>
    /// A setting of an indicator as a trader says it: the library's
    /// "optInTimePeriod" reads "Period" and its "optInNbDevUp" reads
    /// "Deviations up". A name with no wording of its own is read out as
    /// its words.
    /// </summary>
    public static string Setting(string name)
    {
        string own = name.StartsWith("optIn", StringComparison.Ordinal) ? name.Substring(5) : name;
        return Settings.TryGetValue(own, out string? wording) ? wording : Words(own);
    }

    /// <summary>
    /// A name as words: "HorizontalLine" reads "Horizontal line",
    /// "MACDHistory" reads "MACD history", and an output the catalogue
    /// calls "outReal" reads "Real".
    /// </summary>
    public static string Words(string name)
    {
        string trimmed = name.StartsWith("out", StringComparison.Ordinal) && name.Length > 3 && char.IsUpper(name[3])
            ? name.Substring(3)
            : name;

        var words = new StringBuilder(trimmed.Length + 4);
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            bool startsWord = i > 0 && char.IsUpper(c)
                && (char.IsLower(trimmed[i - 1]) || (i + 1 < trimmed.Length && char.IsLower(trimmed[i + 1])));
            if (startsWord)
            {
                words.Append(' ');
            }

            // A word after the first is lowered; a capital that stands
            // alone or begins an acronym is kept.
            bool word = i + 1 < trimmed.Length && char.IsLower(trimmed[i + 1]);
            words.Append(startsWord && word ? char.ToLowerInvariant(c) : c);
        }

        return words.ToString();
    }
}
