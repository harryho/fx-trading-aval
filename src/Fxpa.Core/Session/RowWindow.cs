using System;

namespace Fxpa.Core.Session;

/// <summary>
/// A list's window onto rows of one height. It shows whole rows only:
/// it is as high as so many rows, and it comes to rest with a row's
/// top at its own, so no row is cut above or below. Heights and
/// offsets are in the window's own units.
/// </summary>
public static class RowWindow
{
    // A row's height is a whole number of device pixels, and so not
    // always a whole number of the window's units: so many rows of it
    // can add up to a hair under their sum.
    private const double Hair = 0.001;

    /// <summary>
    /// The part of a height that whole rows fill. A height with no room
    /// for one row keeps what it has, and so does a list that has no
    /// row to measure yet.
    /// </summary>
    public static double Whole(double height, double rowHeight)
        => rowHeight <= 0 || double.IsInfinity(height) || height < rowHeight
            ? height
            : Math.Floor((height / rowHeight) + Hair) * rowHeight;

    /// <summary>
    /// Where a scroll comes to rest: the offset nearest the one asked
    /// for that puts a row's top at the window's top, and no further
    /// than the last such.
    /// </summary>
    public static double Rest(double offset, double rowHeight, double last)
        => Step(offset, rowHeight, 0, last);

    /// <summary>The offset so many rows on from the row nearest an offset: back for a number under nought.</summary>
    public static double Step(double offset, double rowHeight, int rows, double last)
        => rowHeight <= 0
            ? offset
            : Math.Clamp((Math.Round(offset / rowHeight) + rows) * rowHeight, 0, Math.Max(0, last));
}
