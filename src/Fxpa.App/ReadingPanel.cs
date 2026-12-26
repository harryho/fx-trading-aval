using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// One of the two reading panels: the header row and the signal rows, in
/// the source's column set. It is an adapter - the cells, the glyph and
/// the loss colour arrive decided from the core's projection, and this
/// control only draws them. A cell lands under the header at its own
/// index, which is the source's way and keeps the source's mismatch
/// between header names and cell meanings.
/// </summary>
public sealed class ReadingPanel : ContentControl
{
    private readonly StackPanel _root = new() { Margin = new Thickness(2) };
    private readonly StackPanel _header = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _rows = new();
    private readonly List<string> _headers = new();

    public ReadingPanel(string caption)
    {
        _root.Children.Add(_header);
        _root.Children.Add(_rows);
        Content = _root;
        Caption = caption;
    }

    /// <summary>The tab's caption, the source's own.</summary>
    public string Caption { get; }

    /// <summary>The headers, in the source's order.</summary>
    public IReadOnlyList<string> Headers => new List<string>(_headers);

    public void SetHeaders(IReadOnlyList<string> headers)
    {
        _headers.Clear();
        _headers.AddRange(headers);
        _header.Children.Clear();
        foreach (string header in headers)
        {
            _header.Children.Add(new TextBlock
            {
                Text = header,
                Width = 96,
                Margin = new Thickness(0, 0, 4, 0),
                FontWeight = FontWeight.Bold,
            });
        }
    }

    /// <summary>
    /// Writes the rows. A cell the loss colour covers is painted
    /// MediumPurple.
    /// </summary>
    public void SetRows(IReadOnlyList<PanelRow> rows)
    {
        _rows.Children.Clear();
        foreach (PanelRow row in rows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock
            {
                Width = 20,
                Margin = new Thickness(0, 0, 4, 0),
                Text = GlyphText(row.Glyph),
            });

            IReadOnlyList<bool> coloured = row.ColouredCells;
            for (int i = 0; i < row.Cells.Count; i++)
            {
                var cell = new TextBlock
                {
                    Text = row.Cells[i],
                    Width = 96,
                    Margin = new Thickness(0, 0, 4, 0),
                };
                if (i < coloured.Count && coloured[i])
                {
                    cell.Background = Brushes.MediumPurple;
                }

                line.Children.Add(cell);
            }

            _rows.Children.Add(line);
        }
    }

    /// <summary>How many rows the panel is showing.</summary>
    public int RowCount => _rows.Children.Count;

    /// <summary>One row's glyph mark.</summary>
    public string RowGlyph(int row)
    {
        if (row < 0 || row >= _rows.Children.Count)
        {
            return "";
        }

        return ((TextBlock)((StackPanel)_rows.Children[row]).Children[0]).Text ?? "";
    }

    /// <summary>One row's cells, in order, without the glyph.</summary>
    public IReadOnlyList<string> RowCells(int row)
    {
        var texts = new List<string>();
        if (row < 0 || row >= _rows.Children.Count)
        {
            return texts;
        }

        Avalonia.Controls.Controls children = ((StackPanel)_rows.Children[row]).Children;
        for (int i = 1; i < children.Count; i++)
        {
            if (children[i] is TextBlock cell)
            {
                texts.Add(cell.Text ?? "");
            }
        }

        return texts;
    }

    /// <summary>Whether one row's cell at an index carries the loss colour.</summary>
    public bool CellIsColoured(int row, int index)
    {
        if (row < 0 || row >= _rows.Children.Count)
        {
            return false;
        }

        Avalonia.Controls.Controls children = ((StackPanel)_rows.Children[row]).Children;
        return index >= 0
               && index + 1 < children.Count
               && children[index + 1] is TextBlock cell
               && cell.Background is not null;
    }

    private static string GlyphText(int glyph)
    {
        return glyph switch
        {
            0 => "\u25BC",
            1 => "\u25B2",
            _ => "",
        };
    }
}
