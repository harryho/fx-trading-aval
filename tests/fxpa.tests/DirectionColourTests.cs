using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The colours of a rise and a fall are the source's, and every part of
/// the app that shows a direction reads them from the one place.
/// </summary>
public class DirectionColourTests
{
    [Fact]
    public void A_rise_is_the_sources_red_and_a_fall_its_green_in_each_of_their_three_uses()
    {
        Assert.Equal(new DirectionColour(Line: "#FF0000", Solid: "#FF0000", Mark: "#E76368"), DirectionColours.Up);
        Assert.Equal(new DirectionColour(Line: "#32CD32", Solid: "#008000", Mark: "#73D940"), DirectionColours.Down);
    }
}
