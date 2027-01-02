using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The workspace's commands: the menu bar, the tool row, the status bar
/// and the keys, each of which calls what the chart's own menu or the
/// editing surface already does.
/// </summary>
public sealed partial class WorkspaceControl
{
    // The six tools, in the source's order. The source's buttons are
    // images: the segment's tooltip and the last two's are its own
    // wording, and it gives the three lines between them none, so those
    // three name their tool in the rewrite's words.
    private static readonly (DrawingKind Kind, string Icon, string Name, string Use)[] Tools =
    {
        (DrawingKind.Segment, ToolIcons.Segment, "Draw Line Segment", "click the start point, then the end point."),
        (DrawingKind.Line, ToolIcons.Line, "Draw Line", "click two points the line runs through."),
        (DrawingKind.HorizontalLine, ToolIcons.HorizontalLine, "Draw Horizontal Line", "click the price level."),
        (DrawingKind.VerticalLine, ToolIcons.VerticalLine, "Draw Vertical Line", "click the bar."),
        (DrawingKind.FibonacciRetracement, ToolIcons.Fibonacci, "Fibonacci Retracement", "click where the move starts, then where it ends."),
        (DrawingKind.Text, ToolIcons.Text, "Text", "click where the note goes, type it, then press Enter."),
    };

    private const string CursorTip =
        "Cursor (Esc): click a drawing to select it (Control+click selects more), drag it to move it, "
        + "Delete removes it. Drag the chart to pan.";

    private const string HowToCancelTip =
        "\nEsc, a right click on the chart or a second click on this button cancels and returns to the Cursor. "
        + "Hold Shift on the click that places it to keep the tool for another.";

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The shortcuts answer wherever in the window the keys happen to
        // be, and with nothing focused at all.
        _keys = TopLevel.GetTopLevel(this);
        _keys?.AddHandler(KeyDownEvent, OnKeyDownAnywhere, RoutingStrategies.Bubble);

        // Tab with Control moves between the charts before the keyboard's
        // own navigation takes it as a move between controls.
        _keys?.AddHandler(KeyDownEvent, OnChartKeys, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _keys?.RemoveHandler(KeyDownEvent, OnKeyDownAnywhere);
        _keys?.RemoveHandler(KeyDownEvent, OnChartKeys);
        _keys = null;

        // A window that has gone has no one watching its replay, and its
        // clock must not go on ticking.
        _editor.PauseReplay();
        base.OnDetachedFromVisualTree(e);
    }

    private Control BuildMenu()
    {
        var newChart = new MenuItem { Header = "_New chart" };
        foreach (Symbol symbol in _editor.Symbols)
        {
            var item = new MenuItem { Header = symbol.ToString() };
            item.Click += (_, _) => OpenChart(symbol);
            newChart.Items.Add(item);
        }

        ToolTip.SetTip(newChart, "Opens a symbol's chart in a tab of its own, or shows the tab it has. A double-click on a watchlist row does the same.");
        _closeChartItem.InputGesture = new KeyGesture(Key.F4, KeyModifiers.Control);
        _closeChartItem.Click += (_, _) => CloseChart();
        var exit = new MenuItem { Header = "E_xit" };
        exit.Click += (_, _) => (TopLevel.GetTopLevel(this) as Window)?.Close();
        var openCsv = new MenuItem { Header = "_Open CSV…", InputGesture = new KeyGesture(Key.O, KeyModifiers.Control) };
        openCsv.Click += (_, _) => _ = OpenCsvAsync();
        ToolTip.SetTip(openCsv, "Charts bars from a CSV file, for the symbol and the period you say they are.");
        _exportItem.Click += (_, _) => _ = ExportCsvAsync();
        ToolTip.SetTip(_exportItem, "Writes the bars the chart shows, at its period, to a CSV file.");
        var file = new MenuItem { Header = "_File" };
        file.Items.Add(newChart);
        file.Items.Add(_closeChartItem);
        file.Items.Add(new Separator());
        file.Items.Add(openCsv);
        file.Items.Add(_exportItem);
        file.Items.Add(new Separator());
        file.Items.Add(exit);

        // The no-op member is left to the chart's own menu, where the
        // source has it: here it would be an item that does nothing.
        var scheme = new MenuItem { Header = "_" + ChartContextMenu.SchemeItem };
        foreach (string name in Enum.GetNames<AppearanceScheme>())
        {
            if (name == nameof(AppearanceScheme.Custom))
            {
                continue;
            }

            var item = new MenuItem { Header = ReadoutText.Words(name), ToggleType = MenuItemToggleType.CheckBox };
            item.Click += (_, _) => _chart.RunScheme(name);
            _schemeItems.Add(name, item);
            scheme.Items.Add(item);
        }

        _crosshairItem.Click += (_, _) => _chart.RunMenu(ChartContextMenu.CrossHairItem);
        var diagnostics = new MenuItem { Header = "_Diagnostics…" };
        diagnostics.Click += (_, _) => ShowDiagnostics();
        var view = new MenuItem { Header = "_View" };
        view.Items.Add(scheme);
        view.Items.Add(_crosshairItem);
        _dataBoxItem.Click += (_, _) => _editor.ToggleDataBox();
        ToolTip.SetTip(
            _dataBoxItem,
            "While the crosshair is on, reads the bar under it in a box in the corner of the pane: its time, the price at the pointer, its four prices and every indicator's values.");
        view.Items.Add(_dataBoxItem);
        view.Items.Add(new Separator());
        view.Items.Add(diagnostics);

        var period = new MenuItem { Header = "_Period" };
        foreach (Interval interval in WorkspaceEditor.Periods)
        {
            var item = new MenuItem { Header = Intervals.Label(interval), ToggleType = MenuItemToggleType.CheckBox };
            item.Click += (_, _) => _editor.ChoosePeriod(interval);
            _periodItems.Add(interval, item);
            period.Items.Add(item);
        }

        _indicatorsItem.Click += (_, _) => ShowIndicatorPicker();
        var chart = new MenuItem { Header = "_Chart" };
        chart.Items.Add(ChartItem("Zoom _In", ChartContextMenu.ZoomInItem, new KeyGesture(Key.OemPlus, KeyModifiers.Control)));
        chart.Items.Add(ChartItem("Zoom _Out", ChartContextMenu.ZoomOutItem, new KeyGesture(Key.OemMinus, KeyModifiers.Control)));
        chart.Items.Add(ChartItem("_Fit screen", ChartContextMenu.FitScreenItem, new KeyGesture(Key.D0, KeyModifiers.Control)));
        _autoFitItem.Click += (_, _) => _editor.ToggleAutoFitPrices();
        ToolTip.SetTip(
            _autoFitItem,
            "Fits the prices to the bars in view after every move. Shift and the wheel zoom the prices by hand and hold them there; this, Fit screen or End fits them again.");
        chart.Items.Add(_autoFitItem);
        chart.SubmenuOpened += (_, _) => _autoFitItem.IsChecked = _editor.AutoFitPrices;
        _newestBarItem.InputGesture = new KeyGesture(Key.End);
        _newestBarItem.Click += (_, _) => GoToNewestBar();
        ToolTip.SetTip(_newestBarItem, "Brings the newest bar back into view. A replay's chart follows its newest bar again from there.");
        chart.Items.Add(_newestBarItem);
        chart.Items.Add(new Separator());
        chart.Items.Add(period);
        chart.Items.Add(_indicatorsItem);
        chart.Items.Add(new Separator());
        chart.Items.Add(BuildReplayMenu());
        _chartShiftItem.Click += (_, _) => _editor.ToggleChartShift();
        ToolTip.SetTip(_chartShiftItem, "Keeps room right of the newest bar, so it is not at the chart's very edge.");
        chart.Items.Add(_chartShiftItem);
        _limitViewItem.Click += (_, _) => _editor.ToggleLimitView();
        ToolTip.SetTip(
            _limitViewItem,
            "Stops a drag and the wheel at the oldest and the newest bar. Off, the chart moves past them; a drag with Ctrl held always does.");
        chart.Items.Add(_limitViewItem);

        _cursorItem.InputGesture = new KeyGesture(Key.Escape);
        _cursorItem.Click += (_, _) => ChooseCursor();
        var tools = new MenuItem { Header = "_Tools" };
        tools.Items.Add(_cursorItem);
        for (int i = 0; i < Tools.Length; i++)
        {
            DrawingKind kind = Tools[i].Kind;
            var item = new MenuItem
            {
                Header = DrawingKinds.Name(kind),
                ToggleType = MenuItemToggleType.CheckBox,
                InputGesture = new KeyGesture(Key.D1 + i, KeyModifiers.Alt),
            };
            item.Click += (_, _) => ChooseTool(kind);
            _toolItems.Add(kind, item);
            tools.Items.Add(item);
        }

        _deleteItem.InputGesture = new KeyGesture(Key.Delete);
        _deleteItem.Click += (_, _) => _editor.DeleteSelectedDrawings();
        tools.Items.Add(new Separator());
        tools.Items.Add(_deleteItem);

        var about = new MenuItem { Header = "_About FXPA" };
        about.Click += (_, _) => ShowAbout();
        _logFolderItem.Click += (_, _) => _ = ShowLogFolderAsync();
        ToolTip.SetTip(_logFolderItem, "Opens the folder that holds this run's log and the runs' before it.");
        var help = new MenuItem { Header = "_Help" };
        help.Items.Add(_logFolderItem);
        help.Items.Add(new Separator());
        help.Items.Add(about);
        help.SubmenuOpened += (_, _) => _logFolderItem.IsEnabled = Log.FilePath is not null;

        _menu.Items.Add(file);
        _menu.Items.Add(view);
        _menu.Items.Add(chart);
        _menu.Items.Add(tools);
        _menu.Items.Add(help);
        // As in desktop programs, the menu bar is reached by Alt and F10
        // and not by Tab, and the keys it took go back to the chart when
        // it closes, so no heading is left marked.
        KeyboardNavigation.SetTabNavigation(_menu, KeyboardNavigationMode.None);
        foreach (MenuItem top in _menu.Items.OfType<MenuItem>())
        {
            KeyboardNavigation.SetIsTabStop(top, false);
        }

        _menu.Closed += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused
                && (ReferenceEquals(focused, _menu) || focused.FindAncestorOfType<Menu>() is not null))
            {
                _chart.Focus();
            }
        };

        return new Border
        {
            Background = Chrome.Bar,
            Child = _menu,
        };
    }

    /// <summary>F10 takes the keys to the menu bar, on File, as Alt does.</summary>
    private void OpenTheMenuBar()
    {
        if (_menu.Items.OfType<MenuItem>().FirstOrDefault() is not { } file)
        {
            return;
        }

        file.Focus(NavigationMethod.Directional);
        _menu.Open();
        file.IsSelected = true;
    }

    /// <summary>
    /// Opens the folder the run's log is in, in the platform's file
    /// browser. Where it cannot, the diagnostics say where the log is.
    /// </summary>
    public async Task ShowLogFolderAsync()
    {
        if (Log.FilePath is not { } file || Path.GetDirectoryName(file) is not { } folder)
        {
            return;
        }

        bool shown;
        try
        {
            shown = await ShowFolder(folder);
        }
        catch (Exception failure) when (failure is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Error("The log folder could not be opened: " + failure.Message);
            shown = false;
        }

        if (!shown)
        {
            ShowDiagnostics();
        }
    }

    /// <summary>
    /// Shows a folder in the platform's file browser; the answer is
    /// whether it could. The platform's own launcher, unless something
    /// else is given.
    /// </summary>
    public Func<string, Task<bool>> ShowFolder { get; set; }

    private async Task<bool> ShowFolderOnThePlatform(string folder)
        => TopLevel.GetTopLevel(this)?.Launcher is { } launcher && await launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));

    /// <summary>
    /// Ctrl+Tab and Ctrl+Shift+Tab show the next chart and the one
    /// before; Ctrl+F4 closes the one shown, Ctrl+O opens a CSV file,
    /// and F10 takes the keys to the menu bar.
    /// </summary>
    private void OnChartKeys(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.None && !_menu.IsOpen)
        {
            OpenTheMenuBar();
            e.Handled = true;
            return;
        }

        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return;
        }

        if (e.Key == Key.Tab)
        {
            ShowChart(_editor.ShowNextTab(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1));
            e.Handled = true;
        }
        else if (e.Key == Key.F4 && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            CloseChart();
            e.Handled = true;
        }
        else if (e.Key == Key.O && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _ = OpenCsvAsync();
            e.Handled = true;
        }
    }

    private void CloseChart()
    {
        if (_editor.ActiveTab >= 0)
        {
            CloseTab(_editor.ActiveTab);
        }
    }

    private MenuItem ChartItem(string header, string command, KeyGesture gesture)
    {
        var item = new MenuItem { Header = header, InputGesture = gesture };
        item.Click += (_, _) => _chart.RunMenu(command);
        return item;
    }

    /// <summary>
    /// One tool row under the menu, the source's own place for its
    /// tools: the two pickers, the cursor and the crosshair, the six
    /// drawing tools, the zooms, the indicators and the replay. In a
    /// window too narrow for all of them the indicators' button gives
    /// way first and the zooms next: the side column opens the picker
    /// as well, and the wheel and the keys zoom. The replay stays.
    /// </summary>
    private Control BuildToolRow()
    {
        _sessions.ItemsSource = _editor.Symbols;
        _sessions.Width = Chrome.Em(7.5);
        _sessions.VerticalAlignment = VerticalAlignment.Center;
        _sessions.SelectionChanged += (_, _) => OnSessionChosen();
        ToolTip.SetTip(_sessions, "Symbol");

        _periods.ItemsSource = WorkspaceEditor.Periods;
        _periods.ItemTemplate = new FuncDataTemplate<Interval>(
            (interval, _) => new TextBlock { Text = Intervals.Label(interval) });
        _periods.Width = Chrome.Em(5);
        _periods.Margin = new Thickness(Chrome.Em(0.3), 0, 0, 0);
        _periods.VerticalAlignment = VerticalAlignment.Center;
        _periods.SelectionChanged += (_, _) => OnPeriodChosen();
        ToolTip.SetTip(_periods, "Period");

        Dress(_more, ToolIcons.More, "More tools: the ones this window is too narrow to show.");
        _more.Margin = new Thickness(Chrome.Em(0.3), 0, 1, 0);
        var row = new ToolRow(_more);
        row.Children.Add(_sessions);
        row.Children.Add(_periods);
        row.Children.Add(Chrome.Separator());

        // The cursor comes before the drawing tools and is the one
        // pressed in whenever none of them is.
        Dress(_cursor, ToolIcons.Cursor, CursorTip, solid: true);
        _cursor.Click += (_, _) => ChooseCursor();
        row.Children.Add(_cursor);

        Dress(_crosshair, ToolIcons.Crosshair,
            "Crosshair: lines that follow the pointer over the chart. A double-click on the chart switches it too.");
        _crosshair.Click += (_, _) => _chart.RunMenu(ChartContextMenu.CrossHairItem);
        row.Children.Add(_crosshair);
        row.Children.Add(Chrome.Separator());

        for (int i = 0; i < Tools.Length; i++)
        {
            (DrawingKind kind, string icon, string name, string use) = Tools[i];
            var tool = new ToggleButton();
            Dress(tool, icon, name + " (Alt+" + (i + 1) + "): " + use + HowToCancelTip);
            tool.Click += (_, _) => ChooseTool(kind);
            _tools.Add(kind, tool);
            row.Children.Add(tool);
        }

        Control zoomsRule = Chrome.Separator();
        row.Children.Add(zoomsRule);
        Dress(_zoomIn, ToolIcons.ZoomIn, "Zoom In (Ctrl++)");
        _zoomIn.Click += (_, _) => _chart.RunMenu(ChartContextMenu.ZoomInItem);
        Dress(_zoomOut, ToolIcons.ZoomOut, "Zoom Out (Ctrl+-)");
        _zoomOut.Click += (_, _) => _chart.RunMenu(ChartContextMenu.ZoomOutItem);
        Dress(_fit, ToolIcons.Fit, "Fit screen (Ctrl+0)");
        _fit.Click += (_, _) => _chart.RunMenu(ChartContextMenu.FitScreenItem);
        row.Children.Add(_zoomIn);
        row.Children.Add(_zoomOut);
        row.Children.Add(_fit);
        Control indicatorsRule = Chrome.Separator();
        row.Children.Add(indicatorsRule);

        var caption = new StackPanel { Orientation = Orientation.Horizontal };
        caption.Children.Add(ToolIcons.For(_indicatorsButton, ToolIcons.Indicators));
        caption.Children.Add(new TextBlock
        {
            Text = "Indicators…",
            Margin = new Thickness(Chrome.Em(0.4), 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        _indicatorsButton.Content = caption;
        _indicatorsButton.Height = Chrome.Em(2.1);
        _indicatorsButton.Padding = new Thickness(Chrome.Em(0.6), 0);
        _indicatorsButton.Background = Brushes.Transparent;
        _indicatorsButton.BorderThickness = new Thickness(0);
        _indicatorsButton.VerticalContentAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(_indicatorsButton, "Add an indicator: search every indicator by name.");
        _indicatorsButton.Click += (_, _) => ShowIndicatorPicker();
        row.Children.Add(_indicatorsButton);
        AddReplayTools(row);
        row.Children.Add(_more);

        _indicatorsStandIn.Click += (_, _) => ShowIndicatorPicker();
        row.GivesWay(new[] { indicatorsRule, _indicatorsButton }, _indicatorsStandIn);
        row.GivesWay(
            new[] { zoomsRule, _zoomIn, _zoomOut, _fit },
            ChartItem("Zoom _In", ChartContextMenu.ZoomInItem, new KeyGesture(Key.OemPlus, KeyModifiers.Control)),
            ChartItem("Zoom _Out", ChartContextMenu.ZoomOutItem, new KeyGesture(Key.OemMinus, KeyModifiers.Control)),
            ChartItem("_Fit screen", ChartContextMenu.FitScreenItem, new KeyGesture(Key.D0, KeyModifiers.Control)));

        return new Border
        {
            Background = Chrome.Bar,
            BorderBrush = Chrome.Line,
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(Chrome.Em(0.4), Chrome.Em(0.2)),
            Child = row,
        };
    }

    /// <summary>
    /// Gives a tool row button its icon, its tip and its square face.
    /// </summary>
    private static void Dress(Button button, string icon, string tip, bool solid = false)
    {
        button.Classes.Add("tool");
        button.Content = ToolIcons.For(button, icon, solid);
        button.Width = Chrome.Em(2.1);
        button.Height = Chrome.Em(2.1);
        button.Padding = new Thickness(0);
        button.Margin = new Thickness(1, 0);
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(button, tip);
    }

    /// <summary>
    /// The status bar: the last failure, only while the session has one
    /// to tell, and a click on it opens the diagnostics; the next step; the replay, only while one is under way; and on
    /// the right the session in a line. The next step is cut, where it
    /// must be, at the end of a word, and its tip carries it whole.
    /// </summary>
    private Control BuildStatusBar()
    {
        _failure.Foreground = Chrome.Warning;
        _failure.FontWeight = FontWeight.SemiBold;
        _failure.TextTrimming = TextTrimming.CharacterEllipsis;
        _failure.Margin = new Thickness(0, 0, Chrome.Em(1), 0);
        _failure.IsVisible = false;

        // The whole line takes the click, not its letters alone.
        _failure.Background = Brushes.Transparent;
        _failure.Cursor = new Cursor(StandardCursorType.Hand);
        _failure.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_failure).Properties.IsLeftButtonPressed)
            {
                OpenDiagnosticsFromTheFailure();
                e.Handled = true;
            }
        };
        _hint.TextTrimming = TextTrimming.WordEllipsis;
        _summary.Foreground = Chrome.Muted;
        _summary.Margin = new Thickness(Chrome.Em(1), 0, 0, 0);
        _replayStatus.Foreground = Chrome.Accent;
        _replayStatus.FontWeight = FontWeight.SemiBold;
        _replayStatus.Margin = new Thickness(Chrome.Em(1), 0, 0, 0);
        _replayStatus.IsVisible = false;

        return new Border
        {
            Background = Chrome.Bar,
            BorderBrush = Chrome.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(Chrome.Em(0.6), Chrome.Em(0.15)),
            Child = _statusBar,
        };
    }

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

    /// <summary>
    /// The keys that work anywhere in the window: Escape puts an armed
    /// tool down, Alt with a digit takes up a drawing tool as a click on
    /// its button does, Control with plus, minus or zero zooms and
    /// fits, F5 and F6 play and step the replay, and End goes to the
    /// newest bar. A key the control with the keyboard has used itself,
    /// as a box uses End for its caret, never comes here.
    /// </summary>
    private void OnKeyDownAnywhere(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.End && e.KeyModifiers == KeyModifiers.None)
        {
            GoToNewestBar();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.F5 or Key.F6)
        {
            if (e.Key == Key.F5)
            {
                _editor.ToggleReplay();
            }
            else
            {
                _editor.StepReplay();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_editor.ArmedTool is not null)
            {
                _editor.ChooseCursor();
                e.Handled = true;
            }

            return;
        }

        string? command = null;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            command = e.Key switch
            {
                Key.OemPlus or Key.Add => ChartContextMenu.ZoomInItem,
                Key.OemMinus or Key.Subtract => ChartContextMenu.ZoomOutItem,
                Key.D0 or Key.NumPad0 => ChartContextMenu.FitScreenItem,
                _ => null,
            };
        }

        if (command is not null)
        {
            _chart.RunMenu(command);
            e.Handled = true;
            return;
        }

        int tool = e.Key - Key.D1;
        if (e.KeyModifiers == KeyModifiers.Alt && tool >= 0 && tool < Tools.Length)
        {
            ChooseTool(Tools[tool].Kind);
            e.Handled = true;
        }
    }

    private void GoToNewestBar()
    {
        _editor.GoToNewestBar();
        _chart.Refresh();
    }

    private void SyncTools()
    {
        DrawingKind? armed = _editor.ArmedTool;
        Press(_cursor, armed is null);
        _cursorItem.IsChecked = armed is null;
        foreach (KeyValuePair<DrawingKind, ToggleButton> tool in _tools)
        {
            Press(tool.Value, tool.Key == armed);
            _toolItems[tool.Key].IsChecked = tool.Key == armed;
        }

        // An armed tool's next step is said in the colour its button is
        // pressed in.
        _hint.Text = _editor.ToolHint;
        ToolTip.SetTip(_hint, _hint.Text);
        _hint.FontWeight = armed is null ? FontWeight.Normal : FontWeight.SemiBold;
        if (armed is null)
        {
            _hint.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            _hint.Foreground = Chrome.Accent;
        }
        _deleteItem.IsEnabled = _editor.Session is { Drawings.SelectedCount: > 0 };
    }

    private static void Press(ToggleButton button, bool pressed)
    {
        button.IsChecked = pressed;

        // The icon is drawn in the button's text colour.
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
    /// The marks that show the view's state: the crosshair's button and
    /// menu item, and the scheme in force.
    /// </summary>
    private void SyncView()
    {
        ChartViewState? view = _editor.Session?.View;
        bool crosshair = view?.CrosshairVisible == true;
        Press(_crosshair, crosshair);
        _crosshairItem.IsChecked = crosshair;
        _dataBoxItem.IsChecked = _editor.DataBox;
        _chartShiftItem.IsChecked = _editor.ChartShift;
        _limitViewItem.IsChecked = _editor.LimitView;
        _autoFitItem.IsChecked = _editor.AutoFitPrices;
        if (_editor.Session is { } session && _summaryHeld == _editor.AutoFitPrices)
        {
            WriteSummary(session.Snapshot());
        }

        foreach (KeyValuePair<string, MenuItem> scheme in _schemeItems)
        {
            scheme.Value.IsChecked = view is not null && scheme.Key == view.Scheme.ToString();
        }
    }
}
