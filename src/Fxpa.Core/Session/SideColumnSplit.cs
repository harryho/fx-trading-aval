using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// How wide the column beside the chart is. The trader drags the
/// handle between the two to widen it, for a setting with a long name
/// or a watchlist with more to read, and it keeps that width through a
/// change of the window's size: a window too narrow for it shows it as
/// wide as there is room for, and the rest comes back when the window
/// grows. It is never narrower than the width its lists are laid out
/// for, and the chart is never left narrower than it stands in the
/// smallest window. Widths are in the window's own units.
/// </summary>
public sealed class SideColumnSplit
{
    /// <summary>The column's width before any drag, and its least.</summary>
    public const int OwnWidth = 250;

    /// <summary>The handle's width, the source's five.</summary>
    public const int HandleWidth = 5;

    /// <summary>The least width the column leaves the chart.</summary>
    public const int LeastChartWidth = 545;

    /// <summary>How far one press of an arrow key moves the handle.</summary>
    public const int KeyStep = 15;

    /// <summary>The column's sections from the top, by the names the settings file writes.</summary>
    public static IReadOnlyList<string> Sections { get; } = new[] { "Watchlist", "Indicators", "Properties" };

    /// <summary>The width the trader last asked for.</summary>
    public int Wished { get; private set; } = OwnWidth;

    /// <summary>The widest the column can be in a window so wide.</summary>
    public static int Most(double windowWidth)
        => Math.Max(OwnWidth, (int)Math.Floor(windowWidth) - HandleWidth - LeastChartWidth);

    /// <summary>The width shown: the trader's, as far as there is room.</summary>
    public int Shown(double windowWidth) => Math.Min(Wished, Most(windowWidth));

    /// <summary>
    /// A drag of the handle so many pixels to the right of where it was
    /// pressed, with the column so wide at the press. Returns the width
    /// now shown.
    /// </summary>
    public int DragTo(int widthAtPress, double pixelsRight, double windowWidth)
    {
        int asked = widthAtPress + (int)Math.Round(pixelsRight, MidpointRounding.AwayFromZero);
        Wished = Math.Clamp(asked, OwnWidth, Most(windowWidth));
        return Wished;
    }

    /// <summary>So many presses of an arrow key: to the right for a number above nought.</summary>
    public int Step(int presses, double windowWidth)
        => DragTo(Shown(windowWidth), presses * KeyStep, windowWidth);

    /// <summary>Takes the width the column had when the workspace was last closed.</summary>
    public void Wish(int width) => Wished = Math.Max(OwnWidth, width);

    /// <summary>The column's own width again, as before any drag.</summary>
    public void Reset() => Wished = OwnWidth;
}
