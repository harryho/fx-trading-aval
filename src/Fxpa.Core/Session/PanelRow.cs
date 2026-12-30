using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// One row a panel shows: the cells' texts, the glyph's index in the
/// panels' image list, and whether the row is a loss. The panels' list
/// runs 0 = down, 1 = up; the watchlist's own list ran the other way
/// round, and the two orderings are never merged.
/// </summary>
public sealed class PanelRow
{
    public PanelRow(IReadOnlyList<string> cells, int glyph, bool loss)
    {
        Cells = cells;
        Glyph = glyph;
        Loss = loss;
    }

    public IReadOnlyList<string> Cells { get; }

    /// <summary>The glyph's index in the panels' list; negative for none.</summary>
    public int Glyph { get; }

    /// <summary>Whether the row is a loss under its own panel's rule.</summary>
    public bool Loss { get; }

    /// <summary>
    /// What the row is a row of, where a panel acts on its rows: an
    /// order's number. Negative where the row is only read.
    /// </summary>
    public int Key { get; init; } = -1;

    /// <summary>What the row says when pointed at, or nothing.</summary>
    public string Tip { get; init; } = string.Empty;

    /// <summary>
    /// The first cell a loss colours. A row that is a loss for good is
    /// coloured from its first cell; one whose result may yet turn is
    /// coloured from the result on.
    /// </summary>
    public int LossFrom { get; init; }

    /// <summary>
    /// Which cells carry the loss colour: all of them from the first a
    /// loss colours, the source setting the row item's own colour
    /// before its sub-item loop runs.
    /// </summary>
    public IReadOnlyList<bool> ColouredCells
    {
        get
        {
            var coloured = new List<bool>(Cells.Count);
            for (int i = 0; i < Cells.Count; i++)
            {
                coloured.Add(Loss && i >= LossFrom);
            }

            return coloured;
        }
    }
}
