using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The watchlist: one row per session symbol under the three live
/// headers, and a visible reason why the price columns are empty - the
/// source showed bare empty columns and said nothing.
/// </summary>
public sealed class WatchlistPanel : ContentControl
{
    private readonly StackPanel _root = new() { Margin = new Thickness(2) };
    private readonly StackPanel _header = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _rows = new();
    private readonly TextBlock _reason = new() { TextWrapping = TextWrapping.Wrap };

    public WatchlistPanel()
    {
        _root.Children.Add(_header);
        _root.Children.Add(_rows);
        _root.Children.Add(_reason);
        Content = _root;
    }

    /// <summary>The headers, in the source's order.</summary>
    public IReadOnlyList<string> Headers { get; private set; } = new List<string>();

    public void SetHeaders(IReadOnlyList<string> headers)
    {
        var carried = new List<string>(headers);
        Headers = carried;
        _header.Children.Clear();
        foreach (string header in carried)
        {
            _header.Children.Add(new TextBlock
            {
                Text = header,
                Width = 72,
                Margin = new Thickness(0, 0, 4, 0),
                FontWeight = FontWeight.Bold,
            });
        }
    }

    public void SetRows(IReadOnlyList<PanelRow> rows)
    {
        _rows.Children.Clear();
        foreach (PanelRow row in rows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < row.Cells.Count; i++)
            {
                line.Children.Add(new TextBlock
                {
                    Text = row.Cells[i],
                    Width = i == 0 ? 72 : 56,
                    Margin = new Thickness(0, 0, 4, 0),
                });
            }

            _rows.Children.Add(line);
        }
    }

    /// <summary>How many rows the watchlist is showing.</summary>
    public int RowCount => _rows.Children.Count;

    /// <summary>One row's cells, in order.</summary>
    public IReadOnlyList<string> RowCells(int row)
    {
        var texts = new List<string>();
        if (row < 0 || row >= _rows.Children.Count)
        {
            return texts;
        }

        foreach (object child in ((StackPanel)_rows.Children[row]).Children)
        {
            if (child is TextBlock cell)
            {
                texts.Add(cell.Text ?? "");
            }
        }

        return texts;
    }

    /// <summary>
    /// The honest reason the price columns are empty, visible where the
    /// columns are.
    /// </summary>
    public void SetEmptyReason(string reason) => _reason.Text = reason;

    public string EmptyReason => _reason.Text ?? "";
}
