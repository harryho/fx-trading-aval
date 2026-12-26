using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The statistics panel's rules: the seven-cell profitable row, the
/// non-profitable row's three empty trailing cells, the not-positive
/// loss rule over every cell, and the two cases that prove
/// the rule is genuinely different from the signals panel's exact zero.
/// </summary>
public class StatisticsPanelModelTests
{
    private static SignalRecord Record(
        DateTime actTime,
        int arrow = 1,
        double profitPrice = 0d,
        int profit = 0)
    {
        return new SignalRecord(
            Symbol.GBPUSD,
            1.2345,
            actTime,
            arrow,
            1.2,
            0.9876,
            actTime.AddMinutes(30),
            profitPrice,
            profit);
    }

    private static SignalRecord Record(Symbol symbol, DateTime actTime)
    {
        return new SignalRecord(
            symbol,
            1.2345,
            actTime,
            1,
            1.2,
            0.9876,
            actTime.AddMinutes(30),
            0d,
            0);
    }

    private static IReadOnlyList<PanelRow> Rows(params SignalRecord[] records)
    {
        SignalBoard board = new();
        foreach (SignalRecord record in records)
        {
            board.Record(record);
        }

        return new StatisticsPanelModel(board).RowsFor(Symbol.GBPUSD);
    }

    [Fact]
    public void A_profitable_row_carries_the_seven_cells_in_the_sources_order()
    {
        IReadOnlyList<PanelRow> rows = Rows(Record(
            new DateTime(2026, 1, 2, 10, 0, 0),
            profitPrice: 5.5d,
            profit: 25));

        Assert.Equal(7, rows[0].Cells.Count);
        Assert.Equal(
            new List<string>
            {
                "GBPUSD",
                "1.2345",
                "Up",
                "01/02/2026 10:00:00",
                "01/02/2026 10:30:00",
                "5.5",
                "25",
            },
            rows[0].Cells);
    }

    [Fact]
    public void A_non_profitable_row_carries_four_cells_with_the_last_three_empty()
    {
        IReadOnlyList<PanelRow> rows = Rows(Record(new DateTime(2026, 1, 2, 10, 0, 0)));

        Assert.Equal(7, rows[0].Cells.Count);
        Assert.Equal("", rows[0].Cells[4]);
        Assert.Equal("", rows[0].Cells[5]);
        Assert.Equal("", rows[0].Cells[6]);
        Assert.Equal("GBPUSD", rows[0].Cells[0]);
        Assert.Equal("1.2345", rows[0].Cells[1]);
    }

    [Fact]
    public void The_loss_colour_covers_every_cell_exactly_when_profit_price_is_not_positive()
    {
        IReadOnlyList<PanelRow> rows = Rows(
            Record(new DateTime(2026, 1, 2, 10, 0, 0), profitPrice: 0d),
            Record(new DateTime(2026, 1, 2, 11, 0, 0), profitPrice: -3d),
            Record(new DateTime(2026, 1, 2, 12, 0, 0), profitPrice: 5d));

        // Newest first: the profitable 12:00 row leads.
        Assert.False(rows[0].Loss);
        Assert.True(rows[1].Loss);
        Assert.True(rows[2].Loss);
        Assert.Equal(
            new List<bool> { true, true, true, true, true, true, true },
            rows[2].ColouredCells);
        Assert.Equal(
            new List<bool> { false, false, false, false, false, false, false },
            rows[0].ColouredCells);
    }

    [Fact]
    public void A_zero_profit_price_is_coloured_in_both_panels()
    {
        SignalBoard board = new();
        board.Record(Record(new DateTime(2026, 1, 2, 10, 0, 0), profitPrice: 0d));

        PanelRow signals = new SignalsPanelModel(board).RowsFor(Symbol.GBPUSD)[0];
        PanelRow statistics = new StatisticsPanelModel(board).RowsFor(Symbol.GBPUSD)[0];

        Assert.True(signals.Loss);
        Assert.True(statistics.Loss);
    }

    [Fact]
    public void A_negative_profit_price_is_coloured_in_the_statistics_panel_only()
    {
        SignalBoard board = new();
        board.Record(Record(new DateTime(2026, 1, 2, 10, 0, 0), profitPrice: -3d));

        PanelRow signals = new SignalsPanelModel(board).RowsFor(Symbol.GBPUSD)[0];
        PanelRow statistics = new StatisticsPanelModel(board).RowsFor(Symbol.GBPUSD)[0];

        Assert.False(signals.Loss);
        Assert.True(statistics.Loss);
    }

    [Fact]
    public void The_glyph_follows_the_signals_panels_rule()
    {
        IReadOnlyList<PanelRow> rows = Rows(
            Record(new DateTime(2026, 1, 2, 10, 0, 0), arrow: -1),
            Record(new DateTime(2026, 1, 2, 11, 0, 0), arrow: 1));

        Assert.Equal(0, rows[1].Glyph);
        Assert.Equal(1, rows[0].Glyph);
    }

    [Fact]
    public void The_statistics_rows_come_out_newest_first_from_the_same_filtered_set()
    {
        SignalBoard board = new();
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 10, 0, 0)));
        board.Record(Record(Symbol.EURUSD, new DateTime(2026, 1, 2, 13, 0, 0)));
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 12, 0, 0)));
        board.Record(Record(Symbol.GBPUSD, new DateTime(2026, 1, 2, 11, 0, 0)));

        IReadOnlyList<PanelRow> rows = new StatisticsPanelModel(board).RowsFor(Symbol.GBPUSD);

        Assert.Equal(3, rows.Count);
        Assert.Contains("12:00:00", rows[0].Cells[3]);
        Assert.Contains("11:00:00", rows[1].Cells[3]);
        Assert.Contains("10:00:00", rows[2].Cells[3]);
    }
}
