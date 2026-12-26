using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The reading store: one home, the symbol filter at read time, the
/// newest-first order, and the honest empty - production never writes
/// it, so a fresh store is exactly what the shipped app shows.
/// </summary>
public class SignalBoardTests
{
    private static SignalRecord Record(
        Symbol symbol,
        DateTime actTime,
        double profitPrice = 0d,
        int arrow = 1,
        double stopGainPrice = 0d)
    {
        return new SignalRecord(
            symbol,
            1.2345,
            actTime,
            arrow,
            1.2,
            stopGainPrice,
            actTime.AddMinutes(30),
            profitPrice,
            profitPrice > 0 ? 12 : 0);
    }

    [Fact]
    public void A_fresh_store_is_empty()
    {
        SignalBoard board = new();

        Assert.Empty(board.All);
        Assert.Empty(board.For(Symbol.GBPUSD));
    }

    [Fact]
    public void The_projection_holds_only_the_asked_symbols_records()
    {
        SignalBoard board = new();
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 10, 0, 0)));
        board.Record(Record(Symbol.EURUSD, new DateTime(2026, 1, 2, 11, 0, 0)));
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 12, 0, 0)));

        IReadOnlyList<SignalRecord> rows = board.For(Symbol.GBPUSD);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(Symbol.GBPUSD, row.Symbol));
    }

    [Fact]
    public void The_projection_sorts_newest_first()
    {
        SignalBoard board = new();
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 10, 0, 0)));
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 12, 0, 0)));
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 11, 0, 0)));

        IReadOnlyList<SignalRecord> rows = board.For(Symbol.GBPUSD);

        Assert.Equal(new DateTime(2026, 1, 2, 12, 0, 0), rows[0].ActTime);
        Assert.Equal(new DateTime(2026, 1, 2, 11, 0, 0), rows[1].ActTime);
        Assert.Equal(new DateTime(2026, 1, 2, 10, 0, 0), rows[2].ActTime);
    }

    [Fact]
    public void The_store_is_the_one_home_and_the_projection_reads_it()
    {
        SignalBoard board = new();
        SignalRecord record = Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 10, 0, 0));
        board.Record(record);

        Assert.Same(record, board.For(Symbol.GBPUSD)[0]);
        Assert.Same(record, board.All[0]);
    }
}
