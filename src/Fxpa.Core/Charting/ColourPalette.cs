using System;
using System.Collections.Generic;

namespace Fxpa.Core.Charting;

/// <summary>One colour the picker offers: what it is called and its code.</summary>
public sealed record PaletteColour(string Name, string Code);

/// <summary>
/// The colours the picker offers, a row at a time. The two rows of light
/// colours are for the dark schemes, the row under them reads on every
/// scheme, the deep row is for the light schemes, and the last row runs
/// from white to black.
/// </summary>
public static class ColourPalette
{
    /// <summary>How many colours make a row.</summary>
    public const int Columns = 8;

    /// <summary>The row whose colours read on every scheme.</summary>
    public const int RowForEveryScheme = 2;

    public static IReadOnlyList<PaletteColour> Presets { get; } = new PaletteColour[]
    {
        new("Pale red", "#EF9A9A"), new("Pale orange", "#FFCC80"), new("Pale yellow", "#FFF59D"), new("Pale green", "#A5D6A7"),
        new("Pale teal", "#80DEEA"), new("Pale blue", "#90CAF9"), new("Pale purple", "#CE93D8"), new("Pale pink", "#F48FB1"),

        new("Bright red", "#FF5252"), new("Bright orange", "#FFA726"), new("Bright yellow", "#FFEB3B"), new("Bright green", "#66BB6A"),
        new("Bright teal", "#26C6DA"), new("Bright blue", "#42A5F5"), new("Bright purple", "#B388FF"), new("Bright pink", "#FF6FA5"),

        new("Red", "#EA4540"), new("Orange", "#C76916"), new("Gold", "#978011"), new("Green", "#11961C"),
        new("Teal", "#109191"), new("Blue", "#2981E7"), new("Purple", "#A260ED"), new("Pink", "#E93696"),

        new("Deep red", "#9C110D"), new("Brown", "#793E0A"), new("Olive", "#5B4D07"), new("Deep green", "#075B0E"),
        new("Deep teal", "#075757"), new("Deep blue", "#0C4D96"), new("Deep purple", "#6710CA"), new("Deep pink", "#960C56"),

        new("White", "#FFFFFF"), new("Pale grey", "#E0E0E0"), new("Light grey", "#BDBDBD"), new("Grey", "#9E9E9E"),
        new("Mid grey", "#838383"), new("Dark grey", "#616161"), new("Deep grey", "#424242"), new("Black", "#000000"),
    };

    /// <summary>
    /// Where the colour stands among the presets, or -1 for one the
    /// trader made up. Small letters and capitals are the same colour.
    /// </summary>
    public static int IndexOf(string? colour)
    {
        for (int i = 0; i < Presets.Count; i++)
        {
            if (string.Equals(Presets[i].Code, colour, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
