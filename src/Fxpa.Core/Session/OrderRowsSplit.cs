using System;

namespace Fxpa.Core.Session;

/// <summary>
/// How many orders the tabs under the chart show whole. The trader
/// drags the handle over the tabs to show more, and the tabs keep that
/// many through a change of the window's size: a window too small for
/// them shows as many as it has room for, and they come back when it
/// grows. Three are always shown, and the chart is never left lower
/// than it stands in the restored window. Heights are in pixels.
/// </summary>
public sealed class OrderRowsSplit
{
    public const int LeastRows = 3;

    /// <summary>The least height the rows leave the chart.</summary>
    public const int LeastChartHeight = 403;

    /// <summary>The rows the trader last dragged to.</summary>
    public int Wished { get; private set; } = LeastRows;

    /// <summary>
    /// The most rows there is room for, from the height the chart has
    /// while the least are shown.
    /// </summary>
    public static int Most(double chartHeightAtLeastRows, double rowHeight)
        => LeastRows + Math.Max(0, (int)Math.Floor((chartHeightAtLeastRows - LeastChartHeight) / rowHeight));

    /// <summary>The rows shown: the trader's, as far as there is room.</summary>
    public int Shown(double chartHeightAtLeastRows, double rowHeight)
        => Math.Min(Wished, Most(chartHeightAtLeastRows, rowHeight));

    /// <summary>
    /// A drag of the handle so many pixels up from where it was pressed,
    /// with so many rows shown at the press: the rows move with the
    /// pointer a whole row at a time, and stop at three and at the most
    /// there is room for. Returns the rows now shown.
    /// </summary>
    public int DragTo(int rowsAtPress, double pixelsUp, double chartHeightAtLeastRows, double rowHeight)
    {
        int moved = (int)Math.Round(pixelsUp / rowHeight, MidpointRounding.AwayFromZero);
        Wished = Math.Clamp(rowsAtPress + moved, LeastRows, Most(chartHeightAtLeastRows, rowHeight));
        return Wished;
    }

    /// <summary>
    /// So many presses of an arrow key, each a row: more rows for a
    /// number above nought. Returns the rows now shown.
    /// </summary>
    public int Step(int rows, double chartHeightAtLeastRows, double rowHeight)
        => DragTo(Shown(chartHeightAtLeastRows, rowHeight), rows * rowHeight, chartHeightAtLeastRows, rowHeight);

    /// <summary>
    /// Takes the rows the trader had when the workspace was last closed.
    /// They are shown as far as the window has room, as dragged ones are.
    /// </summary>
    public void Wish(int rows) => Wished = Math.Max(LeastRows, rows);

    /// <summary>Shows the least rows again, as before any drag.</summary>
    public void Reset() => Wished = LeastRows;
}
