using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// The application's one home for the signals the panels read. The
/// source kept a global list that nothing in the app ever fills; this
/// store keeps that truth - it exists, it filters at read time by the
/// bound session's symbol, and no production code writes it. The tests
/// populate it as the witness the panels' rules are proven against.
/// </summary>
public sealed class SignalBoard
{
    private readonly object _lock = new();
    private readonly List<SignalRecord> _records = new();

    /// <summary>The store's one write path. Production never calls it.</summary>
    public void Record(SignalRecord record)
    {
        lock (_lock)
        {
            _records.Add(record);
        }
    }

    /// <summary>Every record, in the order it was recorded.</summary>
    public IReadOnlyList<SignalRecord> All
    {
        get
        {
            lock (_lock)
            {
                return new List<SignalRecord>(_records);
            }
        }
    }

    /// <summary>
    /// The projection both panels read: the records whose symbol is the
    /// asked one, newest first - the source's own comparison, turned
    /// around.
    /// </summary>
    public IReadOnlyList<SignalRecord> For(Symbol symbol)
    {
        var rows = new List<SignalRecord>();
        lock (_lock)
        {
            foreach (SignalRecord record in _records)
            {
                if (record.Symbol == symbol)
                {
                    rows.Add(record);
                }
            }
        }

        rows.Sort(NewestFirst);
        return rows;
    }

    private static int NewestFirst(SignalRecord left, SignalRecord right)
        => left.ActTime.CompareTo(right.ActTime) * (-1);
}
