namespace Fxpa.Core.Charting;

/// <summary>
/// One direction's colour in its three uses: a line on a dark plot, a
/// fill or a word on the light chrome and anything on a light plot, and
/// the source's arrow picture.
/// </summary>
public sealed record DirectionColour(string Line, string Solid, string Mark);

/// <summary>
/// The colours of a rise and of a fall, and so of a buy and of a sell
/// and of a gain and of a loss, for everything that shows one: the
/// candles, the watchlist's ticks, the ticket's two buttons, a result's
/// figure and the chart's order marks. A rise is green and a fall is
/// red, as on the platforms a trader comes from; the source draws them
/// the other way round. Exchanging the two families below exchanges
/// them everywhere.
/// </summary>
public static class DirectionColours
{
    // A word on the light chrome is read at 4.5 to 1 or better. The
    // source's red, FF0000, is 4 to 1 on white, so the chrome's is darker.
    private static readonly DirectionColour Red = new(Line: "#FF0000", Solid: "#C62828", Mark: "#E76368");
    private static readonly DirectionColour Green = new(Line: "#32CD32", Solid: "#008000", Mark: "#73D940");

    public static DirectionColour Up { get; } = Green;

    public static DirectionColour Down { get; } = Red;

    /// <summary>
    /// The shade a candle of a direction is drawn in on a plot of a
    /// background. The bright green is two to one on a light plot,
    /// where a hollow candle's outline is all there is to see of it, so
    /// a light plot takes the shade the chrome writes in.
    /// </summary>
    public static string OnPlot(DirectionColour direction, string plotBackground)
        => ColourCode.IsLight(plotBackground) ? direction.Solid : direction.Line;

    public static string MarkOnPlot(DirectionColour direction, string plotBackground)
        => ColourCode.IsLight(plotBackground) ? direction.Solid : direction.Mark;
}
