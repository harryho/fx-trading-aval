using System;

namespace Fxpa.Core.Charting;

/// <summary>
/// A colour as the app writes it, "#RRGGBB": how one a trader typed is
/// read, how light one is, and how well two are told apart.
/// </summary>
public static class ColourCode
{
    /// <summary>
    /// The colour a trader typed, as the app writes it, or nothing when
    /// it is not six hex digits. The hash may be left out and the
    /// letters may be small.
    /// </summary>
    public static string? Read(string? text)
    {
        if (text is null)
        {
            return null;
        }

        string digits = text.Trim();
        if (digits.StartsWith('#'))
        {
            digits = digits.Substring(1);
        }

        if (digits.Length != 6)
        {
            return null;
        }

        foreach (char c in digits)
        {
            bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!hex)
            {
                return null;
            }
        }

        return "#" + digits.ToUpperInvariant();
    }

    /// <summary>
    /// How light the colour is to the eye, from 0 for black to 1 for
    /// white: the relative luminance contrast is measured by.
    /// </summary>
    public static double Luminance(string colour)
    {
        string digits = colour.TrimStart('#');
        return Luminance(
            Convert.ToByte(digits.Substring(0, 2), 16),
            Convert.ToByte(digits.Substring(2, 2), 16),
            Convert.ToByte(digits.Substring(4, 2), 16));
    }

    /// <summary>
    /// Whether a background is a light one: dark ink reads better on it
    /// than light ink does.
    /// </summary>
    public static bool IsLight(string background) => Luminance(background) > 0.18d;

    /// <summary>
    /// How well two colours are told apart, from 1 for two as light as
    /// each other to 21 for black on white.
    /// </summary>
    public static double Contrast(string one, string other)
    {
        double a = Luminance(one);
        double b = Luminance(other);
        return (Math.Max(a, b) + 0.05d) / (Math.Min(a, b) + 0.05d);
    }

    /// <summary>
    /// The colour of a hue, in degrees round the colour wheel, that is
    /// as light to the eye as asked. A pure blue is far darker than a
    /// pure yellow, so the same lightness of paint would not do.
    /// </summary>
    public static string AtLuminance(double hue, double saturation, double luminance)
    {
        double low = 0d;
        double high = 1d;
        byte red = 0;
        byte green = 0;
        byte blue = 0;
        for (int step = 0; step < 24; step++)
        {
            double lightness = (low + high) / 2d;
            FromHsl(hue, saturation, lightness, out red, out green, out blue);
            if (Luminance(red, green, blue) < luminance)
            {
                low = lightness;
            }
            else
            {
                high = lightness;
            }
        }

        return "#" + red.ToString("X2") + green.ToString("X2") + blue.ToString("X2");
    }

    /// <summary>
    /// What a colour laid at an opacity out of 255 over another shows,
    /// each channel weighed as the painter weighs it.
    /// </summary>
    public static string Over(string colour, byte alpha, string backdrop)
    {
        string top = colour.TrimStart('#');
        string under = backdrop.TrimStart('#');
        string mixed = "#";
        for (int at = 0; at < 6; at += 2)
        {
            int a = Convert.ToByte(top.Substring(at, 2), 16);
            int b = Convert.ToByte(under.Substring(at, 2), 16);
            mixed += ((byte)Math.Round(((a * alpha) + (b * (255 - alpha))) / 255d)).ToString("X2");
        }

        return mixed;
    }

    private static double Luminance(byte red, byte green, byte blue)
        => (0.2126d * Linear(red)) + (0.7152d * Linear(green)) + (0.0722d * Linear(blue));

    private static double Linear(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.03928d ? value / 12.92d : Math.Pow((value + 0.055d) / 1.055d, 2.4d);
    }

    private static void FromHsl(double hue, double saturation, double lightness,
        out byte red, out byte green, out byte blue)
    {
        double chroma = (1d - Math.Abs((2d * lightness) - 1d)) * saturation;
        double sector = (((hue % 360d) + 360d) % 360d) / 60d;
        double second = chroma * (1d - Math.Abs((sector % 2d) - 1d));
        double floor = lightness - (chroma / 2d);

        (double r, double g, double b) = (int)sector switch
        {
            0 => (chroma, second, 0d),
            1 => (second, chroma, 0d),
            2 => (0d, chroma, second),
            3 => (0d, second, chroma),
            4 => (second, 0d, chroma),
            _ => (chroma, 0d, second),
        };

        red = (byte)Math.Round((r + floor) * 255d);
        green = (byte)Math.Round((g + floor) * 255d);
        blue = (byte)Math.Round((b + floor) * 255d);
    }
}
