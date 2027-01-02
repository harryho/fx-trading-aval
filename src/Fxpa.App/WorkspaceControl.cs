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
using Fxpa.Core.Logging;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;

namespace Fxpa.App;

/// <summary>
/// The workspace, laid out as the source's main form is: a menu bar, one
/// tool row, the watchlist beside the chart, the Orders and Statistics
/// tabs under them, parted from the chart by a handle that is dragged
/// to show more orders, and a status bar. It is an adapter - every command of
/// a menu, a button or a key calls the core's editing and reading
/// surfaces, and the control owns no session arithmetic.
/// </summary>
public sealed partial class WorkspaceControl : ContentControl
{
    // There is no feed, and the trader is told where a price comes from
    // and why a row has none, where the columns are.
    private const string EmptyColumnsReason = "No live feed: prices are from history.";

    private readonly FxpaChart _chart = new();
    private readonly ChartTabs _chartTabs = new();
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
    private readonly MenuItem _dataBoxItem = new() { Header = "Data _box", ToggleType = MenuItemToggleType.CheckBox };
    private readonly MenuItem _chartShiftItem = new() { Header = "Chart _shift", ToggleType = MenuItemToggleType.CheckBox };
    private readonly MenuItem _limitViewItem = new() { Header = "_Limit view", ToggleType = MenuItemToggleType.CheckBox };
    private readonly MenuItem _autoFitItem = new() { Header = "_Auto-fit prices", ToggleType = MenuItemToggleType.CheckBox, IsChecked = true };
    private bool _summaryHeld;
    private bool _leftOut;
    private readonly MenuItem _newestBarItem = new() { Header = "Go to _newest bar" };
    private readonly MenuItem _closeChartItem = new() { Header = "_Close chart", IsEnabled = false };
    private readonly MenuItem _exportItem = new() { Header = "_Export CSV…" };
    private readonly MenuItem _logFolderItem = new() { Header = "Show _log folder" };
    private readonly MenuItem _deleteItem = new() { Header = "_Delete selected" };
    private readonly MenuItem _indicatorsItem = new() { Header = "_Indicators…" };
    private readonly MenuItem _indicatorsStandIn = new() { Header = "_Indicators…" };
    private readonly StatusRow _statusBar;
    private readonly TextBlock _hint = new();
    private readonly TextBlock _failure = new();
    private string? _settingsNotice;
    private readonly TextBlock _summary = new();
    private readonly ListBox _indicators = new();
    private readonly TextBlock _noIndicators = new();
    private readonly TextBlock _subject = new();
    private readonly StackPanel _properties = new();
    private readonly ReadingPanel _orders = new("Orders");
    private readonly ReadingPanel _statisticsPanel = new("Statistics");
    private readonly WatchlistPanel _watchlist = new();
    private readonly TabsHandle _tabsHandle = new();
    private readonly OrderRowsSplit _orderRows = new();
    private readonly SideHandle _sideHandle = new();
    private readonly SideColumnSplit _sideWidth = new();
    private readonly ColumnDefinition _sideColumn = new(new GridLength(SideColumnSplit.OwnWidth));
    private readonly List<SideSection> _sections = new();
    private int _sideWidthAtPress;
    private readonly WorkspaceEditor _editor;
    private readonly string _dataRoot;
    private readonly List<IndicatorRow> _rows = new();
    private IReadOnlyList<string> _shown = Array.Empty<string>();
    private IReadOnlyList<IndicatorProperty>? _shownProperties;
    private TopLevel? _keys;
    private bool _writing;
    private int _rowsAtPress;
    private double _chartHeightAtLeastRows;

    public WorkspaceControl()
        : this(null)
    {
    }

    public WorkspaceControl(string? dataRoot)
    {
        _dataRoot = dataRoot ?? AppContext.BaseDirectory;
        PickBarsFile = PickBarsFileOnThePlatform;
        PickExportFile = PickExportFileOnThePlatform;
        ShowFolder = ShowFolderOnThePlatform;
        _editor = new WorkspaceEditor(SessionCatalogue.Default());
        _editor.Changed += OnEditorChanged;
        _statusBar = new StatusRow(_failure, _hint, _replayStatus, _summary);

        _chart.ViewChanged += _ => SyncView();
        _chart.PaneCloseRequested += pane => _editor.ClosePane(pane);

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

        // The open charts' tabs are under the chart, where the source's
        // session buttons are; one chart alone has nothing to switch to,
        // and keeps their height.
        var charts = new Grid();
        charts.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        charts.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetRow(_chartTabs, 1);
        charts.Children.Add(_chart);
        charts.Children.Add(_chartTabs);
        _chartTabs.IsVisible = false;
        _chartTabs.Chosen += index => ShowChart(_editor.ShowTab(index));
        _chartTabs.CloseRequested += CloseTab;

        var main = new Grid();
        main.ColumnDefinitions.Add(_sideColumn);
        main.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        main.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Control side = BuildSideColumn();
        Grid.SetColumn(_sideHandle, 1);
        Grid.SetColumn(charts, 2);
        main.Children.Add(side);
        main.Children.Add(_sideHandle);
        main.Children.Add(charts);

        // The chart takes what the other bands leave. The tabs are one
        // height whatever they hold, so the chart does not jump when an
        // order is placed or a tab is chosen; only the handle over them
        // changes it.
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Control[] bands = { BuildMenu(), BuildToolRow(), main, _tabsHandle, BuildTradingTabs(), BuildStatusBar() };
        for (int band = 0; band < bands.Length; band++)
        {
            Grid.SetRow(bands[band], band);
            root.Children.Add(bands[band]);
        }

        Content = root;

        _tabsHandle.DragStarted += () => _rowsAtPress = OrderRowsShown;
        _tabsHandle.Dragged += up =>
        {
            _orderRows.DragTo(_rowsAtPress, up, _chartHeightAtLeastRows, ReadingPanel.RowStep);
            ShowOrderRows();
        };
        _tabsHandle.ResetRequested += () =>
        {
            _orderRows.Reset();
            ShowOrderRows();
        };
        _tabsHandle.Stepped += rows =>
        {
            _orderRows.Step(rows, _chartHeightAtLeastRows, ReadingPanel.RowStep);
            ShowOrderRows();
        };

        _sideHandle.DragStarted += () => _sideWidthAtPress = SideWidthShown;
        _sideHandle.Dragged += right =>
        {
            _sideWidth.DragTo(_sideWidthAtPress, right, Bounds.Width);
            ShowSideWidth();
        };
        _sideHandle.Stepped += presses =>
        {
            _sideWidth.Step(presses, Bounds.Width);
            ShowSideWidth();
        };
        _sideHandle.ResetRequested += () =>
        {
            _sideWidth.Reset();
            ShowSideWidth();
        };
        SizeChanged += (_, _) => ShowSideWidth();

        // A handle moved with the mouse leaves the keys where the trader
        // works, so Delete and End are the chart's again.
        _tabsHandle.LetGo += () => _chart.Focus();
        _sideHandle.LetGo += () => _chart.Focus();

        // The room is read from a settled layout and the rows it showed,
        // so a step of a drag never pairs the chart's old height with
        // the rows it has just asked for.
        _chart.SizeChanged += (_, _) =>
        {
            _chartHeightAtLeastRows = _chart.Bounds.Height
                                      + (OrderRowsShown - OrderRowsSplit.LeastRows) * ReadingPanel.RowStep;
            ShowOrderRows();
        };
    }

    /// <summary>
    /// The workspace's editing surface: the session, the selection and the
    /// writes. The control holds no session state of its own.
    /// </summary>
    public WorkspaceEditor Editor => _editor;

    /// <summary>The open orders, under the source's "Orders" tab.</summary>
    public ReadingPanel OrdersPanel => _orders;

    /// <summary>The closed orders, under the source's "Statistics" tab.</summary>
    public ReadingPanel StatisticsPanel => _statisticsPanel;

    /// <summary>The watchlist, the left panel beside the chart.</summary>
    public WatchlistPanel Watchlist => _watchlist;

    /// <summary>The open charts' tabs under the chart.</summary>
    public ChartTabs ChartTabs => _chartTabs;

    /// <summary>The handle between the chart and the tabs: a drag on it shows more orders, or fewer.</summary>
    public TabsHandle TabsHandle => _tabsHandle;

    /// <summary>The handle between the side column and the chart: a drag on it widens the column, or narrows it.</summary>
    public SideHandle SideHandle => _sideHandle;

    public int SideWidthShown { get; private set; } = SideColumnSplit.OwnWidth;

    public IReadOnlyList<SideSection> Sections => _sections;

    /// <summary>
    /// Gives the side column the width the trader has asked for, as far
    /// as the window has room, and tells the handle whether it has
    /// anywhere to go.
    /// </summary>
    private void ShowSideWidth()
    {
        if (Bounds.Width <= 0)
        {
            return;
        }

        _sideHandle.CanMove = SideColumnSplit.Most(Bounds.Width) > SideColumnSplit.OwnWidth;
        int width = _sideWidth.Shown(Bounds.Width);
        if (width == SideWidthShown)
        {
            return;
        }

        SideWidthShown = width;
        _sideColumn.Width = new GridLength(width);
    }

    /// <summary>How many orders each tab shows whole; more are scrolled to.</summary>
    public int OrderRowsShown { get; private set; } = OrderRowsSplit.LeastRows;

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

    public TextBlock FailureLine => _failure;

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
    /// Opens the workspace as a settings file left it: the charts open in
    /// their tabs, the one shown with what the trader put on it, and the
    /// choices the trader had made for the chart, the tabs and the ticket.
    /// A file from before the tabs charts its symbol alone.
    /// </summary>
    public AnalysisSession Open(WorkspaceSettings settings)
    {
        AnalysisSession session = _editor.Reopen(settings) ?? _editor.Bind(settings.Symbol);
        ShowChart(session);
        _editor.Take(settings);
        _orderRows.Wish(settings.OrderRows);
        ShowOrderRows();
        _sideWidth.Wish(settings.SideWidth);
        ShowSideWidth();
        foreach (SideSection section in _sections)
        {
            section.IsOpen = !settings.Shut.Contains(section.Title);
        }

        _lots.Text = settings.Lots;
        _chart.Refresh();
        return session;
    }

    public WorkspaceSettings Remembered(WorkspaceSettings settings) => Remembered(settings, out _);

    /// <summary>
    /// The note says why the lots box's text is not kept, where a new
    /// order would not be placed with it: the lots kept before stay.
    /// </summary>
    public WorkspaceSettings Remembered(WorkspaceSettings settings, out string? note)
        => _editor.Remembered(settings) with
        {
            OrderRows = _orderRows.Wished,
            SideWidth = _sideWidth.Wished,
            Shut = _sections.Where(section => !section.IsOpen).Select(section => section.Title).ToArray(),
            Lots = SettingsFile.LotsToKeep(_lots.Text, settings.Lots, out note),
        };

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

    /// <summary>
    /// What the program that shows the workspace has to say for a fault
    /// report: where its settings and its log are, and what it could not
    /// read. The diagnostics show these lines under the workspace's own.
    /// </summary>
    public List<KeyValuePair<string, string>> HostFacts { get; } = new();

    /// <summary>The run's log. The workspace writes what it opened and what failed; it reads nothing back.</summary>
    public RunLog Log { get; set; } = RunLog.None;

    /// <summary>
    /// Tells the trader of a fault nobody caught, as the charted
    /// session's last failure: in the status bar and in the diagnostics.
    /// It writes the status bar's one line and nothing else, so a fault
    /// raised by the workspace's own refresh is not raised again here.
    /// </summary>
    public void ShowFault(string kind, string detail)
    {
        if (_editor.Session is { } session)
        {
            session.RecordFailure(kind, detail);
            WriteFailure(session.Snapshot().ToldFailure);
        }
    }

    /// <summary>
    /// Why the trader's choices are not being kept, in a sentence; none
    /// while they are. The status bar tells it where no failure of the
    /// chart's is told.
    /// </summary>
    public string? SettingsNotice
    {
        get => _settingsNotice;
        set
        {
            if (_settingsNotice != value)
            {
                _settingsNotice = value;
                WriteFailure(_editor.Session?.Snapshot().ToldFailure);
            }
        }
    }

    private void WriteFailure(WorkspaceFailure? failure)
    {
        bool fault = failure?.Kind == FaultReport.Kind;
        string? line = failure is null ? _settingsNotice : fault ? FaultReport.Line(Log) : failure.Sentence;
        string? whole = failure is null ? _settingsNotice : fault ? FaultReport.Tip(failure.Detail, Log) : failure.Sentence;
        _failure.IsVisible = line is not null;
        _failure.Text = line ?? string.Empty;
        ToolTip.SetTip(_failure, whole is null ? null : whole + "\nClick for the diagnostics.");
    }

    private void OpenDiagnosticsFromTheFailure()
    {
        if (ShowDiagnostics() is null || _editor.Session is not { } session)
        {
            return;
        }

        if (session.AcknowledgeFailure())
        {
            WriteFailure(session.Snapshot().ToldFailure);
        }
    }

    public DiagnosticsDialog? ShowDiagnostics()
    {
        if (DiagnosticsBox is null && _editor.Session is { } session)
        {
            DiagnosticsBox = new DiagnosticsDialog(new WorkspaceDiagnostics(session).Publish(), HostFacts);
            DiagnosticsBox.Closed += (_, _) => DiagnosticsBox = null;
            ShowOverTheWindow(DiagnosticsBox);
        }

        return DiagnosticsBox;
    }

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
    /// Feeds the session the bundled history, or records why it has none,
    /// or why it was not fed over its replay's orders.
    /// </summary>
    private void Load(AnalysisSession session)
    {
        if (_editor.HistoryRefusal(session.Symbol) is { } why)
        {
            Log.Error($"Failed history load for {session.Symbol}: {why}");
            session.RecordFailure(WorkspaceFailure.HistoryLoad, why);
            return;
        }

        if (OfflineDataProvider.TryLoad(_dataRoot, session.Symbol, OfflineDataProvider.LoadKey, out List<Bar> bars, out string detail))
        {
            session.LoadBars(bars);
        }
        else
        {
            session.LoadBars(Array.Empty<Bar>());
            session.RecordFailure(WorkspaceFailure.DataLoad, detail);
            Log.Error($"Failed data load for {session.Symbol}: {detail}");
        }

        if (session.Bars.Count > 0)
        {
            Log.Info(string.Create(
                CultureInfo.InvariantCulture,
                $"Opened {session.Symbol} with {session.Bars.Count:N0} bars, the last at {session.Bars[session.Bars.Count - 1].Time:yyyy-MM-dd HH:mm}."));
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

        ShowChart(_editor.Bind(symbol));
    }

    /// <summary>
    /// A double-click on a watchlist row opens that symbol's chart in a
    /// tab of its own, or shows the tab it has, as a double-click on the
    /// source's price list does.
    /// </summary>
    private void OnWatchlistSymbolChosen(string name)
    {
        foreach (Symbol symbol in _editor.Symbols)
        {
            if (symbol.ToString() == name)
            {
                OpenChart(symbol);
                return;
            }
        }
    }

    /// <summary>Opens a symbol's chart in a tab of its own, or shows the tab it has.</summary>
    public AnalysisSession OpenChart(Symbol symbol)
    {
        AnalysisSession session = _editor.OpenTab(symbol);
        ShowChart(session);
        return session;
    }

    /// <summary>
    /// A chart shown that holds no bars, or is owed its history, is
    /// loaded, so a symbol with no history says so. A chart a settings
    /// file left is loaded from its file or its history, and then takes
    /// what the trader had put on it.
    /// </summary>
    private void ShowChart(AnalysisSession? session)
    {
        if (session is null)
        {
            return;
        }

        if (_editor.Held(session.Symbol) is { } held)
        {
            if (held.File is not { } file)
            {
                Load(session);
            }
            else if (!LoadFile(session, file, held.FilePeriod))
            {
                _editor.KeepFileAway(session.Symbol, file, held.FilePeriod);
                string away = $"{session.Symbol}'s chart's file {file} could not be read, so it charts the bundled history; the file is remembered and tried again at the next start.";
                Log.Info(away);
                HostFacts.Add(new KeyValuePair<string, string>("settings", away));
            }

            foreach (string note in _editor.Unpack(session))
            {
                _leftOut = true;
                Log.Info(note);
                HostFacts.Add(new KeyValuePair<string, string>("settings", note));
            }

            _chart.Refresh();
            Refresh();
        }
        else if (session is { Bars.Count: 0 } or { HistoryOwed: true })
        {
            Load(session);
        }
    }

    /// <summary>
    /// Whether a chart a settings file left could not take all it held
    /// since this was last asked: the file holds what the next save
    /// would lose.
    /// </summary>
    public bool TakeWhatWasLeftOut()
    {
        bool leftOut = _leftOut;
        _leftOut = false;
        return leftOut;
    }

    /// <summary>
    /// Closes a tab, and shows the chart that takes its place. A close
    /// refused is told in the status bar and the log.
    /// </summary>
    private void CloseTab(int index)
    {
        if (_editor.CloseRefusal(index) is { } why)
        {
            string detail = _editor.TabTitle(index) + " was not closed: " + why;
            Log.Error("Failed chart close: " + detail);
            _editor.Session?.RecordFailure(WorkspaceFailure.ChartClose, detail);
            Refresh();
            return;
        }

        if (_editor.CloseTab(index))
        {
            ShowChart(_editor.Session);
        }
    }

    /// <summary>The tabs as the workspace has them, and the commands that close one.</summary>
    private void ShowTabs()
    {
        int count = _editor.Tabs.Count;
        var titles = new string[count];
        var tips = new string[count];
        for (int i = 0; i < count; i++)
        {
            titles[i] = _editor.TabTitle(i);
            tips[i] = TabTip(i, titles[i]);
        }

        _chartTabs.Show(titles, tips, _editor.ActiveTab);
        _chartTabs.IsVisible = count > 1;
        _closeChartItem.IsEnabled = _editor.CanCloseTab;
    }

    private void OnPeriodChosen()
    {
        if (_offering || _periods.SelectedItem is not Interval interval)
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
        ShowTabs();

        WriteFailure(snapshot.ToldFailure);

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

        OfferPeriods();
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
        _summaryHeld = !_editor.AutoFitPrices;
        _summary.Text = snapshot.Symbol + " · " + Intervals.Label(snapshot.Period) + " · "
                        + snapshot.Bars.ToString("N0", CultureInfo.InvariantCulture)
                        + (snapshot.Bars == 1 ? " bar" : " bars")
                        + (_summaryHeld ? " · scale fixed" : string.Empty);
    }

    /// <summary>
    /// Re-projects the panels for the bound session: its orders under
    /// the two tabs, and the watchlist over the catalogue with the price
    /// each session has.
    /// </summary>
    private void UpdateReadingPanels()
    {
        AnalysisSession? session = _editor.Session;
        if (session is null)
        {
            return;
        }

        SyncTrading();
        WriteWatchlist();
        _watchlist.SetEmptyReason(EmptyColumnsReason);
        _watchlist.Mark(session.Symbol.ToString());
    }

    private void WriteWatchlist()
    {
        _watchlist.SetRows(_editor.Watchlist);
        _sections[WatchlistSection].Count = _watchlist.RowCount;
    }
}
