using System;
using System.Collections.Generic;

namespace Fxpa.Core.Charting;

/// <summary>
/// One stretch of a pane's title. A run with no colour of its own is
/// drawn in the scheme's title colour.
/// </summary>
public sealed record TitleRun(string Text, string? Colour = null)
{
    /// <summary>
    /// What the run says where its title has no room for all of it: a
    /// line's value without the line's name, an indicator's name with
    /// its settings held back. None where the run has nothing to give up.
    /// </summary>
    public string? Brief { get; init; }

    /// <summary>
    /// The widest text the run is written as at any bar, whose room it is
    /// given where it must not change width from bar to bar.
    /// </summary>
    public string? Widest { get; init; }
}

/// <summary>
/// A run as it is drawn: its words, its colour, where its colour mark
/// starts - or its first letter, where it has no mark - where its
/// first letter starts, and where its last letter ends.
/// </summary>
public readonly record struct PlacedRun(string Text, string? Colour, float Left, float TextX, float Right);

/// <summary>
/// What a pane says about itself at its plot's top-left corner. The price
/// pane's title has no key; an indicator pane's carries its pane's, and a
/// pane that can be closed draws a close mark at its top-right corner.
/// </summary>
public sealed record PaneTitle(string? PaneKey, IReadOnlyList<TitleRun> Runs, bool Closable = false)
{
    /// <summary>The whole title as one line of text.</summary>
    public string Text
    {
        get
        {
            var parts = new List<string>(Runs.Count);
            foreach (TitleRun run in Runs)
            {
                parts.Add(run.Text);
            }

            return string.Join("  ", parts);
        }
    }
}

/// <summary>The titles' geometry and the close mark's hit rule.</summary>
public static class PaneTitles
{
    /// <summary>
    /// The titles' text size in pixels. The source's title is Tahoma at
    /// ten points, thirteen pixels on its own screen.
    /// </summary>
    public const float FontSize = 12f;

    /// <summary>How far inside the plot's corner a title starts.</summary>
    public const float Inset = 4f;

    /// <summary>The gap between two runs of a title.</summary>
    public const float RunGap = 10f;

    /// <summary>The side of the close mark's square.</summary>
    public const float CloseSize = 14f;

    public const float KeyWidth = 10f;

    public const float KeyGap = 4f;

    public const string SettingsHeldBack = "(…)";

    /// <summary>What stands for the values a title had no room for.</summary>
    public const string More = "…";

    public static float RoomLeft(PixelRect plot) => plot.X + Inset;

    public static float RoomRight(PixelRect plot, PixelRect? closeBox) => (closeBox?.X ?? plot.Right) - Inset;

    /// <summary>Where the plate behind a title's line ends, under a line of text so high.</summary>
    public static float Bottom(PixelRect plot, float lineHeight) => plot.Y + Inset + 1f + lineHeight;

    /// <summary>
    /// A title's runs as they are drawn in its room, so that none ends
    /// under the close mark. A title too long for its room gives up, in
    /// this order and only as far as it must: the lines' names, each
    /// value staying beside its colour mark; then the settings; then
    /// whole values from the end, with a mark that says more follow. A
    /// figure is never cut: half a figure is read as another figure.
    /// Only the first run, a name, is cut, where its room is too short
    /// for it alone.
    /// </summary>
    public static IReadOnlyList<PlacedRun> Fit(PaneTitle title, float left, float right, Func<string, float> measure)
    {
        IReadOnlyList<TitleRun> runs = title.Runs;
        List<PlacedRun> placed = Place(runs, runs.Count, TitleRoom.Whole, left, measure);
        foreach (TitleRoom room in new[] { TitleRoom.NoNames, TitleRoom.NoSettings })
        {
            if (Ends(placed) <= right)
            {
                return placed;
            }

            placed = Place(runs, runs.Count, room, left, measure);
        }

        for (int kept = runs.Count - 1; kept >= 1 && Ends(placed) > right; kept--)
        {
            placed = Place(runs, kept, TitleRoom.NoSettings, left, measure, more: true);
        }

        if (placed.Count > 0 && Ends(placed) > right)
        {
            PlacedRun alone = Place(runs, 1, TitleRoom.NoSettings, left, measure)[0];
            placed = new List<PlacedRun> { alone with { Right = Math.Max(alone.TextX, Math.Min(alone.Right, right)) } };
        }

        return placed;
    }

    private enum TitleRoom
    {
        Whole,
        NoNames,
        NoSettings,
    }

    private static float Ends(List<PlacedRun> placed) => placed.Count == 0 ? float.NegativeInfinity : placed[placed.Count - 1].Right;

    private static List<PlacedRun> Place(
        IReadOnlyList<TitleRun> runs, int kept, TitleRoom room, float left, Func<string, float> measure, bool more = false)
    {
        var placed = new List<PlacedRun>(kept + 1);
        float x = left;
        for (int i = 0; i < kept + (more ? 1 : 0); i++)
        {
            TitleRun run = i < kept ? runs[i] : new TitleRun(More);
            bool brief = run.Brief is not null && (run.Colour is null ? room == TitleRoom.NoSettings : room != TitleRoom.Whole);
            string text = brief ? run.Brief! : run.Text;
            float textX = run.Colour is null ? x : x + (KeyWidth + KeyGap);
            float width = measure(text);
            placed.Add(new PlacedRun(text, run.Colour, x, textX, textX + width));
            x = textX + (width + RunGap);
        }

        return placed;
    }

    /// <summary>The close mark's square, at the plot's top-right corner.</summary>
    public static PixelRect CloseBox(PixelRect plot)
        => new(plot.Right - CloseSize - Inset, plot.Y + Inset - 1f, CloseSize, CloseSize);

    /// <summary>
    /// The key of the pane whose close mark the pixel is on, or none.
    /// </summary>
    public static string? CloseAt(ChartSurface? surface, Pt pixel)
    {
        if (surface is null)
        {
            return null;
        }

        foreach (PaneSurface pane in surface.Panes)
        {
            if (pane.CloseBox is { } box && pane.Title?.PaneKey is { } key
                && pixel.X >= box.X && pixel.X < box.Right && pixel.Y >= box.Y && pixel.Y < box.Bottom)
            {
                return key;
            }
        }

        return null;
    }
}
