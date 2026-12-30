using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// One of the two tables under the chart: a header row and the rows
/// under it. It is an adapter - the cells, the glyph and each result's
/// tone arrive decided from the core's projection, and this control
/// only draws them. A cell lands under the header at its own index. While it
/// has no rows it says why, in a muted line, rather than show bare
/// headers. A row that carries a key is kept while its key stays: its
/// cells are rewritten where they stand, so a button on it is the same
/// button from one tick of a replay to the next. Every row is one
/// height, the headers stay while the rows scroll under them, and a
/// turn of the wheel moves the rows by one: a panel as high as so many
/// rows shows that many whole. A panel that was told how may leave
/// columns out where its room is too narrow for all of them; which, is
/// the core's to say.
/// </summary>
public sealed class ReadingPanel : ContentControl
{
    // The glyph's own column: the rows start with it, and the headers
    // stand clear of it.
    private static readonly double GlyphWidth = Math.Round(Chrome.Em(1.2));
    private static readonly double CloseBoxWidth = Chrome.Em(4.2);
    private static readonly double RowHeight = Math.Floor(Chrome.Em(1.75));
    private static readonly double HeaderHeight = Math.Ceiling(Chrome.Em(1.2));
    private static readonly double Edge = Math.Round(Chrome.Em(0.15));

    // The width the theme gives the rows' scroll bar.
    private const double RowsBarWidth = 18;

    // What parts one column's text from the next column's. Whole
    // pixels, as a column's width is, so that a table is as wide as its
    // columns add up to.
    private static readonly double ColumnGap = Math.Round(Chrome.Em(0.53));

    // The table is as wide as its columns and no wider, so the rows'
    // scroll bar stands beside the last of them in a window of any width.
    private readonly DockPanel _root = new()
    {
        Margin = new Thickness(Math.Round(Chrome.Em(0.5)), Edge),
        HorizontalAlignment = HorizontalAlignment.Left,
    };
    private readonly StackPanel _header = new() { Orientation = Orientation.Horizontal, Height = HeaderHeight };
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _rowsScroll = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };
    private readonly TextBlock _emptyNote = new()
    {
        Foreground = Chrome.Muted,
        Margin = new Thickness(GlyphWidth, Chrome.Em(0.2), 0, Chrome.Em(0.2)),
    };

    private readonly List<string> _headers = new();
    private readonly List<double> _widths = new();
    private readonly List<PanelColumn> _columns = new();
    private Action<int, string>? _close;
    private int _lotsColumn;
    private Func<double, IReadOnlyList<bool>>? _fit;
    private IReadOnlyList<bool> _shown = Array.Empty<bool>();

    public ReadingPanel(string caption)
    {
        DockPanel.SetDock(_header, Dock.Top);
        DockPanel.SetDock(_emptyNote, Dock.Top);
        _rowsScroll.Content = _rows;
        _rowsScroll.AddHandler(PointerWheelChangedEvent, OnRowsWheel, RoutingStrategies.Tunnel);
        _root.Children.Add(_header);
        _root.Children.Add(_emptyNote);
        _root.Children.Add(new WholeRows { Child = _rowsScroll });

        // A table wider than the window scrolls sideways with its
        // headers; down, the rows alone scroll.
        Content = new ScrollViewer
        {
            Content = _root,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Caption = caption;
    }

    private void OnRowsWheel(object? sender, PointerWheelEventArgs e)
    {
        double row = Math.Round(_rowsScroll.Offset.Y / RowHeight) - Math.Sign(e.Delta.Y);
        double last = Math.Max(0, _rowsScroll.Extent.Height - _rowsScroll.Viewport.Height);
        _rowsScroll.Offset = new Vector(0, Math.Clamp(row * RowHeight, 0, last));
        e.Handled = true;
    }

    /// <summary>The tab's caption, the source's own.</summary>
    public string Caption { get; }

    /// <summary>The headers, in the source's order.</summary>
    public IReadOnlyList<string> Headers => new List<string>(_headers);

    public bool ShowsColumn(int column) => column >= _shown.Count || _shown[column];

    /// <summary>
    /// Has the panel leave columns out where it is too narrow for all
    /// of them. It asks with the room its columns have, in letters'
    /// heights, each time its width changes; the room is what is left
    /// of the panel beside the glyphs and the rows' scroll bar, shown
    /// or not, so a table that fits goes on fitting as it fills.
    /// </summary>
    public void FitColumns(Func<double, IReadOnlyList<bool>> fit)
    {
        _fit = fit;
        Refit();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Refit();
    }

    private void Refit()
    {
        if (_fit is null || Bounds.Width <= 0)
        {
            return;
        }

        double room = Bounds.Width - _root.Margin.Left - _root.Margin.Right - GlyphWidth - RowsBarWidth;
        IReadOnlyList<bool> shown = _fit(room / Chrome.FontSize);
        bool same = shown.Count == _shown.Count;
        for (int i = 0; same && i < shown.Count; i++)
        {
            same = shown[i] == _shown[i];
        }

        if (same)
        {
            return;
        }

        _shown = new List<bool>(shown);
        for (int i = 0; i < _headers.Count && i < _header.Children.Count; i++)
        {
            _header.Children[i].IsVisible = ShowsColumn(i);
        }

        foreach (Control child in _rows.Children)
        {
            if (child is Line line)
            {
                for (int i = 0; i < line.Cells.Count; i++)
                {
                    ((Control)line.Cells[i].Parent!).IsVisible = ShowsColumn(i);
                }
            }
        }
    }

    /// <summary>The height of a panel that shows so many rows whole under its headers.</summary>
    public static double HeightFor(int rows) => 2 * Edge + HeaderHeight + rows * RowHeight;

    /// <summary>What one more row adds to that height.</summary>
    public static double RowStep => RowHeight;

    public void SetHeaders(IReadOnlyList<string> headers)
    {
        _widths.Clear();
        _columns.Clear();
        WriteHeaders(headers);
    }

    /// <summary>Sets the headers with the width each column is given, and which of them hold figures.</summary>
    public void SetColumns(IReadOnlyList<PanelColumn> columns)
    {
        var headers = new List<string>(columns.Count);
        _widths.Clear();
        _columns.Clear();
        foreach (PanelColumn column in columns)
        {
            headers.Add(column.Header);
            _widths.Add(Math.Round(Chrome.Em(column.Ems)));
            _columns.Add(column);
        }

        WriteHeaders(headers);
    }

    /// <summary>
    /// Gives every row a box and a button at its end that close the
    /// row's order: the box starts with all the lots the row has open,
    /// and the trader types fewer to close a part.
    /// </summary>
    public void EnableClosing(int lotsColumn, Action<int, string> close)
    {
        _lotsColumn = lotsColumn;
        _close = close;
        WriteHeaders(new List<string>(_headers));
    }

    /// <summary>
    /// What the panel says while it has no rows.
    /// </summary>
    public void SetEmptyNote(string note)
    {
        _emptyNote.Text = note;
        _emptyNote.IsVisible = _rows.Children.Count == 0 && note.Length > 0;
    }

    /// <summary>The note shown while the panel has no rows, or nothing.</summary>
    public string EmptyNote => _emptyNote.IsVisible ? _emptyNote.Text ?? "" : "";

    /// <summary>
    /// Writes the rows. A result is written in the colour of its tone,
    /// and no cell is filled. A keyed row that is still listed stays the control
    /// it was, its cells rewritten, whatever rows come and go around
    /// it; any other is made anew.
    /// </summary>
    public void SetRows(IReadOnlyList<PanelRow> rows)
    {
        // A row leaves before the others are written, so that the rows
        // under it move up as they are: a press or a figure half typed
        // on one of them outlives the tick that closed the order above.
        var listed = new HashSet<int>();
        foreach (PanelRow row in rows)
        {
            listed.Add(row.Key);
        }

        for (int i = _rows.Children.Count - 1; i >= 0; i--)
        {
            if (_rows.Children[i] is not Line { Key: >= 0 } line || !listed.Contains(line.Key))
            {
                _rows.Children.RemoveAt(i);
            }
        }

        for (int i = 0; i < rows.Count; i++)
        {
            PanelRow row = rows[i];
            if (i < _rows.Children.Count && _rows.Children[i] is Line kept
                && row.Key >= 0 && kept.Key == row.Key && kept.Cells.Count == row.Cells.Count)
            {
                Write(kept, row);
                continue;
            }

            _rows.Children.Insert(i, Build(row));
        }

        while (_rows.Children.Count > rows.Count)
        {
            _rows.Children.RemoveAt(_rows.Children.Count - 1);
        }

        _emptyNote.IsVisible = _rows.Children.Count == 0 && !string.IsNullOrEmpty(_emptyNote.Text);
    }

    /// <summary>How many rows the panel is showing.</summary>
    public int RowCount => _rows.Children.Count;

    /// <summary>One row's glyph mark.</summary>
    public string RowGlyph(int row) => LineAt(row)?.Glyph.Text ?? "";

    /// <summary>One row's cells, in order, without the glyph.</summary>
    public IReadOnlyList<string> RowCells(int row)
    {
        var texts = new List<string>();
        if (LineAt(row) is { } line)
        {
            foreach (TextBlock cell in line.Cells)
            {
                texts.Add(cell.Text ?? "");
            }
        }

        return texts;
    }

    /// <summary>The colour one row's cell at an index is written in where it has one of its own, and otherwise nothing.</summary>
    public IBrush? CellInk(int row, int index)
        => CellBox(row, index)?.Child is TextBlock cell && cell.IsSet(TextBlock.ForegroundProperty) ? cell.Foreground : null;

    /// <summary>The box one row's cell at an index stands in: its column's share of the line.</summary>
    public Border? CellBox(int row, int index)
        => LineAt(row) is { } line && index >= 0 && index < line.Cells.Count ? line.Cells[index].Parent as Border : null;

    /// <summary>The header drawn over a column.</summary>
    public TextBlock? HeaderText(int column)
        => column >= 0 && column < _headers.Count ? ((Border)_header.Children[column]).Child as TextBlock : null;

    /// <summary>What a row says when pointed at, or nothing.</summary>
    public string RowTip(int row) => LineAt(row) is { } line ? ToolTip.GetTip(line) as string ?? "" : "";

    /// <summary>The box of a row that holds the lots its button closes, or none.</summary>
    public TextBox? CloseBox(int row) => LineAt(row)?.CloseBox;

    /// <summary>The button of a row that closes its order, or none.</summary>
    public Button? CloseButton(int row) => LineAt(row)?.CloseButton;

    private Line? LineAt(int row) => row >= 0 && row < _rows.Children.Count ? _rows.Children[row] as Line : null;

    private void WriteHeaders(IReadOnlyList<string> headers)
    {
        var written = new List<string>(headers);
        _headers.Clear();
        _headers.AddRange(written);
        _header.Children.Clear();
        _header.Margin = new Thickness(GlyphWidth, 0, 0, 0);
        for (int i = 0; i < written.Count; i++)
        {
            Border header = Seat(HeaderCell(written[i], Alignment(i)), ColumnWidth(i), 0);
            header.IsVisible = ShowsColumn(i);
            ToolTip.SetTip(header, i < _columns.Count && _columns[i].Tip.Length > 0 ? _columns[i].Tip : null);
            _header.Children.Add(header);
        }

        if (_close is not null)
        {
            _header.Children.Add(Seat(HeaderCell("Close (lots)", TextAlignment.Left), double.NaN, 0));
        }
    }

    private static TextBlock HeaderCell(string text, TextAlignment alignment) => new()
    {
        Text = text,
        TextAlignment = alignment,
        TextTrimming = TextTrimming.CharacterEllipsis,
        FontSize = Chrome.Em(0.87),
        FontWeight = FontWeight.SemiBold,
        Foreground = Chrome.Muted,
        VerticalAlignment = VerticalAlignment.Bottom,
    };

    /// <summary>
    /// A column's share of a line: the text, and half the gap to the
    /// next column on either side of it. A figure that is too long for
    /// it ends in an ellipsis, so its sign is never the part that is
    /// cut.
    /// </summary>
    private static Border Seat(TextBlock text, double width, double clear) => new()
    {
        Width = double.IsNaN(width) ? width : width - ColumnGap,
        Margin = new Thickness(ColumnGap / 2, clear),
        Child = text,
    };

    /// <summary>Figures stand against their column's right edge, so that they line up; words against its left.</summary>
    private TextAlignment Alignment(int column)
        => column < _columns.Count && _columns[column].Figures ? TextAlignment.Right : TextAlignment.Left;

    /// <summary>
    /// A column is as wide as it was given, and where it was given no
    /// width as wide as its header needs and no narrower than a price
    /// or a time.
    /// </summary>
    private double ColumnWidth(int column)
    {
        if (column < _widths.Count)
        {
            return _widths[column];
        }

        int letters = column < _headers.Count ? _headers[column].Length : 0;
        return Chrome.Em(Math.Max(6.6, letters * 0.6 + 1));
    }

    private Line Build(PanelRow row)
    {
        var line = new Line(row.Key) { Height = RowHeight };
        line.Children.Add(line.Glyph);
        for (int i = 0; i < row.Cells.Count; i++)
        {
            var cell = new TextBlock
            {
                TextAlignment = Alignment(i),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            line.Cells.Add(cell);
            Border seat = Seat(cell, ColumnWidth(i), 2);
            seat.IsVisible = ShowsColumn(i);
            line.Children.Add(seat);
        }

        if (_close is { } close && row.Key >= 0)
        {
            var box = new TextBox
            {
                Width = CloseBoxWidth,
                MinWidth = 0,
                MinHeight = 0,
                Height = RowHeight - 2,
                Margin = new Thickness(ColumnGap / 2, 0, 0, 0),
                Padding = new Thickness(Chrome.Em(0.2), 0),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(box, "Lots to close: all that is open. Type fewer to close a part of the order.");
            var button = new Button
            {
                Content = "Close",
                MinHeight = 0,
                Height = RowHeight - 2,
                Padding = new Thickness(Chrome.Em(0.3), 0),
                Margin = new Thickness(ColumnGap / 2, 0, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            ToolTip.SetTip(button, "Close the lots in the box at the price now: a buy at the bid, a sell at the ask.");
            int key = row.Key;
            button.Click += (_, _) => close(key, box.Text ?? string.Empty);
            line.CloseBox = box;
            line.CloseButton = button;
            line.Children.Add(box);
            line.Children.Add(button);
        }

        Write(line, row);
        return line;
    }

    private void Write(Line line, PanelRow row)
    {
        line.Glyph.Text = GlyphText(row.Glyph);
        for (int i = 0; i < row.Cells.Count; i++)
        {
            line.Cells[i].Text = row.Cells[i];
            if (Chrome.Toned(i < row.Tones.Count ? row.Tones[i] : FigureTone.Plain) is { } ink)
            {
                line.Cells[i].Foreground = ink;
            }
            else
            {
                line.Cells[i].ClearValue(TextBlock.ForegroundProperty);
            }
        }

        ToolTip.SetTip(line, row.Tip.Length == 0 ? null : row.Tip);

        // The box follows the lots the order has open, and not each
        // tick: what the trader is typing in it is theirs.
        if (line.CloseBox is { } box && _lotsColumn < row.Cells.Count && line.OpenLots != row.Cells[_lotsColumn])
        {
            line.OpenLots = row.Cells[_lotsColumn];
            box.Text = line.OpenLots;
        }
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

    // Gives the rows' viewer whole rows only: where a sideways scroll
    // bar takes part of a row's height, that row waits below.
    private sealed class WholeRows : Decorator
    {
        protected override Size MeasureOverride(Size availableSize)
            => base.MeasureOverride(availableSize.WithHeight(Whole(availableSize.Height)));

        protected override Size ArrangeOverride(Size finalSize)
        {
            Child?.Arrange(new Rect(0, 0, finalSize.Width, Whole(finalSize.Height)));
            return finalSize;
        }

        private static double Whole(double height) => Math.Floor(height / RowHeight) * RowHeight;
    }

    private sealed class Line : StackPanel
    {
        public Line(int key)
        {
            Key = key;
            Orientation = Orientation.Horizontal;
            Background = Brushes.Transparent;
        }

        public int Key { get; }

        public TextBlock Glyph { get; } = new() { Width = GlyphWidth, VerticalAlignment = VerticalAlignment.Center };

        public List<TextBlock> Cells { get; } = new();

        public TextBox? CloseBox { get; set; }

        public Button? CloseButton { get; set; }

        public string? OpenLots { get; set; }
    }
}
