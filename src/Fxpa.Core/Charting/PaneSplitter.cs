namespace Fxpa.Core.Charting;

/// <summary>
/// The bar above an indicator's pane: it sets the pane apart from the one
/// over it, and a drag on it moves the boundary between the two. The
/// source docks a bar of this height above each pane it adds.
/// </summary>
public static class PaneSplitters
{
    public const int Height = 4;

    /// <summary>How far above and below the bar a press still takes it.</summary>
    public const int Slop = 2;

    /// <summary>The least height a drag leaves an indicator's pane.</summary>
    public const int LeastPane = 40;

    /// <summary>The least height a drag leaves the price pane.</summary>
    public const int LeastPricePane = 80;

    // The window's own grey and not a scheme's colour: the bar belongs to
    // the frame round the panes, and has to show on every scheme.
    public const string Fill = "#F0F0F0";

    public const string Edge = "#9A9A9A";

    /// <summary>
    /// The key of the pane whose bar the pixel is on, or none.
    /// </summary>
    public static string? At(ChartSurface? surface, Pt pixel)
    {
        if (surface is null)
        {
            return null;
        }

        foreach (PaneSurface pane in surface.Panes)
        {
            if (pane.Splitter is { } bar && pane.Key is { } key
                && pixel.X >= bar.X && pixel.X < bar.Right
                && pixel.Y >= bar.Y - Slop && pixel.Y < bar.Bottom + Slop)
            {
                return key;
            }
        }

        return null;
    }
}
