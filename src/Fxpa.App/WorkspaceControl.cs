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

        var panel = new StackPanel { Margin = new Thickness(8) };
        panel.Children.Add(_session);
        panel.Children.Add(_readout);
        panel.Children.Add(_sessions);
        panel.Children.Add(_periods);
        panel.Children.Add(_picker);
        panel.Children.Add(add);
        panel.Children.Add(remove);
        panel.Children.Add(_indicators);
        panel.Children.Add(_properties);
        panel.Children.Add(_chart);

        Content = panel;
    }

    /// <summary>
    /// The workspace's editing surface: the session, the selection and the
    /// writes. The control holds no session state of its own.
    /// </summary>
    public WorkspaceEditor Editor => _editor;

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

        var names = new List<string>();
        foreach (SessionIndicator indicator in session.Indicators)
        {
            names.Add(indicator.Name);
        }

        _indicators.ItemsSource = names;
        if (_indicators.SelectedIndex != _editor.SelectedIndex)
        {
            _indicators.SelectedIndex = _editor.SelectedIndex;
        }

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
    /// Builds one row per property of the selected indicator: a number
    /// field for a number, a drop-down for the moving-average type and a
    /// text field for the colour. The rewrite's own control shapes; the
    /// source's pen picker has no portable equivalent.
    /// </summary>
    private void BuildPropertyRows()
    {
        _properties.Children.Clear();

        IReadOnlyList<IndicatorProperty> properties = _editor.Properties;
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
                box.ValueChanged += (_, _) => WriteProperty(captured, box.Value);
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
                box.SelectionChanged += (_, _) => WriteProperty(captured, box.SelectedItem);
                row.Children.Add(box);
            }
            else
            {
                var box = new TextBox { Text = property.Value as string ?? string.Empty };
                box.TextChanged += (_, _) => WriteProperty(captured, box.Text);
                row.Children.Add(box);
            }

            _properties.Children.Add(row);
        }
    }

    private void WriteProperty(int index, object? value) => _editor.WriteProperty(index, value);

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
