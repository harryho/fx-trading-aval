using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// The signals panel's rows: one per signal of the bound session's
/// symbol, six cells, the glyph, and the loss colour under exact
/// equality with zero. The statistics panel's rule is a different one,
/// and the two are never merged.
/// </summary>
public sealed class SignalsPanelModel
{
    private readonly SignalBoard _board;

    public SignalsPanelModel(SignalBoard board)
    {
        _board = board;
    }

    public IReadOnlyList<PanelRow> RowsFor(Symbol symbol)
    {
        var rows = new List<PanelRow>();
        foreach (SignalRecord record in _board.For(symbol))
        {
            string stopGain = record.StopGainPrice > 0
                ? PanelText.Price(record.StopGainPrice)
                : "";
            var cells = new List<string>
            {
                record.Symbol.ToString(),
                PanelText.Price(record.ActPrice),
                PanelText.Signal(record.Arrow),
                PanelText.Time(record.ActTime),
                PanelText.Price(record.StopLossPrice),
                stopGain,
            };
            rows.Add(new PanelRow(cells, GlyphFor(record), record.ProfitPrice == 0));
        }

        return rows;
    }

    /// <summary>The panels' list runs 0 = down, 1 = up: down for -1.</summary>
    public static int GlyphFor(SignalRecord record) => record.Arrow == -1 ? 0 : 1;
}
