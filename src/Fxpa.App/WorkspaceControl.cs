using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The workspace: the session it holds, the indicators on it, the
/// property surface, the chart they are drawn on and the three reading
/// panels beside them. It is an adapter - it calls the core's editing
/// and reading surfaces and owns no session arithmetic.
/// </summary>
public sealed class WorkspaceControl : ContentControl
{
    // The two panels' headers, in the source's order. The values land
    // under them positionally, which is the source's own misalignment
    // kept: on the orders list the text lands under "Open Time" and the
    // time under "Buy/Sell", the reverse of the statistics list's
    // middle order.
    private static readonly string[] OrdersHeaders =
    {
        "Symbol",
        "Open Price",
        "Open Time",
        "Buy/Sell",
        "Close Time",
        "Close Price",
        "Profit",
    };

    private static readonly string[] StatisticsHeaders =
    {
        "Symbol",
        "Open Price",
        "Buy/Sell",
        "Open Time",
        "Close Time",
        "Close Price",
        "Profit/Loss (Point)",
        "",
    };

    // The price columns are never filled: there is no feed, and the
    // trader is told so where the columns are.
    private const string EmptyColumnsReason =
        "No live feed - these columns fill only from a live server, "
        + "and this app runs on offline history.";

    // The six tools, in the source's order. The source's buttons are
    // images: the segment's tooltip and the last two's are its own
    // wording, and it gives the three lines between them none, so those
    // three name their tool in the rewrite's words. Each tip goes on to
    // say how the tool is used.
    private static readonly (DrawingKind Kind, string Caption, string Tip)[] Tools =
    {
        (DrawingKind.Segment, "Segment", "Draw Line Segment: click the start point, then the end point."),
        (DrawingKind.Line, "Line", "Draw Line: click two points the line runs through."),
        (DrawingKind.HorizontalLine, "H-Line", "Draw Horizontal Line: click the price level."),
        (DrawingKind.VerticalLine, "V-Line", "Draw Vertical Line: click the bar."),
        (DrawingKind.FibonacciRetracement, "Fib", "Fibonacci Retracement: click where the move starts, then where it ends."),
        (DrawingKind.Text, "Text", "Text: click where the note goes, type it, then press Enter."),
    };

    private const string CursorTip =
        "Cursor: click a drawing to select it (Control+click selects more), drag it to move it, "
        + "Delete removes it. Drag the chart to pan.";

    private const string HowToCancelTip =
        "\nEsc, a right click on the chart or a second click on this button cancels and returns to the Cursor. "
        + "Hold Shift on the click that places it to keep the tool for another.";

    private const string ChooserPrompt = "Choose an indicator";

    // The side column's width leaves the chart its 320 pixels inside the
    // smallest window the workspace is measured in.
    private const double SideColumnWidth = 288;

    private readonly FxpaChart _chart = new();
    private readonly ComboBox _sessions = new();
    private readonly ComboBox _periods = new();
    private readonly ComboBox _picker = new();
    private readonly Button _add = new() { Content = "Add" };
    private readonly Button _remove = new() { Content = "Remove" };
    private readonly ToggleButton _cursor = new() { Content = "Cursor" };
    private readonly Dictionary<DrawingKind, ToggleButton> _tools = new();
    private readonly TextBlock _hint = new();
    private readonly ListBox _indicators = new();
    private readonly StackPanel _properties = new();
    private readonly TextBlock _session = new();
    private readonly TextBlock _readout = new();
    private readonly SignalBoard _board;
    private readonly SignalsPanelModel _signals;
    private readonly StatisticsPanelModel _statistics;
    private readonly WatchlistModel _watchlistModel = new();
    private readonly ReadingPanel _orders = new("Orders");
    private readonly ReadingPanel _statisticsPanel = new("Statistics");
    private readonly WatchlistPanel _watchlist = new();
    private readonly WorkspaceEditor _editor;
    private readonly string _dataRoot;
    private IReadOnlyList<string> _shown = Array.Empty<string>();
    private IReadOnlyList<IndicatorProperty>? _shownProperties;
    private bool _writing;

    public WorkspaceControl()
        : this(new SignalBoard(), null)
    {
    }

    public WorkspaceControl(SignalBoard board)
        : this(board, null)
    {
    }

    public WorkspaceControl(SignalBoard board, string? dataRoot)
    {
        _board = board;
        _dataRoot = dataRoot ?? AppContext.BaseDirectory;
        _signals = new SignalsPanelModel(board);
        _statistics = new StatisticsPanelModel(board);
        _editor = new WorkspaceEditor(SessionCatalogue.Default());
        _editor.Changed += OnEditorChanged;

        _sessions.ItemsSource = _editor.Symbols;
        _sessions.SelectionChanged += (_, _) => OnSessionChosen();

        _periods.ItemsSource = WorkspaceEditor.Periods;
        _periods.SelectionChanged += (_, _) => OnPeriodChosen();

        _picker.ItemsSource = IndicatorPicker.Names;
        _picker.PlaceholderText = ChooserPrompt;
        _picker.SelectionChanged += (_, _) => _editor.ChooseType(_picker.SelectedItem as string);
        SyncChooser();

        _add.Click += (_, _) => AddSelected();
        _remove.Click += (_, _) => RemoveSelected();

        _indicators.SelectionChanged += (_, _) => OnIndicatorChosen();
        _indicators.AddHandler(PointerPressedEvent, OnIndicatorRowPressed, RoutingStrategies.Tunnel);

        _orders.SetHeaders(OrdersHeaders);
        _statisticsPanel.SetHeaders(StatisticsHeaders);
        _watchlist.SetHeaders(WatchlistModel.Headers);

        var panel = new Grid { Margin = new Thickness(8) };
        panel.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SideColumnWidth)));
        panel.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        panel.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        panel.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var pick = new Grid();
        pick.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        pick.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        pick.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(_picker, 0);
        Grid.SetColumn(_add, 1);
        Grid.SetColumn(_remove, 2);
        pick.Children.Add(_picker);
        pick.Children.Add(_add);
        pick.Children.Add(_remove);

        _sessions.HorizontalAlignment = HorizontalAlignment.Stretch;
        _periods.HorizontalAlignment = HorizontalAlignment.Stretch;
        _picker.HorizontalAlignment = HorizontalAlignment.Stretch;
        _readout.TextWrapping = TextWrapping.Wrap;

        // The side column holds every control but the chart's own, so the
        // chart has the whole height the reading panels leave: the
        // source's chart fills its panel under one tool row. The watchlist
        // sits under the session selector, the source's own left panel.
        var side = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        side.Children.Add(_session);
        side.Children.Add(_sessions);
        side.Children.Add(_periods);
        side.Children.Add(pick);
        side.Children.Add(_indicators);
        side.Children.Add(_properties);
        side.Children.Add(_readout);
        side.Children.Add(_watchlist);

        var left = new ScrollViewer
        {
            Content = side,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        // One compact tool row above the chart, the source's own place
        // for its drawing tools. The cursor comes first and is the one
        // pressed in whenever no drawing tool is.
        var toolButtons = new StackPanel { Orientation = Orientation.Horizontal };
        ToolTip.SetTip(_cursor, CursorTip);
        _cursor.Margin = new Thickness(0, 0, 6, 0);
        _cursor.Click += (_, _) => ChooseCursor();
        toolButtons.Children.Add(_cursor);
        foreach ((DrawingKind kind, string caption, string tip) in Tools)
        {
            var tool = new ToggleButton { Content = caption };
            ToolTip.SetTip(tool, tip + HowToCancelTip);
            tool.Click += (_, _) => ChooseTool(kind);
            _tools.Add(kind, tool);
            toolButtons.Children.Add(tool);
        }

        // The next step is said beside the tools, in the row they already
        // take, so the chart gives up no height for it.
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(12, 0, 0, 0);
        _hint.TextTrimming = TextTrimming.CharacterEllipsis;
        var toolRow = new Grid();
        toolRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        toolRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Grid.SetColumn(toolButtons, 0);
        Grid.SetColumn(_hint, 1);
        toolRow.Children.Add(toolButtons);
        toolRow.Children.Add(_hint);

        // Escape puts an armed tool down wherever in the workspace the
        // keys happen to be.
        AddHandler(KeyDownEvent, OnKeyDownAnywhere, RoutingStrategies.Bubble);

        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        right.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        Grid.SetRow(toolRow, 0);
        Grid.SetRow(_chart, 1);
        right.Children.Add(toolRow);
        right.Children.Add(_chart);

        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = _orders.Caption, Content = _orders });
        tabs.Items.Add(new TabItem { Header = _statisticsPanel.Caption, Content = _statisticsPanel });

        Grid.SetColumn(left, 0);
        Grid.SetRow(left, 0);
        Grid.SetColumn(right, 1);
        Grid.SetRow(right, 0);
        Grid.SetColumnSpan(tabs, 2);
        Grid.SetRow(tabs, 1);
        panel.Children.Add(left);
        panel.Children.Add(right);
        panel.Children.Add(tabs);

        Content = panel;
    }

    /// <summary>
    /// The workspace's editing surface: the session, the selection and the
    /// writes. The control holds no session state of its own.
    /// </summary>
    public WorkspaceEditor Editor => _editor;

    /// <summary>The signals panel, the source's "Orders" tab.</summary>
    public ReadingPanel OrdersPanel => _orders;

    /// <summary>The statistics panel, the source's "Statistics" tab.</summary>
    public ReadingPanel StatisticsPanel => _statisticsPanel;

    /// <summary>The watchlist, the left panel beside the selector.</summary>
    public WatchlistPanel Watchlist => _watchlist;

    /// <summary>
    /// The indicator list: the rows the trader picks an indicator from.
    /// </summary>
    public ListBox IndicatorList => _indicators;

    /// <summary>
    /// The property rows: one row per property of the surface's subject.
    /// </summary>
    public StackPanel PropertyRows => _properties;

    /// <summary>
    /// The chart the session is drawn on: the price series and the
    /// indicators' overlays.
    /// </summary>
    public FxpaChart Chart => _chart;

    public Button AddButton => _add;

    public ComboBox IndicatorChooser => _picker;

    public ComboBox PeriodChooser => _periods;

    public ToggleButton ToolButton(DrawingKind kind) => _tools[kind];

    /// <summary>
    /// The cursor's button: pressed in exactly while no drawing tool is
    /// armed.
    /// </summary>
    public ToggleButton CursorButton => _cursor;

    /// <summary>The next step, as the tool row says it.</summary>
    public string HintText => _hint.Text ?? string.Empty;

    /// <summary>
    /// The workspace's own status line: the scheme in force, the last
    /// failure, the armed drawing tool and the drawing counts, in the
    /// trader's language. It is the honest state made visible when a load
    /// fails or a tool is refused.
    /// </summary>
    public string StatusText => _readout.Text ?? string.Empty;

    /// <summary>
    /// Opens the catalogue's session for the symbol and feeds it the
    /// bundled history through the provider chain. A failed load leaves
    /// the session with no bars and records the failure on that session -
    /// the honest state, with no stale chart and no synthetic fallback.
    /// </summary>
    public AnalysisSession Open(Symbol symbol)
    {
        AnalysisSession session = _editor.Bind(symbol);
        if (OfflineDataProvider.TryLoad(_dataRoot, symbol, OfflineDataProvider.LoadKey, out List<Bar> bars, out string detail))
        {
            session.LoadBars(bars);
        }
        else
        {
            session.LoadBars(Array.Empty<Bar>());
            session.RecordFailure("failed data load", detail);
        }

        Refresh();
        return session;
    }

    private void OnEditorChanged(WorkspaceEditor editor)
    {
        if (!ReferenceEquals(_chart.Session, editor.Session))
        {
            _chart.Session = editor.Session;
        }
        else
        {
            // The session's own state changed and the session did not
            // announce it: the chart reads the binding again.
            _chart.Refresh();
        }

        Refresh();
    }

    private void OnSessionChosen()
    {
        if (_sessions.SelectedItem is not Symbol symbol)
        {
            return;
        }

        if (_editor.Session?.Symbol == symbol)
        {
            return;
        }

        _editor.Bind(symbol);
    }

    private void OnPeriodChosen()
    {
        if (_periods.SelectedItem is not Interval interval)
        {
            return;
        }

        if (_editor.Period == interval)
        {
            return;
        }

        _editor.ChoosePeriod(interval);
    }

    private void OnIndicatorChosen()
    {
        if (_writing)
        {
            // The workspace's own write is not the trader's pick.
            return;
        }

        int index = _indicators.SelectedIndex;
        if (index == _editor.SelectedIndex)
        {
            return;
        }

        _editor.Select(index);
    }

    /// <summary>
    /// A press on the row that is already the selected one changes no
    /// selection, so the list reports nothing for it. It is the trader's
    /// choice of that indicator all the same, and takes the property
    /// surface back from a selected drawing.
    /// </summary>
    private void OnIndicatorRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_indicators).Properties.IsLeftButtonPressed
            || e.Source is not Visual source
            || source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { } row)
        {
            return;
        }

        int pressed = _indicators.IndexFromContainer(row);
        if (pressed >= 0 && pressed == _editor.SelectedIndex)
        {
            _editor.Select(pressed);
        }
    }

    private void AddSelected()
    {
        try
        {
            _editor.AddChosen();
        }
        catch (Exception)
        {
            // The core records the failure; the workspace keeps its head.
        }
    }

    private void RemoveSelected() => _editor.RemoveSelected();

    private void ChooseTool(DrawingKind kind)
    {
        _editor.ChooseTool(kind);

        // Escape and Delete are the chart's keys.
        _chart.Focus();

        // The buttons show the session's armed tool, not the last click:
        // a refused tool must not stay pressed in.
        SyncTools();
    }

    private void ChooseCursor()
    {
        _editor.ChooseCursor();
        _chart.Focus();
        SyncTools();
    }

    private void OnKeyDownAnywhere(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _editor.ArmedTool is null)
        {
            return;
        }

        _editor.ChooseCursor();
        e.Handled = true;
    }

    private void SyncTools()
    {
        DrawingKind? armed = _editor.ArmedTool;
        Press(_cursor, armed is null);
        foreach (KeyValuePair<DrawingKind, ToggleButton> tool in _tools)
        {
            Press(tool.Value, tool.Key == armed);
        }

        _hint.Text = _editor.ToolHint;
        _hint.FontWeight = armed is null ? FontWeight.Normal : FontWeight.SemiBold;
    }

    private static void Press(ToggleButton button, bool pressed)
    {
        button.IsChecked = pressed;

        // The theme darkens a pressed button and leaves its caption dark.
        if (pressed)
        {
            button.Foreground = Brushes.White;
        }
        else
        {
            button.ClearValue(ForegroundProperty);
        }
    }

    /// <summary>
    /// The chooser shows the type the editing surface holds as chosen, and
    /// Add is live only while an add would add something.
    /// </summary>
    private void SyncChooser()
    {
        if (!Equals(_picker.SelectedItem, _editor.ChosenType))
        {
            _picker.SelectedItem = _editor.ChosenType;
        }

        _add.IsEnabled = _editor.CanAdd;
    }

    private void Refresh()
    {
        AnalysisSession? session = _editor.Session;
        if (session is null)
        {
            return;
        }

        WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(session).Publish();

        _session.Text = snapshot.Symbol + " · " + snapshot.Period;
        _readout.Text = "scheme: " + snapshot.Scheme + " · last failure: " + snapshot.LastFailureText
                        + " · tool: " + snapshot.ArmedToolText
                        + " · drawings: " + snapshot.Drawings + " (" + snapshot.SelectedDrawings + " selected)";

        SyncTools();
        SyncChooser();

        ApplyList(_editor.IndicatorNames);

        if (_sessions.SelectedItem is not Symbol chosen || chosen != session.Symbol)
        {
            _sessions.SelectedItem = session.Symbol;
        }

        if (_periods.SelectedItem is not Interval period || period != _editor.Period)
        {
            _periods.SelectedItem = _editor.Period;
        }

        BuildPropertyRows();
        UpdateReadingPanels();
    }

    /// <summary>
    /// Re-projects all three panels for the bound session: both signal
    /// panels from the one filtered set, the watchlist over the catalogue.
    /// The store has no writer in production, so the panels show zero
    /// rows and the watchlist's price columns carry their reason.
    /// </summary>
    private void UpdateReadingPanels()
    {
        AnalysisSession? session = _editor.Session;
        if (session is null)
        {
            return;
        }

        _orders.SetRows(_signals.RowsFor(session.Symbol));
        _statisticsPanel.SetRows(_statistics.RowsFor(session.Symbol));
        _watchlist.SetRows(_watchlistModel.Rows(SessionCatalogue.DataBearingSymbols));
        _watchlist.SetEmptyReason(EmptyColumnsReason);
    }

    /// <summary>
    /// Writes the indicator list and the row it has selected. The list is
    /// written only when its names changed, and neither write reaches the
    /// selection handler: the handler acts on the trader's pick, not on the
    /// workspace's own write. Replacing the list's source clears the
    /// selection and restores it, and the handler would read both of those
    /// transient states as the trader's choice.
    /// </summary>
    private void ApplyList(IReadOnlyList<string> names)
    {
        _writing = true;
        try
        {
            if (!SameNames(names))
            {
                _shown = names;
                _indicators.ItemsSource = names;
            }

            if (_indicators.SelectedIndex != _editor.SelectedIndex)
            {
                _indicators.SelectedIndex = _editor.SelectedIndex;
            }
        }
        finally
        {
            _writing = false;
        }
    }

    /// <summary>Whether the list already shows these names.</summary>
    private bool SameNames(IReadOnlyList<string> names)
    {
        if (_shown.Count != names.Count)
        {
            return false;
        }

        for (int i = 0; i < names.Count; i++)
        {
            if (_shown[i] != names[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Builds one row per property of the surface's subject - the selected
    /// indicator, or the one selected drawing: a number field for a
    /// number, a drop-down for the moving-average type, a text field for a
    /// colour or a wording, and plain text for a value that is only shown.
    /// The rewrite's own control shapes; the source's pen picker has no
    /// portable equivalent. The rows are built when the subject changes,
    /// so a change under the trader's cursor does not replace the control
    /// they are typing in.
    /// </summary>
    private void BuildPropertyRows()
    {
        IReadOnlyList<IndicatorProperty> properties = _editor.Properties;
        if (ReferenceEquals(properties, _shownProperties))
        {
            return;
        }

        _shownProperties = properties;
        _properties.Children.Clear();

        for (int index = 0; index < properties.Count; index++)
        {
            IndicatorProperty property = properties[index];
            int captured = index;

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = property.Label + ": " });

            if (property.Kind == IndicatorPropertyKind.ReadOnly)
            {
                row.Children.Add(new TextBlock { Text = property.Value as string ?? string.Empty });
            }
            else if (property.Kind == IndicatorPropertyKind.Number)
            {
                var box = new NumericUpDown
                {
                    Minimum = decimal.MinValue,
                    Maximum = decimal.MaxValue,
                    Value = ToDecimal(property.Value),
                };
                box.ValueChanged += (_, _) => WriteProperty(properties, captured, box.Value);
                row.Children.Add(box);
            }
            else if (property.Kind == IndicatorPropertyKind.MovingAverageType)
            {
                var box = new ComboBox();
                foreach (object choice in property.Choices)
                {
                    box.Items.Add(choice);
                }

                box.SelectedItem = property.Value;
                box.SelectionChanged += (_, _) => WriteProperty(properties, captured, box.SelectedItem);
                row.Children.Add(box);
            }
            else
            {
                var box = new TextBox { Text = property.Value as string ?? string.Empty };
                box.TextChanged += (_, _) => WriteProperty(properties, captured, box.Text);
                row.Children.Add(box);
            }

            _properties.Children.Add(row);
        }
    }

    /// <summary>
    /// Writes one property of the surface's subject - the selected
    /// indicator, or the one selected drawing. A row left behind by a
    /// changed subject does not write: its event may arrive after the
    /// subject changed, and the row the trader was typing in is not the
    /// subject's any more.
    /// </summary>
    private void WriteProperty(IReadOnlyList<IndicatorProperty> built, int index, object? value)
    {
        if (!ReferenceEquals(built, _editor.Properties))
        {
            return;
        }

        _editor.WriteProperty(index, value);
    }

    private static decimal? ToDecimal(object? value)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
