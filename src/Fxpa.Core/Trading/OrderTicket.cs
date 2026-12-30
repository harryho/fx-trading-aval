using System.Globalization;

namespace Fxpa.Core.Trading;

/// <summary>
/// What a trader types into an order ticket, read as figures. A comma is
/// taken for the decimal mark as a point is, so a figure reads the same
/// whatever the machine's own format. A level left empty names none; a
/// volume left empty is refused.
/// </summary>
public static class OrderTicket
{
    /// <summary>The volume a ticket starts with, in lots.</summary>
    public const string DefaultVolume = "0.10";

    private const NumberStyles Figure =
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign
        | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;

    /// <summary>Reads a volume in lots; the answer is whether it is a figure, with the reason where not.</summary>
    public static bool TryVolume(string? text, out double volume, out string? refusal)
    {
        refusal = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            volume = 0d;
            refusal = "enter a volume in lots, from 0.01 to 100";
            return false;
        }

        if (!TryFigure(text, out volume))
        {
            refusal = "the volume is not a number: " + text.Trim();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Reads a stop loss or a take profit; an empty one is none. The
    /// answer is whether it could be read, with the reason where not.
    /// </summary>
    public static bool TryLevel(string? text, string name, out double? level, out string? refusal)
    {
        level = null;
        refusal = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!TryFigure(text, out double figure))
        {
            refusal = "the " + name + " is not a number: " + text.Trim();
            return false;
        }

        level = figure;
        return true;
    }

    // The parser reads "NaN" and "Infinity" as it reads digits, and
    // neither is a figure a ticket can hold.
    private static bool TryFigure(string text, out double figure)
        => double.TryParse(text.Trim().Replace(',', '.'), Figure, CultureInfo.InvariantCulture, out figure)
           && double.IsFinite(figure);
}
