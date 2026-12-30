using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// How a pane's title is fitted to the room left of its close mark:
/// what it gives up, in what order, and that a figure is never cut.
/// </summary>
public class PaneTitleFitTests
{
    private const float Left = 62f;

    // Seven pixels a letter, so a width is read off the words.
    private static float Measure(string text) => text.Length * 7f;

    private static readonly PaneTitle Macd = new(
        "pane",
        new[]
        {
            new TitleRun("FXPA MACD (12, 26, 9)") { Brief = "FXPA MACD (…)" },
            new TitleRun("MACD 0.00010", "#008000") { Brief = "0.00010" },
            new TitleRun("Signal 0.00003", "#0000FF") { Brief = "0.00003" },
            new TitleRun("Histogram -0.00007", "#FF0000") { Brief = "-0.00007" },
        },
        Closable: true);

    private static float Across(params string[] runs)
    {
        float x = Left;
        float right = Left;
        for (int i = 0; i < runs.Length; i++)
        {
            bool keyed = i > 0 && runs[i] != PaneTitles.More;
            float textX = keyed ? x + PaneTitles.KeyWidth + PaneTitles.KeyGap : x;
            right = textX + Measure(runs[i]);
            x = right + PaneTitles.RunGap;
        }

        return right - Left;
    }

    private static string[] Drawn(float room, PaneTitle? title = null)
        => PaneTitles.Fit(title ?? Macd, Left, Left + room, Measure).Select(run => run.Text).ToArray();

    private static readonly string[] Whole = { "FXPA MACD (12, 26, 9)", "MACD 0.00010", "Signal 0.00003", "Histogram -0.00007" };
    private static readonly string[] NoNames = { "FXPA MACD (12, 26, 9)", "0.00010", "0.00003", "-0.00007" };
    private static readonly string[] NoSettings = { "FXPA MACD (…)", "0.00010", "0.00003", "-0.00007" };
    private static readonly string[] TwoValues = { "FXPA MACD (…)", "0.00010", "0.00003", "…" };
    private static readonly string[] OneValue = { "FXPA MACD (…)", "0.00010", "…" };
    private static readonly string[] NameOnly = { "FXPA MACD (…)", "…" };

    [Fact]
    public void A_title_with_room_is_drawn_whole_and_each_run_is_placed_after_the_last()
    {
        IReadOnlyList<PlacedRun> placed = PaneTitles.Fit(Macd, Left, Left + Across(Whole), Measure);

        Assert.Equal(Whole, placed.Select(run => run.Text));
        Assert.Equal(Macd.Runs.Select(run => run.Colour), placed.Select(run => run.Colour));
        Assert.Equal(new PlacedRun("FXPA MACD (12, 26, 9)", null, Left, Left, Left + 147f), placed[0]);
        Assert.Equal(new PlacedRun("MACD 0.00010", "#008000", Left + 157f, Left + 171f, Left + 255f), placed[1]);
        for (int i = 1; i < placed.Count; i++)
        {
            Assert.Equal(placed[i - 1].Right + PaneTitles.RunGap, placed[i].Left);
            Assert.Equal(placed[i].Left + PaneTitles.KeyWidth + PaneTitles.KeyGap, placed[i].TextX);
            Assert.Equal(placed[i].TextX + Measure(placed[i].Text), placed[i].Right);
        }

        Assert.Equal(Left + Across(Whole), placed[^1].Right);
    }

    [Fact]
    public void A_title_gives_up_the_names_then_the_settings_then_whole_values_from_the_end_and_only_as_far_as_it_must()
    {
        // Each form is drawn in the room that is exactly its own, and a pixel less brings the next.
        string[][] forms = { Whole, NoNames, NoSettings, TwoValues, OneValue, NameOnly };
        for (int form = 0; form < forms.Length; form++)
        {
            Assert.Equal(forms[form], Drawn(Across(forms[form])));
            if (form + 1 < forms.Length)
            {
                Assert.True(Across(forms[form + 1]) < Across(forms[form]), $"form {form + 1} is no shorter than the one before it");
                Assert.Equal(forms[form + 1], Drawn(Across(forms[form]) - 1f));
            }
        }
    }

    [Fact]
    public void Whatever_the_room_no_run_ends_past_it_no_figure_is_cut_and_every_value_drawn_keeps_its_colour()
    {
        string[] figures = { "0.00010", "0.00003", "-0.00007" };
        for (float room = 0f; room <= Across(Whole) + 20f; room += 1f)
        {
            IReadOnlyList<PlacedRun> placed = PaneTitles.Fit(Macd, Left, Left + room, Measure);

            Assert.NotEmpty(placed);
            Assert.All(placed, run => Assert.True(run.Right <= Left + room, $"in a room of {room}, \"{run.Text}\" ends at {run.Right - Left}"));
            Assert.All(placed.Skip(1), run => Assert.True(
                run.Text == PaneTitles.More || figures.Any(figure => run.Text == figure || run.Text.EndsWith(" " + figure, StringComparison.Ordinal)),
                $"in a room of {room}, \"{run.Text}\" is not a whole value"));
            Assert.All(placed.Skip(1), run => Assert.Equal(run.Text == PaneTitles.More, run.Colour is null));

            // The values drawn are the first ones, in their order, and what is left out is said.
            int values = placed.Count(run => run.Colour is not null);
            Assert.Equal(Macd.Runs.Skip(1).Take(values).Select(run => run.Colour), placed.Where(run => run.Colour is not null).Select(run => run.Colour));
            Assert.Equal(values < 3 && placed.Count > 1, placed[^1].Text == PaneTitles.More);
        }
    }

    [Fact]
    public void A_room_too_short_for_the_name_draws_the_name_as_far_as_the_room_goes_and_nothing_else()
    {
        float room = Across("FXPA MACD (…)") - 20f;

        PlacedRun alone = Assert.Single(PaneTitles.Fit(Macd, Left, Left + room, Measure));

        Assert.Equal("FXPA MACD (…)", alone.Text);
        Assert.Equal(Left, alone.TextX);
        Assert.Equal(Left + room, alone.Right);

        // No room at all: the run is placed and has no width.
        alone = Assert.Single(PaneTitles.Fit(Macd, Left, Left - 30f, Measure));
        Assert.Equal(Left, alone.Right);
    }

    [Fact]
    public void A_title_with_nothing_to_give_up_loses_whole_runs_from_the_end()
    {
        // The price pane's: no settings, no names, no colours.
        var price = new PaneTitle(null, new[]
        {
            new TitleRun("GBPUSD · M1"), new TitleRun("30/12/2010 23:47"),
            new TitleRun("O 1.5431"), new TitleRun("H 1.5431"), new TitleRun("L 1.5430"), new TitleRun("C 1.5430"),
        });
        float whole = PaneTitles.Fit(price, Left, 5000f, Measure)[^1].Right - Left;

        Assert.Equal(price.Runs.Select(run => run.Text), Drawn(whole, price));
        Assert.Equal(
            new[] { "GBPUSD · M1", "30/12/2010 23:47", "O 1.5431", "H 1.5431", "L 1.5430", "…" },
            Drawn(whole - 1f, price));
        Assert.Equal(new[] { "GBPUSD · M1", "…" }, Drawn(Measure("GBPUSD · M1") + PaneTitles.RunGap + Measure("…"), price));
        Assert.Equal(new[] { "GBPUSD · M1" }, Drawn(Measure("GBPUSD · M1"), price));
    }

    [Fact]
    public void A_single_line_has_no_name_to_give_up_and_holds_its_settings_back_before_its_value()
    {
        var rsi = new PaneTitle(
            "pane",
            new[] { new TitleRun("RSI (14)") { Brief = "RSI (…)" }, new TitleRun("55.06", "#7B68EE") },
            Closable: true);
        float whole = PaneTitles.Fit(rsi, Left, 5000f, Measure)[^1].Right - Left;

        Assert.Equal(new[] { "RSI (14)", "55.06" }, Drawn(whole, rsi));
        Assert.Equal(new[] { "RSI (…)", "55.06" }, Drawn(whole - 1f, rsi));
        Assert.Equal(new[] { "RSI (…)", "…" }, Drawn(whole - 8f, rsi));
    }

    [Fact]
    public void The_room_ends_clear_of_the_close_mark_and_at_the_plots_edge_where_there_is_none()
    {
        var plot = new PixelRect(58f, 20f, 700f, 120f);
        PixelRect box = PaneTitles.CloseBox(plot);

        Assert.Equal(plot.X + PaneTitles.Inset, PaneTitles.RoomLeft(plot));
        Assert.Equal(box.X - PaneTitles.Inset, PaneTitles.RoomRight(plot, box));
        Assert.True(PaneTitles.RoomRight(plot, box) < box.X);
        Assert.Equal(plot.Right - PaneTitles.Inset, PaneTitles.RoomRight(plot, null));
    }

    [Fact]
    public void An_empty_title_is_drawn_as_nothing()
        => Assert.Empty(PaneTitles.Fit(new PaneTitle("pane", Array.Empty<TitleRun>()), Left, Left + 100f, Measure));
}
