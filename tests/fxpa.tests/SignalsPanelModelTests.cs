using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The signals panel's rules: six cells, the glyph, the newest-first
/// order and the exact-zero loss rule over every cell - and never the
/// negative profit price, which is the statistics panel's catch alone.
/// </summary>
public class SignalsPanelModelTests
{
    private static SignalRecord Record(
        DateTime actTime,
        int arrow = 1,
        double stopGainPrice = 0.9876d,
        double profitPrice = 0d)
    {
        return new SignalRecord(
            Symbol.GBPUSD,
            1.2345,
            actTime,
            arrow,
            1.2,
            stopGainPrice,
            actTime.AddMinutes(30),
            profitPrice,
            profitPrice > 0 ? 25 : 0);
    }

    private static IReadOnlyList<PanelRow> Rows(params SignalRecord[] records)
    {
        SignalBoard board = new();
        foreach (SignalRecord record in records)
        {
            board.Record(record);
        }

        return new SignalsPanelModel(board).RowsFor(Symbol.GBPUSD);
    }

    [Fact]
    public void The_signals_row_carries_the_six_cells_in_the_sources_order()
    {
        IReadOnlyList<PanelRow> rows = Rows(Record(new DateTime(2026, 1, 2, 10, 0, 0)));

        Assert.Equal(6, rows[0].Cells.Count);
        Assert.Equal(
            new List<string>
            {
                "GBPUSD",
                "1.2345",
                "Up",
                "01/02/2026 10:00:00",
                "1.2",
                "0.9876",
            },
            rows[0].Cells);
    }

    [Fact]
    public void The_stop_gain_cell_is_empty_when_the_stop_gain_price_is_not_positive()
    {
        IReadOnlyList<PanelRow> rows = Rows(Record(
            new DateTime(2026, 1, 2, 10, 0, 0),
            stopGainPrice: -1d));

        Assert.Equal("", rows[0].Cells[5]);
    }

    [Fact]
    public void The_rows_sort_newest_first()
    {
        IReadOnlyList<PanelRow> rows = Rows(
            Record(new DateTime(2026, 1, 2, 10, 0, 0)),
            Record(new DateTime(2026, 1, 2, 11, 0, 0)),
            Record(new DateTime(2026, 1, 2, 12, 0, 0)));

        Assert.Contains("12:00:00", rows[0].Cells[3]);
        Assert.Contains("11:00:00", rows[1].Cells[3]);
        Assert.Contains("10:00:00", rows[2].Cells[3]);
    }

    [Fact]
    public void The_glyph_is_down_for_arrow_minus_one_and_up_otherwise()
    {
        IReadOnlyList<PanelRow> rows = Rows(
            Record(new DateTime(2026, 1, 2, 10, 0, 0), arrow: -1),
            Record(new DateTime(2026, 1, 2, 11, 0, 0), arrow: 1),
            Record(new DateTime(2026, 1, 2, 12, 0, 0), arrow: 0));

        Assert.Equal(0, rows[2].Glyph);
        Assert.Equal(1, rows[1].Glyph);
        Assert.Equal(1, rows[0].Glyph);
        Assert.Equal("Dn", rows[2].Cells[2]);
        Assert.Equal("", rows[0].Cells[2]);
    }

    [Fact]
    public void The_loss_colour_covers_every_cell_exactly_when_profit_price_is_zero()
    {
        IReadOnlyList<PanelRow> rows = Rows(
            Record(new DateTime(2026, 1, 2, 10, 0, 0), profitPrice: 0d),
            Record(new DateTime(2026, 1, 2, 11, 0, 0), profitPrice: 5d));

        // Newest first: the profitable 11:00 row leads.
        Assert.False(rows[0].Loss);
        Assert.True(rows[1].Loss);
        Assert.Equal(
            new List<bool> { false, false, false, false, false, false },
            rows[0].ColouredCells);
        Assert.Equal(
            new List<bool> { true, true, true, true, true, true },
            rows[1].ColouredCells);
    }

    [Fact]
    public void A_negative_profit_price_is_not_coloured_in_the_signals_panel()
    {
        IReadOnlyList<PanelRow> rows = Rows(Record(
            new DateTime(2026, 1, 2, 10, 0, 0),
            profitPrice: -3d));

        Assert.False(rows[0].Loss);
        Assert.Equal(
            new List<bool> { false, false, false, false, false, false },
            rows[0].ColouredCells);
    }
}
