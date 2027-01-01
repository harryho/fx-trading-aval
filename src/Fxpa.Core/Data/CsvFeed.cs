using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Fxpa.Core.Data;

/// <summary>
/// Bars a trader brings in a CSV file, in the format the source writes
/// them: read whole or not at all, with what went wrong in the trader's
/// words, and the symbol and the period they most likely are.
/// </summary>
public static class CsvFeed
{
    /// <summary>
    /// Reads a file's bars. A file that is missing, cannot be read as
    /// bars, holds none, has a price that is not a number above nought,
    /// or whose bars do not run from the oldest to the newest is refused
    /// whole, and the detail says which.
    /// </summary>
    public static bool TryRead(string path, out List<Bar> bars, out string detail)
    {
        string name = Path.GetFileName(path);
        if (!File.Exists(path))
        {
            bars = new List<Bar>();
            detail = "the file " + path + " is missing";
            return false;
        }

        if (!CsvFormat.Load(path, out bars))
        {
            detail = name + " could not be read as bars: each line is a date, a time, the open, the high, the low, "
                     + "the close and the volume, as File › Export CSV writes them";
            return false;
        }

        if (bars.Count == 0)
        {
            detail = name + " holds no bars";
            return false;
        }

        for (int i = 0; i < bars.Count; i++)
        {
            Bar bar = bars[i];
            if (!Priced(bar.Open) || !Priced(bar.High) || !Priced(bar.Low) || !Priced(bar.Close))
            {
                bars.Clear();
                detail = string.Create(CultureInfo.InvariantCulture, $"{name}'s row {i + 1} has a price that is not a number above nought");
                return false;
            }

            if (i > 0 && bar.Time <= bars[i - 1].Time)
            {
                bars.Clear();
                detail = name + "'s bars do not run from the oldest to the newest";
                return false;
            }
        }

        detail = string.Empty;
        return true;
    }

    private static bool Priced(double price) => double.IsFinite(price) && price > 0d;

    /// <summary>
    /// The symbol a file's name begins with, or holds first - "EURUSD"
    /// in "EURUSD_H1.csv" - or the one given where it names none.
    /// </summary>
    public static Symbol GuessSymbol(string path, Symbol otherwise)
    {
        string name = Path.GetFileNameWithoutExtension(path).ToUpperInvariant();
        Symbol? found = null;
        int at = int.MaxValue;
        foreach (Symbol symbol in Enum.GetValues<Symbol>())
        {
            if (symbol == Symbol.UNKNOWN)
            {
                continue;
            }

            int place = name.IndexOf(symbol.ToString(), StringComparison.Ordinal);
            if (place >= 0 && place < at)
            {
                at = place;
                found = symbol;
            }
        }

        return found ?? otherwise;
    }

    /// <summary>
    /// The period bars most likely are: the one whose length is the
    /// commonest step between two bars, or the longest no longer than
    /// the shortest step where none is. A step over a night or a
    /// weekend is the rarer, so it does not decide.
    /// </summary>
    public static Interval GuessPeriod(IReadOnlyList<Bar> bars)
    {
        if (bars.Count < 2)
        {
            return Interval.MIN1;
        }

        var steps = new Dictionary<TimeSpan, int>();
        TimeSpan shortest = TimeSpan.MaxValue;
        for (int i = 1; i < bars.Count; i++)
        {
            TimeSpan step = bars[i].Time - bars[i - 1].Time;
            steps[step] = steps.GetValueOrDefault(step) + 1;
            shortest = step < shortest ? step : shortest;
        }

        TimeSpan commonest = shortest;
        foreach (KeyValuePair<TimeSpan, int> step in steps)
        {
            if (step.Value > steps[commonest] || (step.Value == steps[commonest] && step.Key < commonest))
            {
                commonest = step.Key;
            }
        }

        Interval guess = Interval.MIN1;
        foreach (Interval period in Enum.GetValues<Interval>())
        {
            TimeSpan length = AppConst.AppTimeSpans[period];
            if (length == commonest)
            {
                return period;
            }

            if (length <= shortest)
            {
                guess = period;
            }
        }

        return guess;
    }
}
