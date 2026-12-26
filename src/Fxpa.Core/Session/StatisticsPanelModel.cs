using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// The statistics panel's rows: the same signals with their outcome -
/// seven cells when there is a profit, the last three empty when there
/// is not, and the loss colour under not-positive, a different rule from
/// the signals panel's exact zero.
/// </summary>
public sealed class StatisticsPanelModel
{
    private readonly SignalBoard _board;

    public StatisticsPanelModel(SignalBoard board)
    {
        _board = board;
    }

    public IReadOnlyList<PanelRow> RowsFor(Symbol symbol)
    {
        var rows = new List<PanelRow>();
        foreach (SignalRecord record in _board.For(symbol))
        {
            List<string> cells = record.ProfitPrice > 0
                ? new List<string>
                {
                    record.Symbol.ToString(),
                    PanelText.Price(record.ActPrice),
                    PanelText.Signal(record.Arrow),
                    PanelText.Time(record.ActTime),
                    PanelText.Time(record.ProfitTime),
                    PanelText.Price(record.ProfitPrice),
                    PanelText.Points(record.Profit),
                }
                : new List<string>
                {
                    record.Symbol.ToString(),
                    PanelText.Price(record.ActPrice),
                    PanelText.Signal(record.Arrow),
                    PanelText.Time(record.ActTime),
                    "",
                    "",
                    "",
                };
            rows.Add(new PanelRow(cells, SignalsPanelModel.GlyphFor(record), record.ProfitPrice <= 0));
        }

        return rows;
    }
}
