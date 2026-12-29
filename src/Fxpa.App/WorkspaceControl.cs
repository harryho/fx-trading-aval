using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The workspace, laid out as the source's main form is: a menu bar, one
/// tool row, the watchlist beside the chart, the Orders and Statistics
/// tabs under them and a status bar. It is an adapter - every command of
/// a menu, a button or a key calls the core's editing and reading
/// surfaces, and the control owns no session arithmetic.
/// </summary>
public sealed partial class WorkspaceControl : ContentControl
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

    // There is no feed, and the trader is told where a price comes from
    // and why a row has none, where the columns are.
    private const string EmptyColumnsReason = "No live feed: prices are from history.";

    // Nothing in the app writes a signal yet, and the two panels say so
    // rather than show bare headers.
    private const string NoSignalsNote = "Nothing yet: this version places no orders.";

    private readonly FxpaChart _chart = new();
    private readonly Menu _menu = new();
    private readonly ComboBox _sessions = new();
    private readonly ComboBox _periods = new();
    private readonly Button _add = new();
    private readonly Button _indicatorsButton = new();
    private readonly Button _zoomIn = new();
    private readonly Button _zoomOut = new();
    private readonly Button _fit = new();
    private readonly Button _more = new();
    private readonly ToggleButton _cursor = new();
    private readonly ToggleButton _crosshair = new();
    private readonly Dictionary<DrawingKind, ToggleButton> _tools = new();
    private readonly Dictionary<DrawingKind, MenuItem> _toolItems = new();
    private readonly Dictionary<string, MenuItem> _schemeItems = new();
    private readonly Dictionary<Interval, MenuItem> _periodItems = new();
    private readonly MenuItem _cursorItem = new() { Header = "_Cursor", ToggleType = MenuItemToggleType.CheckBox };
    private readonly MenuItem _crosshairItem = new() { Header = "_Crosshair", ToggleType = MenuItemToggleType.CheckBox };
    private readonly MenuItem _deleteItem = new() { Header = "_Delete selected" };
    private readonly MenuItem _indicatorsItem = new() { Header = "_Indicators…" };
    private readonly MenuItem _indicatorsStandIn = new() { Header = "_Indicators…" };
    private readonly StatusRow _statusBar;
    private readonly TextBlock _hint = new();
    private readonly TextBlock _failure = new();
    private readonly TextBlock _summary = new();
    private readonly ListBox _indicators = new();
    private readonly TextBlock _noIndicators = new();
    private readonly TextBlock _subject = new();
    private readonly StackPanel _properties = new();
    private readonly SignalBoard _board;
    private readonly SignalsPanelModel _signals;
    private readonly StatisticsPanelModel _statistics;
    private readonly ReadingPanel _orders = new("Orders");
    private readonly ReadingPanel _statisticsPanel = new("Statistics");
    private readonly WatchlistPanel _watchlist = new();
    private readonly WorkspaceEditor _editor;
    private readonly string _dataRoot;
    private readonly List<IndicatorRow> _rows = new();
    private IReadOnlyList<string> _shown = Array.Empty<string>();
    private IReadOnlyList<IndicatorProperty>? _shownProperties;
    private TopLevel? _keys;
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
        _statusBar = new StatusRow(_failure, _hint, _replayStatus, _summary);

        _chart.ViewChanged += _ => SyncView();
        _chart.PaneCloseRequested += pane => _editor.ClosePane(pane);

        _orders.SetHeaders(OrdersHeaders);
        _orders.SetEmptyNote(NoSignalsNote);
        _statisticsPanel.SetHeaders(StatisticsHeaders);
        _statisticsPanel.SetEmptyNote(NoSignalsNote);
        _watchlist.SetHeaders(WatchlistModel.Headers);
        _watchlist.SymbolChosen += OnWatchlistSymbolChosen;

        // A pressed tool is the accent colour from edge to edge, so the
        // armed one cannot be mistaken for its neighbours.
        Styles.Add(new Style(x => x.OfType<ToggleButton>().Class("tool").Class(":checked").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, Chrome.Accent),
                new Setter(ContentPresenter.BorderBrushProperty, Chrome.Accent),
            },
        });

        var tabs = new TabControl { Padding = new Thickness(0) };
        tabs.Items.Add(Tab(_orders));
        tabs.Items.Add(Tab(_statisticsPanel));

        var main = new Grid();
        main.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Chrome.Em(17))));
        main.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Control side = BuildSideColumn();
        Grid.SetColumn(_chart, 1);
        main.Children.Add(side);
        main.Children.Add(_chart);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Control[] bands = { BuildMenu(), BuildToolRow(), main, tabs, BuildStatusBar() };
        for (int band = 0; band < bands.Length; band++)
        {
            Grid.SetRow(bands[band], band);
            root.Children.Add(bands[band]);
        }

        Content = root;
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

    /// <summary>The watchlist, the left panel beside the chart.</summary>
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
    /// What the property surface is showing, as its heading says it.
    /// </summary>
    public string PropertiesSubject => _subject.Text ?? string.Empty;

    /// <summary>
    /// The chart the session is drawn on: the price series and the
    /// indicators' overlays.
    /// </summary>
    public FxpaChart Chart => _chart;

    /// <summary>The menu bar: File, View, Chart, Tools and Help.</summary>
    public Menu MenuBar => _menu;

    /// <summary>
    /// The side column's button that opens the indicator picker.
    /// </summary>
    public Button AddButton => _add;

    /// <summary>The tool row's button that opens the indicator picker.</summary>
    public Button IndicatorsButton => _indicatorsButton;

    public Button ZoomInButton => _zoomIn;

    public Button ZoomOutButton => _zoomOut;

    public Button FitButton => _fit;

    /// <summary>
    /// The tool row's last button, shown only in a window too narrow
    /// for every tool: it opens a menu of the tools that have left the
    /// row.
    /// </summary>
    public Button MoreToolsButton => _more;

    public ToggleButton CrosshairButton => _crosshair;

    public ComboBox SessionChooser => _sessions;

    public ComboBox PeriodChooser => _periods;

    public ToggleButton ToolButton(DrawingKind kind) => _tools[kind];

    /// <summary>
    /// The cursor's button: pressed in exactly while no drawing tool is
    /// armed.
    /// </summary>
    public ToggleButton CursorButton => _cursor;

    /// <summary>The indicator picker while it is open, or none.</summary>
    public IndicatorDialog? IndicatorPickerDialog { get; private set; }

    /// <summary>The About dialog while it is open, or none.</summary>
    public AboutDialog? AboutBox { get; private set; }

    /// <summary>The diagnostics dialog while it is open, or none.</summary>
    public DiagnosticsDialog? DiagnosticsBox { get; private set; }

    /// <summary>The next step, as the status bar says it.</summary>
    public string HintText => _hint.Text ?? string.Empty;

    /// <summary>
    /// The failure the status bar shows, or nothing while the session has
    /// recorded none.
    /// </summary>
    public string FailureText => _failure.IsVisible ? _failure.Text ?? string.Empty : string.Empty;

    /// <summary>
    /// The status bar's right side: the symbol, the period and how many
    /// bars are drawn. Nothing while it has given way to the replay's
    /// cell in a bar too narrow for both.
    /// </summary>
    public string SummaryText => _summary.IsVisible ? _summary.Text ?? string.Empty : string.Empty;

    /// <summary>
    /// The workspace's diagnostics as one line: the session, its bars and
    /// indicators, the scheme in force, the last failure, the armed
    /// drawing tool and the drawing counts. It is on no surface the
    /// trader works on; the diagnostics dialog shows the same lines.
    /// </summary>
    public string DiagnosticsText
        => _editor.Session is { } session ? new WorkspaceDiagnostics(session).Publish().DescribeOnOneLine() : string.Empty;

    /// <summary>
    /// Opens the catalogue's session for the symbol and feeds it the
    /// bundled history through the provider chain. A failed load leaves
    /// the session with no bars and records the failure on that session -
    /// the honest state, with no stale chart and no synthetic fallback.
    /// </summary>
    public AnalysisSession Open(Symbol symbol)
    {
        AnalysisSession session = _editor.Bind(symbol);
        Load(session);
        return session;
    }

    /// <summary>
    /// Opens the indicator picker over the workspace's window; the answer
    /// is the open picker, or none where there is no session with bars to
    /// add to.
    /// </summary>
    public IndicatorDialog? ShowIndicatorPicker()
    {
        if (IndicatorPickerDialog is not null)
        {
            return IndicatorPickerDialog;
        }

        if (_editor.Session is not { Bars.Count: > 0 })
        {
            return null;
        }

        var dialog = new IndicatorDialog(_editor);
        dialog.Closed += (_, _) =>
        {
            IndicatorPickerDialog = null;

            // A failed add announces nothing, and its failure is owed to
            // the status bar all the same.
            Refresh();
            _chart.Focus();
        };
        IndicatorPickerDialog = dialog;
        ShowOverTheWindow(dialog);
        return dialog;
    }

    public AboutDialog ShowAbout()
    {
        if (AboutBox is null)
        {
            AboutBox = new AboutDialog();
            AboutBox.Closed += (_, _) => AboutBox = null;
            ShowOverTheWindow(AboutBox);
        }

        return AboutBox;
    }

    public DiagnosticsDialog? ShowDiagnostics()
    {
        if (DiagnosticsBox is null && _editor.Session is { } session)
        {
            DiagnosticsBox = new DiagnosticsDialog(new WorkspaceDiagnostics(session).Publish());
            DiagnosticsBox.Closed += (_, _) => DiagnosticsBox = null;
            ShowOverTheWindow(DiagnosticsBox);
        }

        return DiagnosticsBox;
    }

    private static TabItem Tab(ReadingPanel panel) => new()
    {
        Header = panel.Caption,
        Content = panel,
        FontSize = Chrome.FontSize,
        Padding = new Thickness(Chrome.Em(0.8), Chrome.Em(0.2)),
        MinHeight = 0,
    };

    private void ShowOverTheWindow(Window dialog)
    {
        if (TopLevel.GetTopLevel(this) is Window { IsVisible: true } owner)
        {
            _ = dialog.ShowDialog(owner);
        }
        else
        {
            dialog.Show();
        }
    }

    /// <summary>
    /// Feeds the session the bundled history, or records why it has none.
    /// </summary>
    private void Load(AnalysisSession session)
    {
        if (OfflineDataProvider.TryLoad(_dataRoot, session.Symbol, OfflineDataProvider.LoadKey, out List<Bar> bars, out string detail))
        {
            session.LoadBars(bars);
        }
        else
        {
            session.LoadBars(Array.Empty<Bar>());
            session.RecordFailure("failed data load", detail);
        }

        _chart.Refresh();
        Refresh();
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

    /// <summary>
    /// The trader's choice of a symbol. A session that holds no bars is
    /// loaded as it is opened, so a symbol with no history says so and
    /// is not left a blank chart.
    /// </summary>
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

        AnalysisSession session = _editor.Bind(symbol);
        if (session.Bars.Count == 0)
        {
            Load(session);
        }
    }

    /// <summary>
    /// A double-click on a watchlist row shows that symbol's session, as
    /// the tool row's picker does.
    /// </summary>
    private void OnWatchlistSymbolChosen(string name)
    {
        foreach (Symbol symbol in _editor.Symbols)
        {
            if (symbol.ToString() == name)
            {
                _sessions.SelectedItem = symbol;
                return;
            }
        }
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

    private void Refresh()
    {
        AnalysisSession? session = _editor.Session;
        if (session is null)
        {
            return;
        }

        WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(session).Publish();

        WriteSummary(snapshot);

        WorkspaceFailure? failure = snapshot.LastFailure;
        _failure.IsVisible = failure is not null;
        _failure.Text = failure?.Sentence ?? string.Empty;
        ToolTip.SetTip(_failure, failure is null ? null : _failure.Text);

        _statusBar.ShareWithAFailure(failure is not null);

        SyncTools();
        SyncView();
        SyncReplay();

        bool bars = snapshot.Bars > 0;
        _add.IsEnabled = bars;
        _indicatorsButton.IsEnabled = bars;
        _indicatorsItem.IsEnabled = bars;
        _indicatorsStandIn.IsEnabled = bars;

        ApplyList();

        if (_sessions.SelectedItem is not Symbol chosen || chosen != session.Symbol)
        {
            _sessions.SelectedItem = session.Symbol;
        }

        if (_periods.SelectedItem is not Interval period || period != _editor.Period)
        {
            _periods.SelectedItem = _editor.Period;
        }

        foreach (KeyValuePair<Interval, MenuItem> item in _periodItems)
        {
            item.Value.IsChecked = item.Key == _editor.Period;
        }

        BuildPropertyRows();
        UpdateReadingPanels();
    }

    private void WriteSummary(WorkspaceSnapshot snapshot)
    {
        _summary.Text = snapshot.Symbol + " · " + Intervals.Label(snapshot.Period) + " · "
                        + snapshot.Bars.ToString("N0", CultureInfo.InvariantCulture)
                        + (snapshot.Bars == 1 ? " bar" : " bars");
    }

    /// <summary>
    /// Re-projects all three panels for the bound session: both signal
    /// panels from the one filtered set, the watchlist over the catalogue
    /// with the price each session has. The store has no writer in
    /// production, so the two signal panels show zero rows.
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
        _watchlist.SetRows(_editor.Watchlist);
        _watchlist.SetEmptyReason(EmptyColumnsReason);
        _watchlist.Mark(session.Symbol.ToString());
    }
}
