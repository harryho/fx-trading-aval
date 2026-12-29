using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The watchlist: one row per session symbol under the three live
/// headers, and a short muted reason why the price columns are empty -
/// the source showed bare empty columns and said nothing. The row of the
/// symbol on the chart is marked, and a double-click on a row asks for
/// that symbol's chart, as the source's list does. The rows scroll under
/// their headers when there are more than their share of the column
/// shows.
/// </summary>
public sealed class WatchlistPanel : ContentControl
{
    private static readonly IBrush Marked = new SolidColorBrush(Color.Parse("#E3EEFB"));

    private string _marked = string.Empty;

    private readonly StackPanel _header = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroll = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    private readonly TextBlock _reason = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Foreground = Chrome.Muted,
        FontSize = Chrome.Em(0.85),
        Margin = new Thickness(Chrome.Em(0.5), Chrome.Em(0.2), Chrome.Em(0.5), Chrome.Em(0.3)),
    };

    public WatchlistPanel()
    {
        _header.Margin = new Thickness(Chrome.Em(0.5), Chrome.Em(0.2), 0, Chrome.Em(0.1));
        _scroll.Content = _rows;

        // The headers and the reason stay in sight; the rows between
        // them scroll in whatever height the panel is given.
        DockPanel.SetDock(_header, Dock.Top);
        DockPanel.SetDock(_reason, Dock.Bottom);
        var root = new DockPanel();
        root.Children.Add(_header);
        root.Children.Add(_reason);
        root.Children.Add(_scroll);
        Content = root;
        VerticalContentAlignment = VerticalAlignment.Stretch;
    }

    /// <summary>
    /// Raised with a row's symbol when the trader double-clicks the row.
    /// </summary>
    public event Action<string>? SymbolChosen;

    /// <summary>The headers, in the source's order.</summary>
    public IReadOnlyList<string> Headers { get; private set; } = new List<string>();

    public void SetHeaders(IReadOnlyList<string> headers)
    {
        var carried = new List<string>(headers);
        Headers = carried;
        _header.Children.Clear();
        for (int i = 0; i < carried.Count; i++)
        {
            _header.Children.Add(new TextBlock
            {
                Text = carried[i],
                Width = ColumnWidth(i),
                FontWeight = FontWeight.SemiBold,
                Foreground = Chrome.Muted,
            });
        }
    }

    public void SetRows(IReadOnlyList<PanelRow> rows)
    {
        _rows.Children.Clear();
        foreach (PanelRow row in rows)
        {
            // A row answers a press anywhere along it, not on its words
            // only.
            var line = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            if (row.Cells.Count > 0)
            {
                string symbol = row.Cells[0];
                ToolTip.SetTip(line, "Double-click to chart " + symbol);
                line.PointerPressed += (_, e) =>
                {
                    if (e.ClickCount == 2 && e.GetCurrentPoint(line).Properties.IsLeftButtonPressed)
                    {
                        SymbolChosen?.Invoke(symbol);
                        e.Handled = true;
                    }
                };
            }

            for (int i = 0; i < row.Cells.Count; i++)
            {
                line.Children.Add(new TextBlock
                {
                    Text = row.Cells[i],
                    Width = ColumnWidth(i),
                    Margin = new Thickness(i == 0 ? Chrome.Em(0.5) : 0, Chrome.Em(0.1), 0, Chrome.Em(0.1)),
                });
            }

            _rows.Children.Add(line);
        }

        Mark(_marked);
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
    /// Marks the row of the symbol the chart shows, and no other, and
    /// scrolls it into sight.
    /// </summary>
    public void Mark(string symbol)
    {
        bool moved = symbol != _marked;
        _marked = symbol;
        foreach (Control child in _rows.Children)
        {
            var line = (StackPanel)child;
            if (line.Children.Count == 0 || line.Children[0] is not TextBlock name)
            {
                continue;
            }

            bool marked = name.Text == symbol;
            line.Background = marked ? Marked : Brushes.Transparent;
            name.FontWeight = marked ? FontWeight.SemiBold : FontWeight.Normal;
            if (marked && moved)
            {
                line.BringIntoView();
            }
        }
    }

    /// <summary>The symbol whose row is marked, or nothing.</summary>
    public string MarkedSymbol
    {
        get
        {
            foreach (Control child in _rows.Children)
            {
                var line = (StackPanel)child;
                if (ReferenceEquals(line.Background, Marked) && line.Children[0] is TextBlock first)
                {
                    return first.Text ?? "";
                }
            }

            return "";
        }
    }

    /// <summary>The row of a symbol, or none when the list has no such row.</summary>
    public Control? RowOf(string symbol)
    {
        foreach (Control child in _rows.Children)
        {
            if (((StackPanel)child).Children is [TextBlock first, ..] && first.Text == symbol)
            {
                return child;
            }
        }

        return null;
    }

    /// <summary>
    /// The honest reason the price columns are empty, visible where the
    /// columns are.
    /// </summary>
    public void SetEmptyReason(string reason) => _reason.Text = reason;

    public string EmptyReason => _reason.Text ?? "";

    private static double ColumnWidth(int column) => column == 0 ? Chrome.Em(6.5) : Chrome.Em(4.2);
}
