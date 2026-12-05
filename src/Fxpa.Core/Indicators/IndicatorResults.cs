using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Fxpa.Core.Indicators;

/// <summary>
/// Hosts an indicator's result sets. Each set is NaN-filled up to the
/// warm-up index the computation reports, then carries the produced
/// values.
/// </summary>
public class IndicatorResults
{
    private readonly List<IndicatorResultSet> _resultSets = new();
    private double[] _signals = new double[0];
    private int _actualResultSetStartingIndex;

    private int ActualResultsLength => _signals.Length;

    public IndicatorResults(string[] resultSetNames)
    {
        foreach (string name in resultSetNames)
        {
            _resultSets.Add(new IndicatorResultSet(name, new double[0]));
        }
    }

    public IndicatorResultSet[] ResultSets => _resultSets.ToArray();

    public void Clear()
    {
        _signals = new double[0];
        _actualResultSetStartingIndex = 0;
        foreach (IndicatorResultSet set in _resultSets)
        {
            set.Clear();
        }
    }

    public bool SetResultSetValues(string name, int startIndex, int count, double[] inputResult)
    {
        IndicatorResultSet? set = GetResultSetByName(name);
        if (set == null)
        {
            return false;
        }

        Debug.Assert(ActualResultsLength == startIndex + count || ActualResultsLength == 0, "Result size mismatch.");
        if (ActualResultsLength == 0)
        {
            _signals = new double[startIndex + count];
        }

        _actualResultSetStartingIndex = Math.Max(_actualResultSetStartingIndex, startIndex + 1);

        double[] finalResult = new double[startIndex + count];
        for (int i = 0; i < startIndex + count; i++)
        {
            if (i < startIndex)
            {
                finalResult[i] = double.NaN;
            }
            else
            {
                finalResult[i] = inputResult[i - startIndex];
            }
        }

        set.SetValues(finalResult);
        return true;
    }

    private IndicatorResultSet? GetResultSetByName(string name)
    {
        foreach (IndicatorResultSet set in _resultSets)
        {
            if (set.Name == name)
            {
                return set;
            }
        }

        return null;
    }
}
