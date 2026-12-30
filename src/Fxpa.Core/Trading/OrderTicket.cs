using System;
using System.Globalization;

namespace Fxpa.Core.Trading;

/// <summary>
/// What a trader types into an order ticket, read as figures. A comma is
/// taken for the decimal mark as a point is, so a figure reads the same
/// whatever the machine's own format. A level typed with a lone comma
/// before exactly three digits can be read two ways, a thousand apart,
/// and is read the way that lands nearer the price it is typed against.
/// A level left empty names none; a volume left empty is refused.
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
    /// Whether lots as they are typed are ones a new order would be
    /// placed with: a figure, and a volume the book takes. The reason
    /// where not.
    /// </summary>
    public static bool PlacesVolume(string? text, out string? refusal)
    {
        if (!TryVolume(text, out double volume, out refusal))
        {
            return false;
        }

        refusal = OrderBook.VolumeRefusalFor(volume);
        return refusal is null;
    }

    /// <summary>
    /// Reads a stop loss or a take profit; an empty one is none. The
    /// answer is whether it could be read, with the reason where not.
    /// </summary>
    public static bool TryLevel(string? text, string name, out double? level, out string? refusal)
        => TryLevel(text, name, null, out level, out refusal);

    /// <summary>
    /// Reads a level typed beside a price. "1,385" is 1385 beside a
    /// price of 1380 and 1.385 beside one of 1.5437: the two readings
    /// are a thousand apart, so the price always tells them apart.
    /// With no price to go by the comma is the decimal mark. Where a
    /// comma and a point are both typed, three digits apart, the first
    /// of them parts the thousands and the second is the decimal mark.
    /// </summary>
    public static bool TryLevel(string? text, string name, double? near, out double? level, out string? refusal)
    {
        level = null;
        refusal = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        string typed = text.Trim();
        if (!TryFigure(WithoutAThousandsMark(typed), out double figure))
        {
            refusal = "the " + name + " is not a number: " + typed;
            return false;
        }

        // The nearer of two readings a thousand apart, by how many
        // times the price each is.
        level = near is { } price && price > 0d && CommaAsThousands(typed) is { } thousands
                && figure * thousands < price * price
            ? thousands
            : figure;
        return true;
    }

    /// <summary>
    /// The figure without its first mark where two different marks are
    /// typed with exactly three digits between them: "1,385.50" and
    /// "1.385,50" are both 1385.50. Any other figure as it was typed.
    /// </summary>
    private static string WithoutAThousandsMark(string typed)
    {
        int comma = typed.IndexOf(',');
        int point = typed.IndexOf('.');
        if (comma < 0 || point < 0 || comma != typed.LastIndexOf(',') || point != typed.LastIndexOf('.'))
        {
            return typed;
        }

        int first = Math.Min(comma, point);
        return Math.Abs(comma - point) == 4 && HasOneToThreeDigitsBefore(typed, first) ? typed.Remove(first, 1) : typed;
    }

    /// <summary>
    /// The figure with its comma taken for a thousands mark, where it
    /// can be one: a lone comma and no point, one to three digits
    /// before it and exactly three after.
    /// </summary>
    private static double? CommaAsThousands(string typed)
    {
        int comma = typed.IndexOf(',');
        if (comma < 0 || comma != typed.LastIndexOf(',') || typed.Contains('.')
            || typed.Length - comma - 1 != 3 || !HasOneToThreeDigitsBefore(typed, comma))
        {
            return null;
        }

        return TryFigure(typed.Remove(comma, 1), out double thousands) ? thousands : null;
    }

    private static bool HasOneToThreeDigitsBefore(string typed, int mark)
    {
        int start = typed.Length > 0 && typed[0] is ('+' or '-') ? 1 : 0;
        if (mark - start is < 1 or > 3)
        {
            return false;
        }

        for (int i = start; i < mark; i++)
        {
            if (!char.IsAsciiDigit(typed[i]))
            {
                return false;
            }
        }

        return true;
    }

    // The parser reads "NaN" and "Infinity" as it reads digits, and
    // neither is a figure a ticket can hold.
    private static bool TryFigure(string text, out double figure)
        => double.TryParse(text.Trim().Replace(',', '.'), Figure, CultureInfo.InvariantCulture, out figure)
           && double.IsFinite(figure);
}
