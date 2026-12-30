namespace Fxpa.Core.Charting;

/// <summary>
/// The colour an indicator's line is drawn in until the trader chooses
/// one. Its hue comes from the indicator's own identity, so no number of
/// indicators wraps round a list of colours, and each further line of
/// one indicator stands well round the wheel from the lines before it.
/// Every one is as light as every other: light enough to read on the
/// dark schemes and dark enough to read on the light ones. The render
/// layer reads this one; it holds no second derivation.
/// </summary>
public static class OverlayColours
{
    /// <summary>
    /// How light every default is. At this lightness a line stands at
    /// three to one or better against the background of every scheme.
    /// </summary>
    public const double Lightness = 0.222d;

    private const double Saturation = 0.80d;

    // The golden angle: no small number of steps of it lands near another.
    private const double TurnPerLine = 137.508d;

    public static string For(string overlayIdentity, int lineOfItsIndicator = 0)
    {
        ulong hash = 14695981039346656037ul;
        foreach (char c in overlayIdentity)
        {
            hash ^= c;
            hash *= 1099511628211ul;
        }

        double hue = (hash % 360ul) + (lineOfItsIndicator * TurnPerLine);
        return ColourCode.AtLuminance(hue, Saturation, Lightness);
    }
}
