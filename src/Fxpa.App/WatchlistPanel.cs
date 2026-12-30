using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Session;
using Path = Avalonia.Controls.Shapes.Path;

namespace Fxpa.App;

/// <summary>
/// The watchlist: one row per session symbol under the three live
/// headers, and a short muted note on where a price comes from and why
/// a row has none - the source showed bare empty columns and said
/// nothing. A row whose bid last rose shows it in green under an arrow
/// that points up, and one whose bid last fell in red under an arrow
/// that points down: the chart's own colours for a rising and a
/// falling candle. The row of the symbol on the chart is
/// marked, and a double-click on a row asks for that symbol's chart, as
/// the source's list does. The rows scroll under their headers when
/// there are more than their share of the column shows, and only whole
/// rows are shown.
/// </summary>
public sealed class WatchlistPanel : ContentControl
{
    private const int BidCell = 1;
    private const string NoPriceTip = "No history loaded, so no price. ";

    private static readonly IBrush Marked = new SolidColorBrush(Color.Parse("#E3EEFB"));
    private static readonly IBrush Rise = Chrome.Up;
    private static readonly IBrush Fall = Chrome.Down;
    private static readonly Geometry UpArrow = Geometry.Parse("M0,6 L4,0 L8,6 Z");
    private static readonly Geometry DownArrow = Geometry.Parse("M0,0 L8,0 L4,6 Z");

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
        _header.Margin = new Thickness(ArrowWidth, Chrome.Em(0.2), 0, Chrome.Em(0.1));
        _scroll.Content = _rows;

        // A list made shorter can leave the charted symbol's row cut
        // or out of sight; it is the one row that must be read.
        _scroll.SizeChanged += (_, _) => MarkedLine()?.BringIntoView();

        // The headers and the reason stay in sight; the rows between
        // them scroll in whatever height the panel is given.
        DockPanel.SetDock(_header, Dock.Top);
        DockPanel.SetDock(_reason, Dock.Bottom);
        var root = new DockPanel();
        root.Children.Add(_header);
        root.Children.Add(_reason);
        root.Children.Add(new WholeRows(_scroll, () => _rows.Children.Count == 0 ? 0 : _rows.Children[0].DesiredSize.Height));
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

    /// <summary>
    /// Shows the rows. Rows for the symbols already shown are written
    /// into the lines that are there, so a price that moves four times
    /// a second neither rebuilds the list nor loses a double-click.
    /// </summary>
    public void SetRows(IReadOnlyList<PanelRow> rows)
    {
        if (!Shows(rows))
        {
            _rows.Children.Clear();
            foreach (PanelRow row in rows)
            {
                _rows.Children.Add(Line(row));
            }
        }

        for (int i = 0; i < rows.Count; i++)
        {
            Write((StackPanel)_rows.Children[i], rows[i]);
        }

        Mark(_marked);
    }

    /// <summary>How many rows the watchlist is showing.</summary>
    public int RowCount => _rows.Children.Count;

    /// <summary>
    /// Which way a row says its bid last moved: one where it shows the
    /// rise's arrow and colour, minus one for the fall's, nothing for a
    /// row that shows neither.
    /// </summary>
    public int RowMove(int row)
    {
        if (row < 0 || row >= _rows.Children.Count)
        {
            return 0;
        }

        var line = (StackPanel)_rows.Children[row];
        Path arrow = Arrow(line);
        TextBlock[] cells = line.Children.OfType<TextBlock>().ToArray();
        if (!arrow.IsVisible || cells.Length <= BidCell)
        {
            return 0;
        }

        bool up = ReferenceEquals(arrow.Data, UpArrow) && ReferenceEquals(arrow.Fill, Rise)
                  && ReferenceEquals(cells[BidCell].Foreground, Rise);
        bool down = ReferenceEquals(arrow.Data, DownArrow) && ReferenceEquals(arrow.Fill, Fall)
                    && ReferenceEquals(cells[BidCell].Foreground, Fall);
        return up ? 1 : down ? -1 : 0;
    }

    /// <summary>One row's cells, in order.</summary>
    public IReadOnlyList<string> RowCells(int row)
    {
        var texts = new List<string>();
        if (row < 0 || row >= _rows.Children.Count)
        {
            return texts;
        }

        foreach (TextBlock cell in ((StackPanel)_rows.Children[row]).Children.OfType<TextBlock>())
        {
            texts.Add(cell.Text ?? "");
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
            if (SymbolCell(line) is not { } name)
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

    private StackPanel? MarkedLine()
    {
        foreach (Control child in _rows.Children)
        {
            if (child is StackPanel line && SymbolCell(line)?.Text == _marked)
            {
                return line;
            }
        }

        return null;
    }

    /// <summary>The symbol whose row is marked, or nothing.</summary>
    public string MarkedSymbol
    {
        get
        {
            foreach (Control child in _rows.Children)
            {
                var line = (StackPanel)child;
                if (ReferenceEquals(line.Background, Marked) && SymbolCell(line) is { } first)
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
            if (SymbolCell((StackPanel)child)?.Text == symbol)
            {
                return child;
            }
        }

        return null;
    }

    /// <summary>
    /// The honest note on the price columns - where a price comes from
    /// and why a row has none - visible where the columns are.
    /// </summary>
    public void SetEmptyReason(string reason) => _reason.Text = reason;

    public string EmptyReason => _reason.Text ?? "";

    private static double ArrowWidth => Chrome.Em(1);

    private static double ColumnWidth(int column) => column == 0 ? Chrome.Em(6) : Chrome.Em(4.2);

    private static TextBlock? SymbolCell(StackPanel line) => line.Children.OfType<TextBlock>().FirstOrDefault();

    private static Path Arrow(StackPanel line) => (Path)((Border)line.Children[0]).Child!;

    /// <summary>
    /// Whether the lines on show are those of the rows' symbols, cell
    /// for cell.
    /// </summary>
    private bool Shows(IReadOnlyList<PanelRow> rows)
    {
        if (rows.Count != _rows.Children.Count)
        {
            return false;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            TextBlock[] cells = ((StackPanel)_rows.Children[i]).Children.OfType<TextBlock>().ToArray();
            if (cells.Length != rows[i].Cells.Count || cells.Length == 0 || cells[0].Text != rows[i].Cells[0])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A row's line: the arrow's place, then a cell for each of its texts.</summary>
    private StackPanel Line(PanelRow row)
    {
        // A row answers a press anywhere along it, not on its words
        // only.
        var line = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
        line.Children.Add(new Border
        {
            Width = ArrowWidth,
            Child = new Path
            {
                Width = Chrome.Em(0.5),
                Height = Chrome.Em(0.4),
                Stretch = Stretch.Fill,
                IsVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        });
        if (row.Cells.Count > 0)
        {
            string symbol = row.Cells[0];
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
                Width = ColumnWidth(i),
                Margin = new Thickness(0, Chrome.Em(0.1), 0, Chrome.Em(0.1)),
            });
        }

        return line;
    }

    /// <summary>
    /// Writes a row's texts into its line, and its bid's last move: the
    /// watchlist's own glyph runs nought for a rise and one for a fall.
    /// </summary>
    private static void Write(StackPanel line, PanelRow row)
    {
        TextBlock[] cells = line.Children.OfType<TextBlock>().ToArray();
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i].Text = row.Cells[i];
        }

        if (cells.Length > 0)
        {
            bool priced = cells.Length > BidCell && !string.IsNullOrEmpty(cells[BidCell].Text);
            ToolTip.SetTip(line, (priced ? string.Empty : NoPriceTip) + "Double-click to chart " + cells[0].Text);
        }

        Path arrow = Arrow(line);
        IBrush? colour = row.Glyph == 0 ? Rise : row.Glyph == 1 ? Fall : null;
        arrow.IsVisible = colour is not null;
        if (colour is not null)
        {
            arrow.Data = row.Glyph == 0 ? UpArrow : DownArrow;
            arrow.Fill = colour;
        }

        if (cells.Length > BidCell)
        {
            if (colour is null)
            {
                cells[BidCell].ClearValue(TextBlock.ForegroundProperty);
            }
            else
            {
                cells[BidCell].Foreground = colour;
            }
        }
    }
}
