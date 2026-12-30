namespace Fxpa.Core.Charting;

/// <summary>
/// One direction's colour in its three uses: a line on the chart's dark
/// plot, a fill or a word on the light chrome, and the source's arrow
/// picture.
/// </summary>
public sealed record DirectionColour(string Line, string Solid, string Mark);

/// <summary>
/// The colours of a rise and of a fall, and so of a buy and of a sell,
/// for everything that shows one: the candles, the watchlist's ticks,
/// the ticket's two buttons and the chart's order marks. The source
/// draws a rise in red and a fall in green. Exchanging the two families
/// below exchanges them everywhere.
/// </summary>
public static class DirectionColours
{
    private static readonly DirectionColour Red = new(Line: "#FF0000", Solid: "#FF0000", Mark: "#E76368");
    private static readonly DirectionColour Green = new(Line: "#32CD32", Solid: "#008000", Mark: "#73D940");

    public static DirectionColour Up { get; } = Red;

    public static DirectionColour Down { get; } = Green;
}
