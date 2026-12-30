using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// What is drawn on the plot reads on every scheme's plot, the light
/// ones too: a candle, an order's mark, a new drawing and the first
/// colours of two indicators of one kind.
/// </summary>
public class SchemeColourTests
{
    public static IEnumerable<object[]> Schemes()
        => Enum.GetValues<AppearanceScheme>().Select(scheme => new object[] { scheme });

    private static string Plot(AppearanceScheme scheme) => AppearanceSchemes.AppearanceFor(scheme).Palette.BackgroundFill;

    private static readonly AppearanceScheme[] LightSchemes =
    {
        AppearanceScheme.TradeWhite, AppearanceScheme.Light, AppearanceScheme.LightNatural, AppearanceScheme.LightNaturalFlat,
    };

    [Fact]
    public void Four_schemes_have_a_light_plot_and_the_rest_a_dark_one()
    {
        Assert.Equal(
            LightSchemes,
            Enum.GetValues<AppearanceScheme>().Where(scheme => ColourCode.IsLight(Plot(scheme))));

        // Dark ink reads better than light on a light ground: the
        // turning point is where black and white read equally.
        Assert.False(ColourCode.IsLight("#757575"));
        Assert.True(ColourCode.IsLight("#777777"));
    }

    [Theory]
    [MemberData(nameof(Schemes))]
    public void A_candle_and_an_orders_mark_read_at_three_to_one_or_better_on_every_plot(AppearanceScheme scheme)
    {
        string plot = Plot(scheme);
        bool light = ColourCode.IsLight(plot);

        foreach (DirectionColour direction in new[] { DirectionColours.Up, DirectionColours.Down })
        {
            string candle = DirectionColours.OnPlot(direction, plot);
            string mark = DirectionColours.MarkOnPlot(direction, plot);

            // A dark plot keeps the bright shades; a light one takes
            // the shade the chrome writes in.
            Assert.Equal(light ? direction.Solid : direction.Line, candle);
            Assert.Equal(light ? direction.Solid : direction.Mark, mark);
            Assert.True(ColourCode.Contrast(candle, plot) >= 3d, $"a candle is {ColourCode.Contrast(candle, plot):0.00} to 1 on {scheme}");
            Assert.True(ColourCode.Contrast(mark, plot) >= 3d, $"a mark is {ColourCode.Contrast(mark, plot):0.00} to 1 on {scheme}");
        }

        Assert.Equal(DirectionColours.MarkOnPlot(DirectionColours.Up, plot), OrderMarkGeometry.ColourOn(up: true, plot));
        Assert.Equal(DirectionColours.MarkOnPlot(DirectionColours.Down, plot), OrderMarkGeometry.ColourOn(up: false, plot));
    }

    [Fact]
    public void The_bright_shades_are_too_faint_for_a_light_plot()
    {
        foreach (AppearanceScheme scheme in LightSchemes)
        {
            Assert.True(ColourCode.Contrast(DirectionColours.Up.Line, Plot(scheme)) < 2.1d);
            Assert.True(ColourCode.Contrast(DirectionColours.Up.Mark, Plot(scheme)) < 2d);
        }
    }

    private static List<Bar> Bars(bool rising)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>();
        for (int i = 0; i < 40; i++)
        {
            double open = 1.1000d + (i % 7) * 0.0010d;
            double close = rising ? open + 0.0006d : open - 0.0006d;
            bars.Add(new Bar(start.AddMinutes(i), open, Math.Max(open, close) + 0.0003d, Math.Min(open, close) - 0.0003d, close, 0d));
        }

        return bars;
    }

    [Theory]
    [MemberData(nameof(Schemes))]
    public void The_painter_draws_a_candle_in_the_shade_its_plot_calls_for(AppearanceScheme scheme)
    {
        SchemeAppearance appearance = AppearanceSchemes.AppearanceFor(scheme);
        string plot = appearance.Palette.BackgroundFill;
        foreach (bool rising in new[] { true, false })
        {
            using SKBitmap image = HeadlessChartRenderer.Render(
                Bars(rising),
                new RenderOptions(FirstBar: 0, BarCount: 40) { Palette = appearance.Palette });
            HashSet<string> painted = image.Pixels.Select(DrawingFixture.Hex).ToHashSet();

            DirectionColour own = rising ? DirectionColours.Up : DirectionColours.Down;
            DirectionColour other = rising ? DirectionColours.Down : DirectionColours.Up;
            Assert.Contains(DirectionColours.OnPlot(own, plot), painted);
            Assert.DoesNotContain(DirectionColours.OnPlot(other, plot), painted);

            // Never the shade of the other kind of plot.
            Assert.DoesNotContain(ColourCode.IsLight(plot) ? own.Line : own.Solid, painted);
        }
    }

    [Theory]
    [MemberData(nameof(Schemes))]
    public void The_painter_draws_an_orders_mark_in_the_shade_its_plot_calls_for(AppearanceScheme scheme)
    {
        SchemeAppearance appearance = AppearanceSchemes.AppearanceFor(scheme);
        string plot = appearance.Palette.BackgroundFill;
        var marks = new[] { new OrderMark(20, Up: true, Opening: true), new OrderMark(30, Up: false, Opening: true) };

        using SKBitmap image = HeadlessChartRenderer.Render(
            Bars(rising: true),
            new RenderOptions(FirstBar: 0, BarCount: 40) { Palette = appearance.Palette, OrderMarks = marks });

        // A rising candle and a buy's mark are one colour on a light
        // plot, so the sell's mark is the one counted there.
        string sell = OrderMarkGeometry.ColourOn(up: false, plot);
        Assert.True(DrawingFixture.Count(image, sell, 0, 0, 1024, 640) > 40, "the sell's mark is not in its colour");
        if (!ColourCode.IsLight(plot))
        {
            Assert.True(DrawingFixture.Count(image, OrderMarkGeometry.UpColour, 0, 0, 1024, 640) > 40);
        }
        else
        {
            Assert.Equal(0, DrawingFixture.Count(image, OrderMarkGeometry.UpColour, 0, 0, 1024, 640));
            Assert.Equal(0, DrawingFixture.Count(image, OrderMarkGeometry.DownColour, 0, 0, 1024, 640));
        }
    }

    [Theory]
    [MemberData(nameof(Schemes))]
    public void A_new_drawing_starts_in_a_colour_that_reads_on_the_plot_it_is_drawn_on(AppearanceScheme scheme)
    {
        string plot = Plot(scheme);
        string first = DrawingSet.FirstColourOn(plot);

        // The source's salmon wherever it reads, and its own hue made
        // deeper on a light plot.
        Assert.Equal(ColourCode.IsLight(plot) ? "#DC572B" : "#E9967A", first);
        Assert.True(ColourCode.Contrast(first, plot) >= 3d, $"a new drawing is {ColourCode.Contrast(first, plot):0.00} to 1 on {scheme}");

        // The deep one reads on every plot, so a drawing made on a
        // light scheme is not lost when the scheme is changed.
        Assert.True(ColourCode.Contrast(DrawingSet.DefaultColourOnLight, plot) >= 3d);
        Assert.Equal(OverlayColours.Lightness, ColourCode.Luminance(DrawingSet.DefaultColourOnLight), 2);
    }

    [Fact]
    public void A_drawing_takes_the_colour_of_the_scheme_it_was_made_on_and_keeps_it()
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        PixelRect plot = session.View.PlotArea;
        Pt At(float across, float down) => new(plot.X + plot.Width * across, plot.Y + plot.Height * down);

        DrawingFixture.Build(session, DrawingKind.HorizontalLine, At(0.4f, 0.2f));
        session.View.SetAppearanceScheme(AppearanceScheme.Light);
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, At(0.4f, 0.4f));
        session.View.SetAppearanceScheme(AppearanceScheme.Trade);
        DrawingFixture.Build(session, DrawingKind.HorizontalLine, At(0.4f, 0.6f));

        Assert.Equal(
            new[] { DrawingSet.DefaultColour, DrawingSet.DefaultColourOnLight, DrawingSet.DefaultColour },
            session.Drawings.Placements().Select(placement => placement.Colour));

        // A later scheme recolours none of them.
        session.View.SetAppearanceScheme(AppearanceScheme.TradeWhite);
        Assert.Equal(DrawingSet.DefaultColour, session.Drawings.Placements()[0].Colour);
        Assert.Equal(DrawingSet.DefaultColourOnLight, session.Drawings.Placements()[1].Colour);
    }

    private static AnalysisSession Loaded()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        return session;
    }

    private static SessionIndicator Add(AnalysisSession session, string type)
        => session.AddIndicator(IndicatorPicker.Create(type));

    [Fact]
    public void A_second_indicator_of_a_kind_takes_first_colours_of_its_own()
    {
        AnalysisSession session = Loaded();
        SessionIndicator first = Add(session, "Rsi");
        SessionIndicator second = Add(session, "Rsi");
        SessionIndicator third = Add(session, "Rsi");

        // The first is as it always was: the kind's own hue.
        Assert.Equal(OverlayColours.For(first.Name), first.Outputs[0].Colour);
        Assert.Equal(new[] { 0, 1, 2 }, new[] { first.Place, second.Place, third.Place });

        string[] colours = { first.Outputs[0].Colour, second.Outputs[0].Colour, third.Outputs[0].Colour };
        Assert.Equal(3, colours.Distinct().Count());
        Assert.Equal(OverlayColours.For(first.Name, 1), colours[1]);
        Assert.Equal(OverlayColours.For(first.Name, 2), colours[2]);

        // Each reads on every scheme's plot, as the first does.
        foreach (AppearanceScheme scheme in Enum.GetValues<AppearanceScheme>())
        {
            Assert.All(colours, colour => Assert.True(ColourCode.Contrast(colour, Plot(scheme)) >= 3d));
        }
    }

    [Fact]
    public void A_place_given_up_is_taken_again_and_one_in_use_never_is()
    {
        AnalysisSession session = Loaded();
        SessionIndicator first = Add(session, "Rsi");
        SessionIndicator second = Add(session, "Rsi");
        string firstColour = first.Outputs[0].Colour;

        session.RemoveIndicator(first);
        SessionIndicator again = Add(session, "Rsi");

        Assert.Equal(0, again.Place);
        Assert.Equal(firstColour, again.Outputs[0].Colour);
        Assert.NotEqual(second.Outputs[0].Colour, again.Outputs[0].Colour);

        // Another kind counts its own.
        Assert.Equal(0, Add(session, "Cci").Place);
    }

    [Fact]
    public void Two_indicators_of_three_lines_share_no_colour()
    {
        AnalysisSession session = Loaded();
        SessionIndicator first = Add(session, "MacdExt");
        SessionIndicator second = Add(session, "MacdExt");

        Assert.Equal(3, first.Outputs.Count);
        var colours = first.Outputs.Concat(second.Outputs).Select(output => output.Colour).ToList();
        Assert.Equal(6, colours.Distinct().Count());
        Assert.Equal(
            Enumerable.Range(0, 6).Select(line => OverlayColours.For(first.Name, line)),
            colours);
    }
}
