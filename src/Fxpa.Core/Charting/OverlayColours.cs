namespace Fxpa.Core.Charting;

/// <summary>
/// The colour an overlay series is drawn in. It is derived from the
/// series' own identity, so no number of result sets can collide two of
/// them the way an index-derived palette wraps. The render layer reads
/// this one; it holds no second derivation.
/// </summary>
public static class OverlayColours
{
    public static string For(string overlayIdentity)
    {
        ulong hash = 14695981039346656037ul;
        foreach (char c in overlayIdentity)
        {
            hash ^= c;
            hash *= 1099511628211ul;
        }

        byte red = (byte)(32 + (hash & 0x7F));
        byte green = (byte)(32 + ((hash >> 7) & 0x7F));
        byte blue = (byte)(32 + ((hash >> 14) & 0x7F));
        return "#" + red.ToString("X2") + green.ToString("X2") + blue.ToString("X2");
    }
}
