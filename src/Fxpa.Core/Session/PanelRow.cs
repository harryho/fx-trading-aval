using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>How a result reads under its sign: as a gain, as a loss, or as neither.</summary>
public enum FigureTone
{
    Plain,
    Gain,
    Loss,
}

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

    /// <summary>
    /// Whether the row is a loss under the rule of the source's list it
    /// is a row of. The order tables have no such rows: they tone their
    /// figures.
    /// </summary>
    public bool Loss { get; }

    /// <summary>
    /// What the row is a row of, where a panel acts on its rows: an
    /// order's number. Negative where the row is only read.
    /// </summary>
    public int Key { get; init; } = -1;

    /// <summary>What the row says when pointed at, or nothing.</summary>
    public string Tip { get; init; } = string.Empty;

    /// <summary>
    /// The tone of each cell that holds a result, by the cell's place
    /// in the row. A cell past the list's end is plain.
    /// </summary>
    public IReadOnlyList<FigureTone> Tones { get; init; } = Array.Empty<FigureTone>();
}
