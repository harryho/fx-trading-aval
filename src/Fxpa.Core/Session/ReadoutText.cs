using System;
using System.Globalization;
using System.Text;

namespace Fxpa.Core.Session;

/// <summary>
/// The wording of what the trader reads beside the chart: a value of an
/// indicator, and a name the code spells as one word.
/// </summary>
public static class ReadoutText
{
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
