using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Settings;
using Fxpa.Core.Trading;

namespace Fxpa.Core.Session;

/// <summary>
/// The workspace's editing surface: the session it holds, the indicator
/// selected in it and the writes the trader makes. The Avalonia control is
/// an adapter over this surface; it holds no session state of its own.
/// </summary>
public sealed partial class WorkspaceEditor
{
    private readonly SessionCatalogue _catalogue;
    private readonly Handlers<Action<WorkspaceEditor>> _changed = new();
    private readonly Handlers<Action<WorkspaceEditor>> _replayChanged = new();
    private readonly Handlers<Action<WorkspaceEditor>> _ordersChanged = new();
    private readonly WatchlistModel _watchlist = new();
    private readonly List<Symbol> _tabs = new();
    private AnalysisSession? _session;
    private int _selected = -1;
    private string? _chosenType;

    public WorkspaceEditor(SessionCatalogue catalogue)
    {
        _catalogue = catalogue;
    }

    /// <summary>
    /// The symbols the session chooser offers: one session per
    /// data-bearing symbol.
    /// </summary>
    public IReadOnlyList<Symbol> Symbols
    {
        get
        {
            var symbols = new List<Symbol>();
            foreach (AnalysisSession session in _catalogue.Sessions)
            {
                symbols.Add(session.Symbol);
            }

            return symbols;
        }
    }

    /// <summary>
    /// The periods the period chooser offers: the source's eight intervals.
    /// </summary>
    public static IReadOnlyList<Interval> Periods { get; } = Enum.GetValues<Interval>();

    /// <summary>The session the workspace holds, or none.</summary>
    public AnalysisSession? Session => _session;

    /// <summary>
    /// The names of the bound session's indicators, in the order the
    /// session holds them: the rows the trader's list shows. The adapter
    /// reads the names here and never reaches an indicator itself.
    /// </summary>
    public IReadOnlyList<string> IndicatorNames
    {
        get
        {
            if (_session is null)
            {
                return Array.Empty<string>();
            }

            var names = new List<string>();
            foreach (SessionIndicator indicator in _session.Indicators)
            {
                names.Add(indicator.Name);
            }

            return names;
        }
    }

    /// <summary>
    /// The rows of the trader's indicator list: each indicator's short
    /// name and settings, in the order the session holds them.
    /// </summary>
    public IReadOnlyList<string> IndicatorTitles
    {
        get
        {
            if (_session is null)
            {
                return Array.Empty<string>();
            }

            var titles = new List<string>();
            foreach (SessionIndicator indicator in _session.Indicators)
            {
                titles.Add(indicator.Title);
            }

            return titles;
        }
    }

    /// <summary>The bound session's period.</summary>
    public Interval Period => _session?.Period ?? Interval.MIN1;

    /// <summary>
    /// The index of the selected indicator, or -1 when none is selected.
    /// </summary>
    public int SelectedIndex => _selected;

    /// <summary>
    /// The selected indicator: the one the property editor acts on, as the
    /// source's grid acts on the selected indicator.
    /// </summary>
    public SessionIndicator? Selected
    {
        get
        {
            if (_session is null || _selected < 0 || _selected >= _session.Indicators.Count)
            {
                return null;
            }

            return _session.Indicators[_selected];
        }
    }

    /// <summary>
    /// The properties the property editor offers. The surface has one
    /// subject at a time: while any drawing is selected it is the
    /// drawings' - the one selected drawing's own, or nothing for several -
    /// and otherwise the selected indicator's own.
    /// </summary>
    public IReadOnlyList<IndicatorProperty> Properties
    {
        get
        {
            if (_session is not null && _session.Drawings.SelectedCount > 0)
            {
                return _session.Drawings.SelectedProperties;
            }

            SessionIndicator? selected = Selected;
            return selected is null ? Array.Empty<IndicatorProperty>() : selected.Properties;
        }
    }

    /// <summary>
    /// What the property surface is showing, in the trader's words: the
    /// selected drawing's kind, how many drawings are selected, the
    /// selected indicator's full name - or nothing, with nothing selected.
    /// </summary>
    public string PropertiesSubject
    {
        get
        {
            if (_session is not null && _session.Drawings.SelectedCount > 0)
            {
                int selected = _session.Drawings.SelectedCount;
                if (selected > 1)
                {
                    return selected + " drawings selected";
                }

                foreach (Drawing drawing in _session.Drawings.Items)
                {
                    if (drawing.Selected)
                    {
                        return DrawingKinds.Name(drawing.Kind);
                    }
                }
            }

            return Selected?.Name ?? string.Empty;
        }
    }

    /// <summary>
    /// A property's label as the trader reads it. A setting is labelled
    /// in the trader's words for it. An indicator's colour is labelled by
    /// the series it colours, and plainly "Colour" where the indicator
    /// has one series.
    /// </summary>
    public string PropertyLabel(int propertyIndex)
    {
        IReadOnlyList<IndicatorProperty> properties = Properties;
        if (propertyIndex < 0 || propertyIndex >= properties.Count)
        {
            return string.Empty;
        }

        IndicatorProperty property = properties[propertyIndex];
        if (property.Kind is IndicatorPropertyKind.Number or IndicatorPropertyKind.MovingAverageType)
        {
            return ReadoutText.Setting(property.Label);
        }

        if (property.Kind != IndicatorPropertyKind.Colour || property.Label == "Colour")
        {
            return ReadoutText.Words(property.Label);
        }

        int colours = 0;
        foreach (IndicatorProperty other in properties)
        {
            if (other.Kind == IndicatorPropertyKind.Colour)
            {
                colours++;
            }
        }

        return colours == 1 ? "Colour" : ReadoutText.Words(property.Label) + " colour";
    }

    /// <summary>A shown-only property's value as the trader reads it.</summary>
    public string PropertyText(int propertyIndex)
    {
        IReadOnlyList<IndicatorProperty> properties = Properties;
        return propertyIndex < 0 || propertyIndex >= properties.Count
            ? string.Empty
            : ReadoutText.Words(properties[propertyIndex].Value as string ?? string.Empty);
    }

    /// <summary>The armed drawing tool, or none: the cursor.</summary>
    public DrawingKind? ArmedTool => _session?.Drawings.ArmedTool;

    /// <summary>The trader's next step with the drawings, in plain words.</summary>
    public string ToolHint => _session?.Drawings.Hint ?? string.Empty;

    /// <summary>
    /// The indicator type the trader has chosen to add, or none. Nothing is
    /// chosen until the trader chooses, and an add spends the choice: the
    /// source's pending indicator.
    /// </summary>
    public string? ChosenType => _chosenType;

    /// <summary>
    /// Whether an add would add anything: a session is bound and a type is
    /// chosen. Add is live exactly then.
    /// </summary>
    public bool CanAdd => _session is not null && _chosenType is not null;

    /// <summary>Raised when the surface changes.</summary>
    public event Action<WorkspaceEditor>? Changed
    {
        add
        {
            if (value is not null)
            {
                _changed.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _changed.Remove(value);
            }
        }
    }

    /// <summary>
    /// Raised when the bound session's replay changes its state or its
    /// place. It is apart from the surface's own change: a replay moves
    /// four times a second, and only what shows it need follow.
    /// </summary>
    public event Action<WorkspaceEditor>? ReplayChanged
    {
        add
        {
            if (value is not null)
            {
                _replayChanged.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _replayChanged.Remove(value);
            }
        }
    }

    /// <summary>
    /// Raised when the trader's own act on an order has been answered,
    /// met or refused. An order a tick closes is the replay's change.
    /// </summary>
    public event Action<WorkspaceEditor>? OrdersChanged
    {
        add
        {
            if (value is not null)
            {
                _ordersChanged.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _ordersChanged.Remove(value);
            }
        }
    }

    /// <summary>
    /// The watchlist's rows: every session of the catalogue with the
    /// price it has.
    /// </summary>
    public IReadOnlyList<PanelRow> Watchlist => _watchlist.Rows(_catalogue.Sessions);

    /// <summary>
    /// The open charts, one a symbol, in the order they were opened: the
    /// tabs under the chart.
    /// </summary>
    public IReadOnlyList<Symbol> Tabs => _tabs;

    /// <summary>The place of the chart shown among the tabs, or -1 with none.</summary>
    public int ActiveTab => _session is null ? -1 : _tabs.IndexOf(_session.Symbol);

    /// <summary>Whether a chart can be closed: the last one open cannot.</summary>
    public bool CanCloseTab => _tabs.Count > 1;

    /// <summary>
    /// Charts bars read from a file for a symbol, of the file's period,
    /// in the symbol's tab: the tab it has, or a new one.
    /// </summary>
    public AnalysisSession OpenFile(Symbol symbol, IReadOnlyList<Bar> bars, string file, Interval period)
    {
        AnalysisSession session = OpenTab(symbol);
        _filesAway.Remove(symbol);
        session.LoadFile(bars, file, period);
        _selected = -1;
        RaiseChanged();
        return session;
    }

    /// <summary>
    /// Why bars from a file cannot be charted for a symbol now: its
    /// replay is under way with orders, which the new bars would end.
    /// None where they can.
    /// </summary>
    public string? FileRefusal(Symbol symbol)
        => OrdersAtStake(symbol) ? $"{symbol}'s replay has orders, which its new bars would end. {StopFirst}" : null;

    /// <summary>
    /// Why the symbol's bundled history cannot be loaded now: its replay
    /// is under way with orders, which the history would end. None where
    /// it can.
    /// </summary>
    public string? HistoryRefusal(Symbol symbol)
        => OrdersAtStake(symbol) ? $"{symbol}'s replay has orders, which its bundled history would end. {StopFirst}" : null;

    /// <summary>
    /// Why a tab cannot close now: its chart's bars are a file's and its
    /// replay is under way with orders, and opened again the chart would
    /// show the bundled history, which would end them. None where it can,
    /// and none for the last chart, which no close takes.
    /// </summary>
    public string? CloseRefusal(int index)
    {
        if (!CanCloseTab || index < 0 || index >= _tabs.Count)
        {
            return null;
        }

        Symbol symbol = _tabs[index];
        return _catalogue.For(symbol).FeedFile is not null && OrdersAtStake(symbol)
            ? $"opened again, it would chart {symbol}'s bundled history, which would end its replay's orders. {StopFirst}"
            : null;
    }

    private const string StopFirst = "Stop the replay first; its orders stay.";

    private bool OrdersAtStake(Symbol symbol)
    {
        AnalysisSession session = _catalogue.For(symbol);
        return session.Replay.IsActive && session.Orders.Orders.Count > 0;
    }

    /// <summary>The periods the chart shown can show: none shorter than its bars' own.</summary>
    public IReadOnlyList<Interval> PeriodsOffered
    {
        get
        {
            if (_session is null || _session.FeedPeriod == Interval.MIN1)
            {
                return Periods;
            }

            var offered = new List<Interval>();
            foreach (Interval period in Periods)
            {
                if (_session.Shows(period))
                {
                    offered.Add(period);
                }
            }

            return offered;
        }
    }

    /// <summary>The chart of a tab.</summary>
    public AnalysisSession TabSession(int index) => _catalogue.For(_tabs[index]);

    /// <summary>
    /// A tab's title: the symbol and the period its chart shows -
    /// "GBPUSD · M1" - or will show, for a chart a settings file left
    /// that has not been shown yet.
    /// </summary>
    public string TabTitle(int index)
    {
        Symbol symbol = _tabs[index];
        Interval period = _held.TryGetValue(symbol, out ChartSettings? held) ? held.Period : _catalogue.For(symbol).Period;
        return symbol + " · " + Intervals.Label(period);
    }

    /// <summary>
    /// Shows the symbol's chart in a tab of its own: the tab it has, or a
    /// new one after the others.
    /// </summary>
    public AnalysisSession OpenTab(Symbol symbol)
    {
        if (!_tabs.Contains(symbol))
        {
            _tabs.Add(symbol);
        }

        return Show(symbol);
    }

    /// <summary>Shows the chart of a tab.</summary>
    public AnalysisSession? ShowTab(int index)
        => index < 0 || index >= _tabs.Count ? null : Show(_tabs[index]);

    /// <summary>
    /// Shows the chart of the tab so many places after the one shown,
    /// round from the last to the first: one for the next, minus one for
    /// the one before.
    /// </summary>
    public AnalysisSession? ShowNextTab(int step)
    {
        if (_tabs.Count < 2 || ActiveTab < 0)
        {
            return _session;
        }

        int next = ((ActiveTab + step) % _tabs.Count + _tabs.Count) % _tabs.Count;
        return Show(_tabs[next]);
    }

    /// <summary>
    /// Closes a tab, unless it is the last or the close is refused.
    /// Closing the chart shown shows the one to its right, or to its left
    /// where it was the last. The chart closed keeps what it holds for
    /// the run - its indicators, its drawings and its orders - and its
    /// replay is paused; opened again it is as it was, on the symbol's
    /// history where its bars were a file's. The answer is whether the
    /// tab closed.
    /// </summary>
    public bool CloseTab(int index)
    {
        if (!CanCloseTab || index < 0 || index >= _tabs.Count || CloseRefusal(index) is not null)
        {
            return false;
        }

        Symbol closing = _tabs[index];

        // A file's bars were the chart's, and the history the symbol's:
        // opened again, the symbol charts its history.
        LetTheFileGo(closing);
        if (_session?.Symbol == closing)
        {
            Show(_tabs[index + 1 < _tabs.Count ? index + 1 : index - 1]);
        }

        _tabs.RemoveAt(index);
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// The symbol box's choice: the chart shown takes the symbol in its
    /// tab. A symbol that has a tab of its own is shown in that tab, so
    /// no symbol is in two. With no tab open the symbol opens the first.
    /// </summary>
    public AnalysisSession Bind(Symbol symbol)
    {
        int active = ActiveTab;
        if (!_tabs.Contains(symbol))
        {
            if (active < 0)
            {
                _tabs.Add(symbol);
            }
            else
            {
                _tabs[active] = symbol;
            }
        }

        return Show(symbol);
    }

    /// <summary>
    /// Binds the catalogue's session for the symbol and selects nothing:
    /// the new session's indicators are not the old session's.
    /// </summary>
    private AnalysisSession Show(Symbol symbol)
    {
        AnalysisSession? left = _session;
        if (_session is not null)
        {
            // A tool left armed would still be armed when the trader came
            // back to the session, long after they chose it.
            _session.Drawings.Changed -= OnDrawingsChanged;
            _session.Drawings.Disarm();

            // A replay goes on only for the chart the trader is watching.
            _session.Replay.Pause();
            _session.Replay.Changed -= OnReplayChanged;
        }

        _session = _catalogue.For(symbol);
        _session.Drawings.Changed += OnDrawingsChanged;
        _session.Replay.Changed += OnReplayChanged;
        _session.SetDataBox(DataBox);
        _session.SetChartShift(ChartShift);
        _session.SetLimitedView(LimitView);
        if (left is not null)
        {
            // The scheme, the crosshair and the replay's speed are the
            // workspace's: the chart the trader turns to has them as
            // the chart they left did.
            _session.View.SetAppearanceScheme(left.View.Scheme);
            _session.View.CrosshairVisible = left.View.CrosshairVisible;
            _session.Replay.SetSpeed(left.Replay.Speed);
        }

        _selected = -1;
        RaiseChanged();
        return _session;
    }

    /// <summary>
    /// Whether the chart keeps room right of its newest bar. It is the
    /// workspace's choice, and every session it shows takes it.
    /// </summary>
    public bool ChartShift { get; private set; } = true;

    /// <summary>
    /// Whether a drag and a wheel step stop at the chart's oldest and
    /// newest bars. The workspace's choice, as the chart shift is; a
    /// drag with Control held goes past them whatever it says.
    /// </summary>
    public bool LimitView { get; private set; } = true;

    /// <summary>
    /// Whether the crosshair reads the pointed bar in a box in the
    /// corner of the pane. The workspace's choice, as the chart shift is.
    /// </summary>
    public bool DataBox { get; private set; } = true;

    /// <summary>
    /// Gives the workspace the choices a settings file holds, on the
    /// session it shows, and announces the change. The symbol is not
    /// taken here: the session is opened before.
    /// </summary>
    public void Take(WorkspaceSettings settings)
    {
        ChartShift = settings.ChartShift;
        LimitView = settings.LimitView;
        DataBox = settings.DataBox;
        if (_session is { } session)
        {
            if (settings.Charts.Count == 0 && session.Period != settings.Period)
            {
                session.SetPeriod(settings.Period);
            }

            session.SetChartShift(ChartShift);
            session.SetLimitedView(LimitView);
            session.SetDataBox(DataBox);
            session.View.SetAppearanceScheme(settings.Scheme);
            session.View.CrosshairVisible = settings.Crosshair;
            session.Replay.SetSpeed(settings.ReplaySpeed);
        }

        RaiseChanged();
    }

    /// <summary>
    /// The settings with the workspace's choices as they stand now: the
    /// charts in their tabs, and the chart shown as the symbol and the
    /// period an older version reads.
    /// </summary>
    public WorkspaceSettings Remembered(WorkspaceSettings settings)
    {
        if (_session is not { } session)
        {
            return settings with { ChartShift = ChartShift, LimitView = LimitView, DataBox = DataBox };
        }

        ChartSettings[] charts = RememberedCharts();
        int active = Math.Max(0, ActiveTab);
        return settings with
        {
            KeptCharts = KeptCharts(),
            Symbol = charts[active].Symbol,
            Period = charts[active].Period,
            Scheme = session.View.Scheme,
            Crosshair = session.View.CrosshairVisible,
            DataBox = DataBox,
            ChartShift = ChartShift,
            LimitView = LimitView,
            ReplaySpeed = session.Replay.Speed,
            Charts = charts,
            ActiveChart = active,
        };
    }

    /// <summary>
    /// Whether the chart's prices follow the bars in view, or stand where
    /// the trader zoomed or held them.
    /// </summary>
    public bool AutoFitPrices => _session?.PricesFollowTheBars ?? true;

    /// <summary>
    /// Fits held prices to the bars in view again, or holds the prices
    /// the plot shows now; and announces the change.
    /// </summary>
    public void ToggleAutoFitPrices()
    {
        if (_session is null)
        {
            return;
        }

        if (_session.PricesFollowTheBars)
        {
            _session.HoldPrices();
        }
        else
        {
            _session.FitPrices();
        }

        RaiseChanged();
    }

    public void ToggleLimitView()
    {
        LimitView = !LimitView;
        _session?.SetLimitedView(LimitView);
        RaiseChanged();
    }

    public void GoToNewestBar()
    {
        if (_session is null)
        {
            return;
        }

        _session.GoToTheNewestBar();
        RaiseChanged();
    }

    public void ToggleDataBox()
    {
        DataBox = !DataBox;
        _session?.SetDataBox(DataBox);
        RaiseChanged();
    }

    /// <summary>Turns the chart shift over, and announces the change.</summary>
    public void ToggleChartShift()
    {
        ChartShift = !ChartShift;
        _session?.SetChartShift(ChartShift);
        RaiseChanged();
    }

    /// <summary>
    /// Changes the bound session's period. The session's bars re-bucket and
    /// the change is announced.
    /// </summary>
    public void ChoosePeriod(Interval interval)
    {
        if (_session is null)
        {
            return;
        }

        _session.SetPeriod(interval);
        RaiseChanged();
    }

    /// <summary>
    /// Selects the indicator the property editor acts on. The indicator
    /// takes the property surface, so every drawing is deselected.
    /// </summary>
    public void Select(int index)
    {
        _selected = index;
        _session?.Drawings.DeselectAll();
        RaiseChanged();
    }

    /// <summary>
    /// Arms a drawing tool on the bound session; the answer is whether it
    /// armed.
    /// </summary>
    public bool ArmTool(DrawingKind kind) => _session is not null && _session.Drawings.Arm(kind);

    /// <summary>
    /// The trader's press on a tool of the tool row: it arms the tool at
    /// once, whatever was armed - and a press on the armed tool itself
    /// puts it down again. The answer is whether a tool is armed after it.
    /// </summary>
    public bool ChooseTool(DrawingKind kind)
    {
        if (_session is null)
        {
            return false;
        }

        if (_session.Drawings.ArmedTool == kind)
        {
            _session.Drawings.Disarm();
            return false;
        }

        return _session.Drawings.Arm(kind);
    }

    /// <summary>Returns to the cursor, abandoning an unfinished drawing.</summary>
    public void ChooseCursor() => _session?.Drawings.Disarm();

    /// <summary>
    /// Adds an indicator to the bound session. It is computed before it
    /// joins, so a failed computation never leaves a half-added indicator
    /// behind, and it becomes the selected one.
    /// </summary>
    public SessionIndicator? Add(Indicator indicator)
    {
        if (_session is null)
        {
            return null;
        }

        SessionIndicator added = _session.AddIndicator(indicator);
        _selected = _session.Indicators.Count - 1;
        RaiseChanged();
        return added;
    }

    /// <summary>
    /// Chooses the indicator type the next add adds, or none. A name the
    /// picker does not offer is no choice.
    /// </summary>
    public void ChooseType(string? name)
    {
        string? chosen = name is not null && IndicatorPicker.Names.Contains(name, StringComparer.Ordinal) ? name : null;
        if (chosen == _chosenType)
        {
            return;
        }

        _chosenType = chosen;
        RaiseChanged();
    }

    /// <summary>
    /// Adds an indicator of the chosen type to the bound session and
    /// selects it, as an add does, and spends the choice: the next add
    /// waits for the trader to choose again. With nothing chosen it adds
    /// nothing.
    /// </summary>
    public SessionIndicator? AddChosen()
    {
        string? name = _chosenType;
        if (_session is null || name is null)
        {
            return null;
        }

        SessionIndicator added = _session.AddIndicator(IndicatorPicker.Create(name));
        _selected = _session.Indicators.Count - 1;
        _chosenType = null;
        RaiseChanged();
        return added;
    }

    /// <summary>
    /// Removes the selected indicator from the bound session. The pane goes
    /// away with the last series that leaves it.
    /// </summary>
    public bool RemoveSelected()
    {
        SessionIndicator? selected = Selected;
        if (selected is null || _session is null)
        {
            return false;
        }

        bool removed = _session.RemoveIndicator(selected);
        _selected = -1;
        RaiseChanged();
        return removed;
    }

    /// <summary>
    /// Removes the indicator at that row from the bound session, as its
    /// row's or its pane's close mark asks. The selection stays on the
    /// indicator it was on, and is dropped with that indicator.
    /// </summary>
    public bool RemoveAt(int index)
    {
        if (_session is null || index < 0 || index >= _session.Indicators.Count)
        {
            return false;
        }

        bool removed = _session.RemoveIndicator(_session.Indicators[index]);
        if (index == _selected)
        {
            _selected = -1;
        }
        else if (index < _selected)
        {
            _selected--;
        }

        RaiseChanged();
        return removed;
    }

    /// <summary>
    /// Closes a pane of the bound session: every indicator drawn in it is
    /// removed, and the pane goes with the last of them.
    /// </summary>
    public bool ClosePane(string paneKey)
    {
        if (_session is null)
        {
            return false;
        }

        foreach (SessionPane pane in _session.Panes)
        {
            if (pane.Key != paneKey)
            {
                continue;
            }

            foreach (SessionIndicator indicator in new List<SessionIndicator>(pane.Indicators))
            {
                for (int i = 0; i < _session.Indicators.Count; i++)
                {
                    if (ReferenceEquals(_session.Indicators[i], indicator))
                    {
                        RemoveAt(i);
                        break;
                    }
                }
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Removes the selected drawings, as the Delete key does; the answer
    /// is whether there were any.
    /// </summary>
    public bool DeleteSelectedDrawings()
        => _session is not null && _session.Drawings.KeyPressed(DrawingKey.Delete);

    /// <summary>
    /// Writes one property of the surface's subject. An indicator's write
    /// goes through the model's own path: the property's write, then the
    /// indicator's apply, which recomputes the values unless the property
    /// is a colour. A colour the painter could not read is not written,
    /// and neither is a value that is only shown, nor a wording with
    /// nothing in it: a text that paints nothing has nowhere to be picked
    /// again, so it keeps the wording it had.
    /// </summary>
    public void WriteProperty(int propertyIndex, object? value)
    {
        IReadOnlyList<IndicatorProperty> properties = Properties;
        if (propertyIndex < 0 || propertyIndex >= properties.Count)
        {
            return;
        }

        IndicatorProperty property = properties[propertyIndex];
        if (property.Kind == IndicatorPropertyKind.ReadOnly
            || (property.Kind == IndicatorPropertyKind.Colour && !IsColour(value as string))
            || (property.Kind == IndicatorPropertyKind.Text && string.IsNullOrEmpty(value as string)))
        {
            return;
        }

        if (_session is not null && _session.Drawings.SelectedCount > 0)
        {
            // A drawing's property is the drawing's own: nothing is
            // recomputed.
            property.Write(value);
        }
        else
        {
            Selected?.Apply(property, value);
        }

        RaiseChanged();
    }

    /// <summary>
    /// Whether the value is a colour the painter can read: six hex digits,
    /// with or without the leading hash.
    /// </summary>
    private static bool IsColour(string? value)
    {
        if (value is null || value.Length != 7 || value[0] != '#')
        {
            return false;
        }

        for (int i = 1; i < value.Length; i++)
        {
            char c = value[i];
            bool digit = c >= '0' && c <= '9';
            bool lower = c >= 'a' && c <= 'f';
            bool upper = c >= 'A' && c <= 'F';
            if (!digit && !lower && !upper)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Plays the bound session's replay, or pauses it while it is
    /// playing. The answer is whether it is then playing.
    /// </summary>
    public bool ToggleReplay()
    {
        if (_session is null)
        {
            return false;
        }

        if (_session.Replay.IsPlaying)
        {
            _session.Replay.Pause();
            return false;
        }

        return _session.Replay.Play();
    }

    public void PauseReplay() => _session?.Replay.Pause();

    public bool StepReplay() => _session is not null && _session.Replay.StepBar();

    public bool RestartReplay() => _session is not null && _session.Replay.Restart();

    public void StopReplay() => _session?.Replay.Stop();

    public bool ChooseReplaySpeed(int barsPerSecond)
        => _session is not null && _session.Replay.SetSpeed(barsPerSecond);

    /// <summary>The host's quarter-second pulse, passed to the bound session's replay.</summary>
    public int PulseReplay() => _session?.Replay.Pulse() ?? 0;

    /// <summary>
    /// Places the ticket's order on the bound session, as it was typed.
    /// The answer is whether it was taken; the session's note says what
    /// was done, or why not.
    /// </summary>
    public bool PlaceOrder(OrderSide side, string? volume, string? stopLoss, string? takeProfit)
    {
        bool placed = _session?.PlaceOrder(side, volume, stopLoss, takeProfit) is not null;
        RaiseOrdersChanged();
        return placed;
    }

    /// <summary>Closes as much of one of the bound session's orders as was typed, answering as the ticket does.</summary>
    public bool CloseOrder(int ticket, string? volume)
    {
        bool closed = _session is not null && _session.CloseOrder(ticket, volume);
        RaiseOrdersChanged();
        return closed;
    }

    private void OnDrawingsChanged(DrawingSet drawings) => RaiseChanged();

    private void OnReplayChanged(SessionReplay replay)
    {
        foreach (Action<WorkspaceEditor> handler in _replayChanged.All)
        {
            handler(this);
        }
    }

    private void RaiseOrdersChanged()
    {
        foreach (Action<WorkspaceEditor> handler in _ordersChanged.All)
        {
            handler(this);
        }
    }

    /// <summary>
    /// Announces the change to the handlers holding the announcement.
    /// </summary>
    private void RaiseChanged()
    {
        foreach (Action<WorkspaceEditor> handler in _changed.All)
        {
            handler(this);
        }
    }
}
