using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Fxpa.Core;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The workspace: the session it holds, the indicators on it, the
/// property surface and the chart they are drawn on. It is an adapter -
/// it calls the core's editing surface and owns no session arithmetic.
/// </summary>
public sealed class WorkspaceControl : ContentControl
{
    private readonly FxpaChart _chart = new();
    private readonly ComboBox _sessions = new();
    private readonly ComboBox _periods = new();
    private readonly ComboBox _picker = new();
    private readonly ListBox _indicators = new();
    private readonly StackPanel _properties = new();
    private readonly TextBlock _session = new();
    private readonly TextBlock _readout = new();
    private readonly WorkspaceEditor _editor;
    private IReadOnlyList<string> _shown = Array.Empty<string>();
    private IReadOnlyList<IndicatorProperty>? _shownProperties;
    private bool _writing;

    public WorkspaceControl()
    {
        _editor = new WorkspaceEditor(SessionCatalogue.Default());
        _editor.Changed += OnEditorChanged;

        _sessions.ItemsSource = _editor.Symbols;
        _sessions.SelectionChanged += (_, _) => OnSessionChosen();

        _periods.ItemsSource = WorkspaceEditor.Periods;
        _periods.SelectionChanged += (_, _) => OnPeriodChosen();

        _picker.ItemsSource = IndicatorPicker.Names;
        _picker.SelectedIndex = 0;

        var add = new Button { Content = "Add" };
        add.Click += (_, _) => AddSelected();

        var remove = new Button { Content = "Remove" };
        remove.Click += (_, _) => RemoveSelected();

        _indicators.SelectionChanged += (_, _) => OnIndicatorChosen();

        var panel = new Grid { Margin = new Thickness(8) };
        panel.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        panel.RowDefinitions.Add(new RowDefinition(GridLength.Star));

        var controls = new StackPanel();
        controls.Children.Add(_session);
        controls.Children.Add(_readout);
        controls.Children.Add(_sessions);
        controls.Children.Add(_periods);
        controls.Children.Add(_picker);
        controls.Children.Add(add);
        controls.Children.Add(remove);
        controls.Children.Add(_indicators);
        controls.Children.Add(_properties);

        Grid.SetRow(controls, 0);
        panel.Children.Add(controls);

        // The chart takes the space the controls leave: the source's chart
        // is docked to fill its panel, and the rewrite's is given the rest.
        Grid.SetRow(_chart, 1);
        panel.Children.Add(_chart);

        Content = panel;
    }

    /// <summary>
    /// The workspace's editing surface: the session, the selection and the
    /// writes. The control holds no session state of its own.
    /// </summary>
    public WorkspaceEditor Editor => _editor;

    /// <summary>
    /// The indicator list: the rows the trader picks an indicator from.
    /// </summary>
    public ListBox IndicatorList => _indicators;

    /// <summary>
    /// The property rows: one row per property of the selected indicator.
    /// </summary>
    public StackPanel PropertyRows => _properties;

    /// <summary>
    /// The chart the session is drawn on: the price series and the
    /// indicators' overlays.
    /// </summary>
    public FxpaChart Chart => _chart;

    /// <summary>
    /// Opens the catalogue's session for the symbol and hands it back, so
    /// the host can load that symbol's bars into it.
    /// </summary>
    public AnalysisSession Open(Symbol symbol) => _editor.Bind(symbol);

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

    private void AddSelected()
    {
        if (_picker.SelectedItem is not string name)
        {
            return;
        }

        try
        {
            _editor.Add(IndicatorPicker.Create(name));
        }
        catch (Exception)
        {
            // The core records the failure; the workspace keeps its head.
        }
    }

    private void RemoveSelected() => _editor.RemoveSelected();

    private void Refresh()
    {
        AnalysisSession? session = _editor.Session;
        if (session is null)
        {
            return;
        }

        WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(session).Publish();

        _session.Text = snapshot.Symbol + " · " + snapshot.Period;
        _readout.Text = "scheme: " + snapshot.Scheme + " · last failure: " + snapshot.LastFailureText;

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
    /// Builds one row per property of the selected indicator: a number
    /// field for a number, a drop-down for the moving-average type and a
    /// text field for the colour. The rewrite's own control shapes; the
    /// source's pen picker has no portable equivalent. The rows are built
    /// when the selected indicator changes, so a change under the trader's
    /// cursor does not replace the control they are typing in.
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

            if (property.Kind == IndicatorPropertyKind.Number)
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
    /// Writes one property of the selected indicator. A row left behind by
    /// a changed selection does not write: its event may arrive after the
    /// selection moved, and the row the trader was typing in is not the
    /// selection any more.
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
