using System;
using System.Collections.Generic;

namespace Fxpa.Core.Charting;

/// <summary>An indicator as the box reads it: its bare name, then each line's value in the line's colour.</summary>
public sealed record DataBoxIndicator(string Name, IReadOnlyList<TitleRun> Values);

/// <summary>
/// What the data box reads for one bar: the bar's four prices and every
/// indicator's values, in the panes' order; and the panes' titles, which
/// read their names alone while the box reads the bar.
/// </summary>
public sealed record DataBoxContent(
    int Bar, IReadOnlyList<TitleRun> Prices, IReadOnlyList<DataBoxIndicator> Indicators, IReadOnlyList<PaneTitle> Titles);

public enum DataBoxCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,

    /// <summary>Every corner would lie under the pointer: the box is held back until the pointer moves.</summary>
    None,
}

/// <summary>
/// The data box as it is drawn: the pane it stands in, its corner, its
/// plate, each row's runs as they are written on it, and how many
/// indicators it had no room to read.
/// </summary>
public sealed record DataBoxSurface(
    int Pane, DataBoxCorner Corner, PixelRect Plate, IReadOnlyList<IReadOnlyList<PlacedRun>> Rows, float RowHeight, int LeftOut);

public sealed record DataBoxRequest(ChartSurface Surface, CrosshairSurface Crosshair, DataBoxContent Content)
{
    /// <summary>The height of a line of the titles' text, as the painter writes it.</summary>
    public float LineHeight { get; init; } = PaneTitles.FontSize * 1.25f;

    /// <summary>The width of a text at the titles' size, as the painter will draw it.</summary>
    public Func<string, float> Measure { get; init; } = text => text.Length * PaneTitles.FontSize * 0.6f;
}

/// <summary>
/// Where the data box stands and what it holds: a row for the time and
/// the value at the pointer, a row for the four prices, and a row for
/// each indicator. It stands in the first corner of the pane under the
/// pointer, below the pane's title line, that the pointer is not on: top
/// left, top right, bottom left, bottom right. A row is never wrapped, a
/// figure never cut and the box never clipped; each value is given the
/// room of its line's widest, so the box keeps its size from bar to bar.
/// Where the box would pass its share of the plot, the names give way, as
/// far as the rows that cannot. An indicator whose row cannot fit the plot,
/// or for which the pane has no height, is counted in a last row.
/// </summary>
public static class DataBoxLayout
{
    public const float Padding = 6f;

    public const float RowGap = 2f;

    /// <summary>About two spaces.</summary>
    public const float RunGap = 8f;

    /// <summary>
    /// Seven tenths, so the bars show through. The words are drawn over a
    /// rim of the plot's own colour, at full strength, which keeps them at
    /// the titles' contrast whatever shows through.
    /// </summary>
    public const byte PlateAlpha = 179;

    public const float Rim = 3f;

    public const float Radius = 6f;

    public const float MostShare = 0.3f;

    public const int LeastLetters = 3;

    public static float MostWidth(PixelRect plot) => MathF.Floor(plot.Width * MostShare);

    public static DataBoxSurface? Build(DataBoxRequest request)
    {
        CrosshairSurface crosshair = request.Crosshair;
        if (crosshair.Pane is not { } pointed || crosshair.TimeTag is null || crosshair.ValueTag is null)
        {
            return null;
        }

        IReadOnlyList<PaneSurface> panes = request.Surface.Panes;
        IReadOnlyList<DataBoxIndicator> indicators = request.Content.Indicators;
        Func<string, float> measure = request.Measure;
        float most = panes[pointed].PlotArea.Width - (2 * PaneTitles.Inset) - (2 * Padding);
        IReadOnlyList<TitleRun> header = new[] { new TitleRun(crosshair.TimeTag.Text + " · " + crosshair.ValueTag.Text) };
        if (End(Fitted(header, 0f, measure)) > most || End(Fitted(request.Content.Prices, 0f, measure)) > most)
        {
            return null;
        }

        var fitting = new List<IReadOnlyList<TitleRun>>(indicators.Count);
        foreach (DataBoxIndicator indicator in indicators)
        {
            var runs = new List<TitleRun>(indicator.Values.Count + 1) { new(indicator.Name) };
            runs.AddRange(indicator.Values);
            if (End(Fitted(runs, 0f, measure)) <= most)
            {
                fitting.Add(runs);
            }
        }

        float step = MathF.Ceiling(request.LineHeight) + RowGap;
        int Rows(int kept) => 2 + kept + (kept < indicators.Count ? 1 : 0);

        int pane = pointed;
        int kept = fitting.Count;
        if (Room(panes[pointed], request.LineHeight) < Height(Rows(kept), step))
        {
            pane = 0;
            float high = Room(panes[0], request.LineHeight);
            while (kept > 0 && Height(Rows(kept), step) > high)
            {
                kept--;
            }

            if (Height(Rows(kept), step) > high)
            {
                return null;
            }
        }

        var lines = new List<IReadOnlyList<TitleRun>> { header, request.Content.Prices };
        lines.AddRange(fitting.GetRange(0, kept));
        if (kept < indicators.Count)
        {
            lines.Add(new[] { new TitleRun("+ " + (indicators.Count - kept) + " more") });
        }

        // A name gives way only to the share, or to the widest row that cannot give way as far.
        PixelRect plot = panes[pane].PlotArea;
        float room = MostWidth(plot) - (2 * Padding);
        foreach (IReadOnlyList<TitleRun> line in lines)
        {
            room = Math.Max(room, End(Fitted(line, 0f, measure)));
        }

        var rows = new List<IReadOnlyList<PlacedRun>>(lines.Count);
        float widest = 0f;
        foreach (IReadOnlyList<TitleRun> line in lines)
        {
            IReadOnlyList<PlacedRun> row = Fitted(line, room, measure);
            widest = Math.Max(widest, End(row));
            rows.Add(row);
        }

        float width = MathF.Ceiling(widest + (2 * Padding));
        float height = Height(rows.Count, step);
        float left = plot.X + PaneTitles.Inset;
        float right = plot.Right - PaneTitles.Inset - width;
        float top = Top(panes[pane], request.LineHeight);
        float bottom = plot.Bottom - PaneTitles.Inset - height;
        var corners = new (DataBoxCorner Corner, PixelRect Plate)[]
        {
            (DataBoxCorner.TopLeft, new PixelRect(left, top, width, height)),
            (DataBoxCorner.TopRight, new PixelRect(right, top, width, height)),
            (DataBoxCorner.BottomLeft, new PixelRect(left, bottom, width, height)),
            (DataBoxCorner.BottomRight, new PixelRect(right, bottom, width, height)),
        };
        int leftOut = indicators.Count - kept;
        foreach ((DataBoxCorner corner, PixelRect plate) in corners)
        {
            if (pane != pointed || !Near(plate, crosshair.Pixel))
            {
                return new DataBoxSurface(pane, corner, plate, Written(rows, plate.X + Padding), step, leftOut);
            }
        }

        return new DataBoxSurface(pane, DataBoxCorner.None, corners[0].Plate, Array.Empty<IReadOnlyList<PlacedRun>>(), step, leftOut);
    }

    /// <summary>
    /// Whether a pixel is on the plate or within the titles' inset of it,
    /// where the box gives way to the pointer.
    /// </summary>
    public static bool Near(PixelRect plate, Pt pixel)
        => pixel.X >= plate.X - PaneTitles.Inset && pixel.X < plate.Right + PaneTitles.Inset
           && pixel.Y >= plate.Y - PaneTitles.Inset && pixel.Y < plate.Bottom + PaneTitles.Inset;

    // An indicator's row past its room gives up the end of the name, never a figure, and keeps the name's first letters.
    private static IReadOnlyList<PlacedRun> Fitted(IReadOnlyList<TitleRun> runs, float room, Func<string, float> measure)
    {
        string name = runs[0].Text;
        IReadOnlyList<PlacedRun> row = Placed(runs, name, measure);
        bool named = runs.Count > 1 && runs[1].Colour is not null;
        for (int letters = name.Length - 1; named && letters >= LeastLetters && End(row) > room; letters--)
        {
            IReadOnlyList<PlacedRun> cut = Placed(runs, name.Substring(0, letters) + PaneTitles.More, measure);
            if (End(cut) < End(row))
            {
                row = cut;
            }
        }

        return row;
    }

    private static IReadOnlyList<PlacedRun> Placed(IReadOnlyList<TitleRun> runs, string first, Func<string, float> measure)
    {
        var placed = new List<PlacedRun>(runs.Count);
        float x = 0f;
        for (int i = 0; i < runs.Count; i++)
        {
            TitleRun run = runs[i];
            string text = i == 0 ? first : run.Text;
            float textX = run.Colour is null ? x : x + PaneTitles.KeyWidth + PaneTitles.KeyGap;
            float width = run.Widest is null ? measure(text) : Math.Max(measure(text), measure(run.Widest));
            placed.Add(new PlacedRun(text, run.Colour, x, textX, textX + width));
            x = textX + width + RunGap;
        }

        return placed;
    }

    private static List<IReadOnlyList<PlacedRun>> Written(List<IReadOnlyList<PlacedRun>> rows, float by)
    {
        var written = new List<IReadOnlyList<PlacedRun>>(rows.Count);
        foreach (IReadOnlyList<PlacedRun> row in rows)
        {
            var moved = new List<PlacedRun>(row.Count);
            foreach (PlacedRun run in row)
            {
                moved.Add(run with { Left = run.Left + by, TextX = run.TextX + by, Right = run.Right + by });
            }

            written.Add(moved);
        }

        return written;
    }

    private static float End(IReadOnlyList<PlacedRun> row) => row.Count == 0 ? 0f : row[row.Count - 1].Right;

    private static float Top(PaneSurface pane, float lineHeight) => PaneTitles.Bottom(pane.PlotArea, lineHeight) + PaneTitles.Inset;

    private static float Room(PaneSurface pane, float lineHeight)
        => pane.PlotArea.Bottom - PaneTitles.Inset - Top(pane, lineHeight);

    private static float Height(int rows, float step) => (2 * Padding) + (rows * step) - RowGap;
}
