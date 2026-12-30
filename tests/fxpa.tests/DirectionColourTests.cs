using System;
using System.Globalization;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// A rise is green and a fall is red, the source's two families on the
/// other's direction, and every part of the app that shows a direction
/// reads them from the one place.
/// </summary>
public class DirectionColourTests
{
    [Fact]
    public void A_rise_is_green_and_a_fall_is_red_in_each_of_their_three_uses()
    {
        Assert.Equal(new DirectionColour(Line: "#32CD32", Solid: "#008000", Mark: "#73D940"), DirectionColours.Up);
        Assert.Equal(new DirectionColour(Line: "#FF0000", Solid: "#C62828", Mark: "#E76368"), DirectionColours.Down);
    }

    [Theory]
    [InlineData("#FFFFFF")]
    [InlineData("#F1F1F1")]
    public void A_word_in_either_colour_is_read_on_the_chromes_white_and_on_its_grey(string background)
    {
        Assert.True(Contrast(DirectionColours.Up.Solid, background) >= 4.5, "a rise's word is too faint on " + background);
        Assert.True(Contrast(DirectionColours.Down.Solid, background) >= 4.5, "a fall's word is too faint on " + background);

        // The source's red and the chart's two marks are not: each is
        // for the dark plot.
        Assert.True(Contrast("#FF0000", "#FFFFFF") < 4.5);
        Assert.True(Contrast(DirectionColours.Up.Mark, "#FFFFFF") < 4.5);
    }

    private static double Contrast(string one, string other)
    {
        double a = Luminance(one);
        double b = Luminance(other);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int at)
        {
            double value = int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }
}
