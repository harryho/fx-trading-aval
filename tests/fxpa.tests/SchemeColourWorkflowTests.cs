using System.Linq;
using Avalonia;
using Fxpa.App;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The plot's colours as a trader meets them: a scheme chosen from the
/// menu, an order placed, a level drawn and two indicators of one kind
/// added, all by clicks on the shown window, and the frame's own pixels
/// read back.
/// </summary>
public class SchemeColourWorkflowTests
{
    [Theory]
    [InlineData("Light")]
    [InlineData("Trade white")]
    public void On_a_light_scheme_the_candles_the_marks_and_a_new_level_are_drawn_dark(string scheme)
    {
        WindowStage.Run("light-" + scheme.Replace(" ", "-").ToLowerInvariant(), stage =>
        {
            WorkspaceControl workspace = stage.Workspace;

            // The scheme the app opens with is a dark one: bright candles.
            Assert.True(stage.Pixels(stage.Plot, DirectionColours.Up.Line) > 50);
            Assert.Equal(0, stage.Pixels(stage.Plot, DirectionColours.Up.Solid));

            stage.ChooseFromMenu("View", "Scheme", scheme);
            Assert.True(ColourCode.IsLight(stage.Session.View.Appearance.Palette.BackgroundFill));
            Assert.Equal(0, stage.Pixels(stage.Plot, DirectionColours.Up.Line));
            Assert.Equal(0, stage.Pixels(stage.Plot, DirectionColours.Down.Line));
            Assert.True(stage.Pixels(stage.Plot, DirectionColours.Up.Solid) > 50, "no rising candle is drawn dark");
            Assert.True(stage.Pixels(stage.Plot, DirectionColours.Down.Solid) > 50, "no falling candle is drawn dark");
            stage.Shot("candles");

            // A sell's mark, in the fall's dark shade and not the arrow picture's pink.
            stage.Click(workspace.ReplayPlayButton);
            int fallBefore = stage.Pixels(stage.Plot, DirectionColours.Down.Solid);
            stage.Click(workspace.SellButton);
            Assert.Single(stage.Marks);
            Assert.True(stage.Pixels(stage.Plot, DirectionColours.Down.Solid) > fallBefore + 40, "the sell's mark is not drawn dark");
            Assert.Equal(0, stage.Pixels(stage.Plot, DirectionColours.Down.Mark));

            // A level drawn now is the deep salmon, across the plot.
            stage.Click(workspace.ToolButton(DrawingKind.HorizontalLine));
            stage.Click(stage.InPlot(0.5, 0.2));
            DrawingPlacement level = Assert.Single(stage.Session.Drawings.Placements());
            Assert.Equal(DrawingSet.DefaultColourOnLight, level.Colour);
            Assert.True(
                stage.Pixels(stage.Plot, DrawingSet.DefaultColourOnLight) >= stage.Plot.Width - 40,
                "the level is not drawn across the plot in its colour");
            Assert.Equal(0, stage.Pixels(stage.Plot, DrawingSet.DefaultColour));
            stage.Shot("order-and-level");

            // Back on a dark scheme the candles are bright again, and the
            // level keeps the colour it was made with.
            stage.ChooseFromMenu("View", "Scheme", "Dark natural");
            Assert.True(stage.Pixels(stage.Plot, DirectionColours.Up.Line) > 50);
            Assert.Equal(DrawingSet.DefaultColourOnLight, stage.Session.Drawings.Placements()[0].Colour);
            Assert.True(stage.Pixels(stage.Plot, DrawingSet.DefaultColourOnLight) >= stage.Plot.Width - 40);
            stage.Shot("dark-again");
        });
    }

    [Fact]
    public void Two_indicators_of_one_kind_are_told_apart_by_their_colours()
    {
        WindowStage.Run("two-of-a-kind", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            stage.Settle();

            SessionIndicator first = stage.Session.Indicators[0];
            SessionIndicator second = stage.Session.Indicators[1];
            string one = first.Outputs[0].Colour;
            string other = second.Outputs[0].Colour;
            Assert.NotEqual(one, other);

            // Each pane draws its own line in its own colour, and none of the other's.
            Rect upper = stage.PanePlot(1);
            Rect lower = stage.PanePlot(2);
            Assert.True(stage.Pixels(upper, one) > 100);
            Assert.Equal(0, stage.Pixels(upper, other));
            Assert.True(stage.Pixels(lower, other) > 100);
            Assert.Equal(0, stage.Pixels(lower, one));

            // The side column's two rows are told apart the same way.
            Assert.Equal(2, stage.Workspace.Editor.IndicatorNames.Count);
            stage.Shot("two-rsi");
        }, 1280, 900);
    }
}
