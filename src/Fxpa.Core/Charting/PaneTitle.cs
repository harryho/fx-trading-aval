using System;
using System.Collections.Generic;

namespace Fxpa.Core.Charting;

/// <summary>
/// One stretch of a pane's title. A run with no colour of its own is
/// drawn in the scheme's title colour.
/// </summary>
public sealed record TitleRun(string Text, string? Colour = null);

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
