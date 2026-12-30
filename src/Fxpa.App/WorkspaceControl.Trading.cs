using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Fxpa.Core;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;

namespace Fxpa.App;

/// <summary>
/// The trading surface under the chart: the ticket and the open orders
/// on the first tab, the run's figures and the closed orders on the
/// second, and beside the tabs' captions the one line that says what
/// the last act on an order did. Every act calls the editing surface,
/// and every word and figure shown is read from the core.
/// </summary>
public sealed partial class WorkspaceControl
{
    // The handle over the tabs has its seven pixels from the captions
    // and the strip under them, so the tabs with three rows are as high
    // as they were without it and the chart loses nothing.
    private const double CaptionClear = 1;
    private static readonly double StripHeight = Math.Round(Chrome.Em(2)) - 3;

    // Two lines of the smaller letters stand in the strip, above its rule.
    private static readonly double StackedFontSize = Chrome.Em(0.8);
    private static readonly double StackedLineHeight = (StripHeight - 1) / 2;

    private const string LotsTip = "Volume in lots, from 0.01 to 100. One lot is 100,000 of the base currency.";

    private const string StopLossTip =
        "Stop loss, a price: the order closes when the price falls to it (a buy) or rises to it (a sell). "
        + "Leave it empty for none.";

    private const string TakeProfitTip =
        "Take profit, a price: the order closes when the price rises to it (a buy) or falls to it (a sell). "
        + "Leave it empty for none.";

    private readonly TextBox _lots = TicketBox(3.8, LotsTip);
    private readonly TextBox _stopLoss = TicketBox(5, StopLossTip);
    private readonly TextBox _takeProfit = TicketBox(5, TakeProfitTip);
    private readonly Button _sell = new();
    private readonly Button _buy = new();
    private readonly TextBlock _sellPrice = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _buyPrice = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _openTotal = new();
    private readonly Run _openTotalLabel = new();
    private readonly Run _openTotalFigure = new();
    private readonly Run _openRealisedLabel = new();
    private readonly Run _openRealisedFigure = new();
    private readonly TextBlock _tradeNote = new();
    private readonly TextBlock _runSummary = new();
    private TabItem? _ordersTab;
    private TabItem? _statisticsTab;
    private Symbol? _ticketSymbol;

    /// <summary>The ticket's volume, in lots.</summary>
    public TextBox TicketLots => _lots;

    public TextBox TicketStopLoss => _stopLoss;

    public TextBox TicketTakeProfit => _takeProfit;

    /// <summary>Sells the ticket's volume at the bid.</summary>
    public Button SellButton => _sell;

    /// <summary>Buys the ticket's volume at the ask.</summary>
    public Button BuyButton => _buy;

    /// <summary>The price the Sell button shows, or nothing while there is none to sell at.</summary>
    public string SellPriceText => _sellPrice.Text ?? string.Empty;

    public string BuyPriceText => _buyPrice.Text ?? string.Empty;

    /// <summary>The line beside the tabs' captions: the last act on an order, or what to do next.</summary>
    public string TradeNoteText => _tradeNote.Text ?? string.Empty;

    /// <summary>Whether that line is written as a refusal.</summary>
    public bool TradeNoteIsARefusal => ReferenceEquals(_tradeNote.Foreground, Chrome.Warning);

    /// <summary>What the open orders would add if closed now, at the ticket's end; nothing while none is open.</summary>
    public string OpenTotalText => _openTotal.Inlines?.Text ?? string.Empty;

    /// <summary>The colour that total's figure is written in where it has one of its own, and otherwise nothing.</summary>
    public IBrush? OpenTotalInk
        => _openTotalFigure.IsSet(TextElement.ForegroundProperty) ? _openTotalFigure.Foreground : null;

    /// <summary>The colour of what the open orders' closed parts have made, where it has one of its own.</summary>
    public IBrush? OpenRealisedInk
        => _openRealisedFigure.IsSet(TextElement.ForegroundProperty) ? _openRealisedFigure.Foreground : null;

    /// <summary>The run's figures over the closed orders, or nothing while the run has no order.</summary>
    public string RunSummaryText => _runSummary.IsVisible ? _runSummary.Text ?? string.Empty : string.Empty;

    public string OrdersTabCaption => _ordersTab?.Header as string ?? string.Empty;

    public string StatisticsTabCaption => _statisticsTab?.Header as string ?? string.Empty;

    /// <summary>Shows the second tab, as a click on its caption does.</summary>
    public TabItem StatisticsTab => _statisticsTab!;

    public TabItem OrdersTab => _ordersTab!;

    private static TextBox TicketBox(double ems, string tip)
    {
        var box = new TextBox
        {
            Width = Chrome.Em(ems),
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(Chrome.Em(0.3), Chrome.Em(0.1)),
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(box, tip);
        return box;
    }

    private static TextBlock TicketLabel(string text) => new()
    {
        Text = text,
        Foreground = Chrome.Muted,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(Chrome.Em(0.6), 0, Chrome.Em(0.3), 0),
    };

    /// <summary>
    /// A ticket button's face: the arrow the chart marks the order
    /// with, in the chart's own colour for that way, then the word and
    /// the price it fills at.
    /// </summary>
    private static void DressTicketButton(Button button, string glyph, IBrush colour, string word, TextBlock price, string tip)
    {
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Chrome.Em(0.35) };
        face.Children.Add(new TextBlock { Text = glyph, Foreground = colour });
        face.Children.Add(new TextBlock { Text = word, FontWeight = FontWeight.SemiBold });
        face.Children.Add(price);
        button.Content = face;
        button.MinHeight = 0;
        button.MinWidth = Chrome.Em(8);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.Padding = new Thickness(Chrome.Em(0.5), Chrome.Em(0.15));
        button.Margin = new Thickness(Chrome.Em(0.4), 0, 0, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(button, tip);
        ToolTip.SetShowOnDisabled(button, true);
    }

    private Control BuildTradingTabs()
    {
        _lots.Text = OrderTicket.DefaultVolume;
        _stopLoss.Watermark = "none";
        _takeProfit.Watermark = "none";
        DressTicketButton(
            _sell, "\u25BC", Chrome.Down, "Sell", _sellPrice,
            "Sell the lots at the bid, now. It needs a replay under way: an order fills at the replay's price.");
        DressTicketButton(
            _buy, "\u25B2", Chrome.Up, "Buy", _buyPrice,
            "Buy the lots at the ask, now. It needs a replay under way: an order fills at the replay's price.");
        _sell.Click += (_, _) => Place(OrderSide.Sell);
        _buy.Click += (_, _) => Place(OrderSide.Buy);

        var ticket = new StackPanel { Orientation = Orientation.Horizontal };
        TextBlock lots = TicketLabel("Lots");
        lots.Margin = new Thickness(0, 0, Chrome.Em(0.3), 0);
        ticket.Children.Add(lots);
        ticket.Children.Add(_lots);
        ticket.Children.Add(TicketLabel("S/L"));
        ticket.Children.Add(_stopLoss);
        ticket.Children.Add(TicketLabel("T/P"));
        ticket.Children.Add(_takeProfit);
        ticket.Children.Add(_sell);
        ticket.Children.Add(_buy);

        _openTotal.Inlines = new InlineCollection
        {
            _openTotalLabel, _openTotalFigure, _openRealisedLabel, _openRealisedFigure,
        };
        _openTotal.VerticalAlignment = VerticalAlignment.Center;
        _openTotal.TextTrimming = TextTrimming.CharacterEllipsis;
        _openTotal.Margin = new Thickness(Chrome.Em(0.9), 0, 0, 0);
        _openTotal.SizeChanged += (_, _) => FitOpenTotal();
        var ticketRow = new Grid();
        ticketRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        ticketRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Grid.SetColumn(_openTotal, 1);
        ticketRow.Children.Add(ticket);
        ticketRow.Children.Add(_openTotal);

        _orders.SetColumns(OrderTables.OpenColumns);
        _orders.SetEmptyNote(OrderTables.NoOpenOrders);
        _orders.EnableClosing(OrderTables.OpenLotsColumn, Close);
        _orders.Height = ReadingPanel.HeightFor(OrderRowsShown);
        _statisticsPanel.SetColumns(OrderTables.ClosedColumns);
        _statisticsPanel.SetEmptyNote(OrderTables.NoClosedOrders);
        _statisticsPanel.FitColumns(OrderTables.ClosedShown);
        _statisticsPanel.Height = ReadingPanel.HeightFor(OrderRowsShown);

        _runSummary.FontWeight = FontWeight.SemiBold;
        _runSummary.TextTrimming = TextTrimming.CharacterEllipsis;

        _ordersTab = Tab(_orders, Strip(ticketRow));
        _statisticsTab = Tab(_statisticsPanel, Strip(_runSummary));
        var tabs = new TabControl { Padding = new Thickness(0) };
        tabs.Items.Add(_ordersTab);
        tabs.Items.Add(_statisticsTab);

        // The theme writes a tab's caption in a grey fainter than the
        // chrome's muted text, the chosen one too. A caption is read as
        // any other word is, and the chosen one stands out by its weight.
        foreach (TabItem tab in new[] { _ordersTab, _statisticsTab })
        {
            tab[!ForegroundProperty] = this[!ForegroundProperty];
        }

        tabs.Styles.Add(new Style(tab => tab.OfType<TabItem>().Class(":selected"))
        {
            Setters = { new Setter(FontWeightProperty, FontWeight.SemiBold) },
        });

        // The note stands in the tab strip, right of the two captions,
        // so it is read whichever tab is shown and costs no row.
        _tradeNote.VerticalAlignment = VerticalAlignment.Top;
        _tradeNote.TextTrimming = TextTrimming.CharacterEllipsis;
        _tradeNote.Margin = new Thickness(Chrome.Em(17), Chrome.Em(0.1), Chrome.Em(0.6), 0);

        var band = new Panel();
        band.Children.Add(tabs);
        band.Children.Add(_tradeNote);
        _editor.OrdersChanged += _ =>
        {
            SyncTrading();

            // An order placed or closed between two ticks is marked on
            // the chart at once, and not at the next tick.
            _chart.Refresh();
        };
        return band;
    }

    /// <summary>
    /// Gives both tabs the rows the trader has dragged to, as far as the
    /// window has room for them, and tells the handle whether it has
    /// anywhere to go.
    /// </summary>
    private void ShowOrderRows()
    {
        _tabsHandle.CanMove = OrderRowsSplit.Most(_chartHeightAtLeastRows, ReadingPanel.RowStep) > OrderRowsSplit.LeastRows;
        int rows = _orderRows.Shown(_chartHeightAtLeastRows, ReadingPanel.RowStep);
        if (rows == OrderRowsShown)
        {
            return;
        }

        OrderRowsShown = rows;
        _orders.Height = ReadingPanel.HeightFor(rows);
        _statisticsPanel.Height = ReadingPanel.HeightFor(rows);
    }

    /// <summary>
    /// The strip over a tab's table: the ticket on the first, the run's
    /// figures on the second. Both are one height, so the tabs are too.
    /// </summary>
    private static Border Strip(Control child)
    {
        child.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            Background = Chrome.Bar,
            BorderBrush = Chrome.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(Chrome.Em(0.5), 0),
            Height = StripHeight,
            Child = child,
        };
    }

    private static TabItem Tab(ReadingPanel panel, Control strip)
    {
        var body = new DockPanel();
        DockPanel.SetDock(strip, Dock.Top);
        body.Children.Add(strip);
        body.Children.Add(panel);
        return new TabItem
        {
            Header = panel.Caption,
            Content = body,
            FontSize = Chrome.FontSize,
            Padding = new Thickness(Chrome.Em(0.8), CaptionClear),
            MinHeight = 0,
        };
    }

    /// <summary>
    /// Writes the two figures side by side where the strip has room for
    /// both, and one above the other in smaller letters where it has
    /// not: the smallest window shows both whole, and the strip is no
    /// higher for it.
    /// </summary>
    private void FitOpenTotal()
    {
        string realised = _openRealisedFigure.Text ?? string.Empty;
        string sideBySide = " \u00B7 " + OrderTables.OpenRealisedLabel + " ";
        var line = new FormattedText(
            _openTotalLabel.Text + _openTotalFigure.Text + sideBySide + realised,
            CultureInfo.CurrentCulture,
            _openTotal.FlowDirection,
            new Typeface(_openTotal.FontFamily, _openTotal.FontStyle, _openTotal.FontWeight),
            Chrome.FontSize,
            null);
        bool stacked = realised.Length > 0 && Math.Ceiling(line.WidthIncludingTrailingWhitespace) > _openTotal.Bounds.Width;
        _openRealisedLabel.Text = realised.Length == 0
            ? string.Empty
            : stacked ? "\n" + OrderTables.OpenRealisedLabel + " " : sideBySide;
        if (stacked)
        {
            _openTotal.FontSize = StackedFontSize;
            _openTotal.LineHeight = StackedLineHeight;
        }
        else
        {
            _openTotal.ClearValue(TextBlock.FontSizeProperty);
            _openTotal.ClearValue(TextBlock.LineHeightProperty);
        }
    }

    private static void Tone(Run figure, string written)
    {
        if (Chrome.Toned(TradeText.Tone(written)) is { } ink)
        {
            figure.Foreground = ink;
        }
        else
        {
            figure.ClearValue(TextElement.ForegroundProperty);
        }
    }

    private void Place(OrderSide side)
    {
        // An order's levels are that order's: a price left in the box
        // would stand behind the next order as if it had been chosen
        // for it. A refused ticket keeps what was typed, to be put right.
        if (_editor.PlaceOrder(side, _lots.Text, _stopLoss.Text, _takeProfit.Text))
        {
            _stopLoss.Text = string.Empty;
            _takeProfit.Text = string.Empty;
        }

        // A key pressed next is the chart's, and not a second order.
        _chart.Focus();
    }

    private void Close(int ticket, string volume)
    {
        _editor.CloseOrder(ticket, volume);
        _chart.Focus();
    }

    /// <summary>
    /// Writes the trading surface from the session: the prices on the
    /// two buttons, both tables, the captions' counts, the run's figures
    /// and the note. It runs on every tick of a replay.
    /// </summary>
    private void SyncTrading()
    {
        AnalysisSession? session = _editor.Session;
        if (session is null || _ordersTab is null || _statisticsTab is null)
        {
            return;
        }

        // A level is a price of one symbol and means nothing on the
        // next; the lots are the trader's size and stay.
        if (_ticketSymbol is { } last && last != session.Symbol)
        {
            _stopLoss.Text = string.Empty;
            _takeProfit.Text = string.Empty;
        }

        _ticketSymbol = session.Symbol;

        Quote? quote = session.Replay.IsActive ? session.Quote : null;
        _sell.IsEnabled = quote is not null;
        _buy.IsEnabled = quote is not null;
        _sellPrice.Text = quote is { } bid ? TradeText.Price(session.Symbol, bid.Bid) : string.Empty;
        _buyPrice.Text = quote is { } ask ? TradeText.Price(session.Symbol, ask.Ask) : string.Empty;

        _orders.SetRows(OrderTables.Open(session));
        _statisticsPanel.SetRows(OrderTables.Closed(session));
        _ordersTab.Header = OrderTables.OpenCaption(session);
        _statisticsTab.Header = OrderTables.ClosedCaption(session);
        string total = OrderTables.OpenTotalFigure(session);
        _openTotalLabel.Text = total.Length == 0 ? string.Empty : OrderTables.OpenTotalLabel + " ";
        _openTotalFigure.Text = total;
        Tone(_openTotalFigure, total);

        string realised = OrderTables.OpenRealisedFigure(session);
        _openRealisedFigure.Text = realised;
        Tone(_openRealisedFigure, realised);
        FitOpenTotal();

        ToolTip.SetTip(
            _openTotal,
            total.Length == 0
                ? null
                : OrderTables.OpenTotalLabel + " " + total + ": what closing every open order now would add to the run."
                  + (realised.Length == 0
                      ? string.Empty
                      : " " + OrderTables.OpenRealisedLabel + " " + realised
                        + ": what the parts already closed out of these orders have made; it is in the run's net."));
        _runSummary.IsVisible = session.Orders.Orders.Count > 0;
        _runSummary.Text = OrderTables.Summary(session);

        TradeNote note = session.TradeNote;
        _tradeNote.Text = note.Text;
        if (note.Kind == TradeNoteKind.Done)
        {
            _tradeNote.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            _tradeNote.Foreground = note.Kind == TradeNoteKind.Refused ? Chrome.Warning : Chrome.Muted;
        }

        _tradeNote.FontWeight = note.Kind == TradeNoteKind.Hint ? FontWeight.Normal : FontWeight.SemiBold;
        ToolTip.SetTip(_tradeNote, note.Text);
    }
}
