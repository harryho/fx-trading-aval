using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The colours a trader chooses from and the ones a line is given before
/// they choose: how a typed code is read, what the picker offers and on
/// which schemes each row of it reads, and that no default line is hard
/// to see on any scheme.
/// </summary>
public class ColourTests
{
    /// <summary>The least contrast a line needs to be read against what is behind it.</summary>
    private const double Readable = 3.0;

    private static IEnumerable<AppearanceScheme> Schemes => Enum.GetValues<AppearanceScheme>();

    private static string Plot(AppearanceScheme scheme) => AppearanceSchemes.AppearanceFor(scheme).Palette.BackgroundFill;

    private static bool IsDark(AppearanceScheme scheme) => ColourCode.Luminance(Plot(scheme)) < 0.2;

    private static AnalysisSession Session()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.MinuteBars(120));
        return session;
    }

    /// <summary>Where a colour stands round the colour wheel, in degrees.</summary>
    private static double Hue(string colour)
    {
        double r = Convert.ToByte(colour.Substring(1, 2), 16) / 255d;
        double g = Convert.ToByte(colour.Substring(3, 2), 16) / 255d;
        double b = Convert.ToByte(colour.Substring(5, 2), 16) / 255d;
        double max = Math.Max(r, Math.Max(g, b));
        double span = max - Math.Min(r, Math.Min(g, b));
        Assert.True(span > 0, $"{colour} is a grey: it has no hue");
        double sixth = max == r ? ((g - b) / span) % 6 : max == g ? ((b - r) / span) + 2 : ((r - g) / span) + 4;
        return ((sixth * 60) + 360) % 360;
    }

    private static double Apart(string one, string other)
    {
        double turn = Math.Abs(Hue(one) - Hue(other));
        return Math.Min(turn, 360 - turn);
    }

    [Theory]
    [InlineData("#2981E7", "#2981E7")]
    [InlineData("2981E7", "#2981E7")]
    [InlineData("#2981e7", "#2981E7")]
    [InlineData("  ff00fe ", "#FF00FE")]
    [InlineData("#000000", "#000000")]
    public void A_typed_colour_is_read_with_or_without_its_hash_and_in_either_case(string typed, string read)
    {
        Assert.Equal(read, ColourCode.Read(typed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#2981E")]
    [InlineData("#2981E70")]
    [InlineData("2981E7#")]
    [InlineData("#2981G7")]
    [InlineData("##2981E")]
    [InlineData("red")]
    [InlineData("#29 1E7")]
    public void What_is_not_six_hex_digits_is_not_a_colour(string? typed)
    {
        Assert.Null(ColourCode.Read(typed));
    }

    [Fact]
    public void Contrast_runs_from_one_for_a_colour_on_itself_to_twenty_one_for_black_on_white()
    {
        Assert.Equal(0d, ColourCode.Luminance("#000000"), 6);
        Assert.Equal(1d, ColourCode.Luminance("#FFFFFF"), 6);
        Assert.Equal(0.2126d, ColourCode.Luminance("#FF0000"), 4);
        Assert.Equal(0.7152d, ColourCode.Luminance("#00FF00"), 4);
        Assert.Equal(0.0722d, ColourCode.Luminance("#0000FF"), 4);

        Assert.Equal(21d, ColourCode.Contrast("#000000", "#FFFFFF"), 6);
        Assert.Equal(21d, ColourCode.Contrast("#FFFFFF", "#000000"), 6);
        Assert.Equal(1d, ColourCode.Contrast("#2981E7", "#2981E7"), 6);

        // A mid grey, worked by hand: its lightness is 0.2159.
        Assert.Equal(0.2159d, ColourCode.Luminance("#808080"), 4);
        Assert.Equal(3.95d, ColourCode.Contrast("#808080", "#FFFFFF"), 2);
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(50d)]
    [InlineData(125d)]
    [InlineData(240d)]
    [InlineData(300d)]
    [InlineData(725d)]
    public void A_hue_is_made_as_light_as_asked_whatever_the_hue(double hue)
    {
        foreach (double asked in new[] { 0.075d, 0.222d, 0.5d })
        {
            string colour = ColourCode.AtLuminance(hue, 0.8d, asked);
            Assert.InRange(ColourCode.Luminance(colour), asked - 0.004d, asked + 0.004d);
        }

        // The hue is the one asked for, whole turns aside.
        Assert.InRange(Math.Abs(Hue(ColourCode.AtLuminance(hue, 0.8d, 0.222d)) - (hue % 360d)), 0d, 3d);
    }

    [Fact]
    public void The_picker_offers_five_rows_of_eight_colours_each_one_named_and_none_twice()
    {
        IReadOnlyList<PaletteColour> presets = ColourPalette.Presets;

        Assert.Equal(8, ColourPalette.Columns);
        Assert.Equal(40, presets.Count);
        Assert.Equal(40, presets.Select(preset => preset.Code).Distinct().Count());
        Assert.Equal(40, presets.Select(preset => preset.Name).Distinct().Count());
        Assert.All(presets, preset => Assert.Equal(preset.Code, ColourCode.Read(preset.Code)));
        Assert.All(presets, preset => Assert.True(char.IsUpper(preset.Name[0]), preset.Name));

        // A column is one hue down its four rows, and the last row is the greys.
        for (int column = 0; column < ColourPalette.Columns; column++)
        {
            string[] down = Enumerable.Range(0, 4).Select(row => presets[(row * 8) + column].Code).ToArray();
            Assert.All(down, colour => Assert.True(Apart(colour, down[2]) <= 30, $"column {column}: {colour} is not {down[2]}'s hue"));

            string grey = presets[32 + column].Code;
            Assert.Equal(grey.Substring(1, 2), grey.Substring(3, 2));
            Assert.Equal(grey.Substring(1, 2), grey.Substring(5, 2));
        }

        Assert.Equal("#FFFFFF", presets[32].Code);
        Assert.Equal("#000000", presets[39].Code);
    }

    [Fact]
    public void Each_row_of_the_picker_reads_on_the_schemes_it_is_for()
    {
        IReadOnlyList<PaletteColour> presets = ColourPalette.Presets;
        AppearanceScheme[] dark = Schemes.Where(IsDark).ToArray();
        AppearanceScheme[] light = Schemes.Where(scheme => !IsDark(scheme)).ToArray();
        Assert.Equal(8, dark.Length);
        Assert.Equal(4, light.Length);

        void Reads(PaletteColour preset, IEnumerable<AppearanceScheme> on)
        {
            foreach (AppearanceScheme scheme in on)
            {
                double contrast = ColourCode.Contrast(preset.Code, Plot(scheme));
                Assert.True(contrast >= Readable, $"{preset.Name} {preset.Code} stands at {contrast:0.00} to 1 on {scheme}");
            }
        }

        for (int column = 0; column < 8; column++)
        {
            Reads(presets[column], dark);
            Reads(presets[8 + column], dark);
            Reads(presets[(ColourPalette.RowForEveryScheme * 8) + column], Schemes);
            Reads(presets[24 + column], light);
        }

        // The greys: the four light ones on the dark schemes, the middle
        // one on every scheme, the three dark ones on the light schemes.
        for (int grey = 0; grey < 4; grey++)
        {
            Reads(presets[32 + grey], dark);
        }

        Reads(presets[36], Schemes);
        for (int grey = 5; grey < 8; grey++)
        {
            Reads(presets[32 + grey], light);
        }
    }

    [Fact]
    public void A_colour_is_found_among_the_presets_in_either_case_and_a_made_up_one_is_not()
    {
        Assert.Equal(0, ColourPalette.IndexOf("#EF9A9A"));
        Assert.Equal(0, ColourPalette.IndexOf("#ef9a9a"));
        Assert.Equal(21, ColourPalette.IndexOf("#2981E7"));
        Assert.Equal("Blue", ColourPalette.Presets[21].Name);
        Assert.Equal(39, ColourPalette.IndexOf("#000000"));
        Assert.Equal(-1, ColourPalette.IndexOf("#123456"));
        Assert.Equal(-1, ColourPalette.IndexOf(null));
        Assert.Equal(-1, ColourPalette.IndexOf(string.Empty));
    }

    [Fact]
    public void No_indicators_line_is_hard_to_see_on_any_scheme_before_the_trader_chooses_its_colour()
    {
        AnalysisSession session = Session();
        int lines = 0;

        foreach (string name in IndicatorPicker.Names)
        {
            SessionIndicator indicator = session.AddIndicator(IndicatorPicker.Create(name));
            Assert.NotEmpty(indicator.Outputs);

            foreach (IndicatorOutput output in indicator.Outputs)
            {
                lines++;
                foreach (AppearanceScheme scheme in Schemes)
                {
                    double contrast = ColourCode.Contrast(output.Colour, Plot(scheme));
                    Assert.True(
                        contrast >= Readable,
                        $"{name}'s {output.Name} is {output.Colour}: {contrast:0.00} to 1 on {scheme}'s {Plot(scheme)}");
                }

                // On the scheme the app opens with it stands well clear.
                Assert.True(ColourCode.Contrast(output.Colour, Plot(AppearanceSchemes.DefaultScheme)) >= 4.5);
                Assert.InRange(ColourCode.Luminance(output.Colour), OverlayColours.Lightness - 0.004d, OverlayColours.Lightness + 0.004d);
            }
        }

        Assert.Equal(101, IndicatorPicker.Names.Count);
        Assert.True(lines > 101, $"only {lines} lines were looked at");
    }

    [Fact]
    public void The_lines_of_one_indicator_are_given_colours_far_apart()
    {
        AnalysisSession session = Session();
        int withSeveral = 0;

        foreach (string name in IndicatorPicker.Names)
        {
            SessionIndicator indicator = session.AddIndicator(IndicatorPicker.Create(name));
            string[] colours = indicator.Outputs.Select(output => output.Colour).ToArray();
            withSeveral += colours.Length > 1 ? 1 : 0;

            for (int one = 0; one < colours.Length; one++)
            {
                for (int other = one + 1; other < colours.Length; other++)
                {
                    double apart = Apart(colours[one], colours[other]);
                    Assert.True(
                        apart >= 50,
                        $"{name}: {indicator.Outputs[one].Name} {colours[one]} and {indicator.Outputs[other].Name} {colours[other]} are {apart:0} degrees apart");
                }
            }
        }

        Assert.True(withSeveral >= 10, $"only {withSeveral} indicators have more than one line");
    }

    [Fact]
    public void A_lines_colour_comes_from_its_indicators_name_and_its_place_among_the_lines()
    {
        // The same name and place give the same colour every time, and a
        // line with no place given is the first.
        Assert.Equal(OverlayColours.For("Relative Strength Index", 0), OverlayColours.For("Relative Strength Index", 0));
        Assert.Equal(OverlayColours.For("Relative Strength Index", 0), OverlayColours.For("Relative Strength Index"));
        Assert.NotEqual(OverlayColours.For("Relative Strength Index"), OverlayColours.For("Money Flow Index"));

        // Each further line is a little over a third of a turn on.
        string first = OverlayColours.For("Stochastic", 0);
        string second = OverlayColours.For("Stochastic", 1);
        string third = OverlayColours.For("Stochastic", 2);
        Assert.InRange(Apart(first, second), 132, 143);
        Assert.InRange(Apart(second, third), 132, 143);
        Assert.InRange(Apart(first, third), 80, 91);

        AnalysisSession session = Session();
        SessionIndicator rsi = session.AddIndicator(IndicatorPicker.Create("Rsi"));
        SessionIndicator macd = session.AddIndicator(IndicatorPicker.Create("Macd"));
        Assert.Equal(OverlayColours.For(rsi.Name, 0), rsi.Outputs[0].Colour);
        Assert.Equal(OverlayColours.For(macd.Name, 0), macd.Outputs[0].Colour);
        Assert.Equal(OverlayColours.For(macd.Name, 1), macd.Outputs[1].Colour);
        Assert.Equal(OverlayColours.For(macd.Name, 2), macd.Outputs[2].Colour);

        // The colours as they stand, so that a change of the rule shows.
        Assert.Equal("#7773EF", rsi.Outputs[0].Colour);
    }
}
