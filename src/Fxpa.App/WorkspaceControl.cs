using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The workspace: the session it holds, the indicators on it, the
/// property surface and the chart they are drawn on. It is an adapter -
/// it calls the core's rules and owns no session arithmetic.
/// </summary>
public sealed class WorkspaceControl : ContentControl
{
    private readonly FxpaChart _chart = new();
    private readonly ComboBox _picker = new();
    private readonly ListBox _indicators = new();
    private readonly ListBox _properties = new();
    private readonly TextBlock _session = new();
    private readonly TextBlock _readout = new();
    private AnalysisSession? _session_;

    public WorkspaceControl()
    {
        _picker.ItemsSource = IndicatorPicker.Names;
        _picker.SelectedIndex = 0;

        var add = new Button { Content = "Add" };
        add.Click += (_, _) => AddSelected();

        var remove = new Button { Content = "Remove" };
        remove.Click += (_, _) => RemoveSelected();

        var panel = new StackPanel { Margin = new Thickness(8) };
        panel.Children.Add(_session);
        panel.Children.Add(_readout);
        panel.Children.Add(_picker);
        panel.Children.Add(add);
        panel.Children.Add(remove);
        panel.Children.Add(_indicators);
        panel.Children.Add(_properties);
        panel.Children.Add(_chart);

        Content = panel;
    }

    /// <summary>
    /// The session the workspace holds. The workspace reads the session's
    /// own model and writes it through the core's rules; it owns no
    /// session state of its own.
    /// </summary>
    public AnalysisSession? Session
    {
        get => _session_;
        set
        {
            Unsubscribe();
            _session_ = value;
            _chart.Session = value;
            Subscribe();
            Refresh();
        }
    }

    private void Subscribe()
    {
        if (_session_ is null)
        {
            return;
        }

        _session_.IndicatorAdded += OnChanged;
        _session_.IndicatorRemoved += OnChanged;
        _session_.DataUpdated += OnChanged;
    }

    private void Unsubscribe()
    {
        if (_session_ is null)
        {
            return;
        }

        _session_.IndicatorAdded -= OnChanged;
        _session_.IndicatorRemoved -= OnChanged;
        _session_.DataUpdated -= OnChanged;
    }

    private void OnChanged(AnalysisSession session, SessionIndicator indicator) => Refresh();

    private void OnChanged(AnalysisSession session, DataUpdateKind kind) => Refresh();

    private void AddSelected()
    {
        AnalysisSession? session = _session_;
        if (session is null || _picker.SelectedItem is not string name)
        {
            return;
        }

        try
        {
            session.AddIndicator(IndicatorPicker.Create(name));
        }
        catch (Exception)
        {
            // The core records the failure; the workspace keeps its head.
        }

        Refresh();
    }

    private void RemoveSelected()
    {
        AnalysisSession? session = _session_;
        if (session is null || _indicators.SelectedIndex < 0)
        {
            return;
        }

        int index = _indicators.SelectedIndex;
        if (index < session.Indicators.Count)
        {
            session.RemoveIndicator(session.Indicators[index]);
        }

        Refresh();
    }

    private void Refresh()
    {
        AnalysisSession? session = _session_;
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

        var properties = new List<string>();
        if (session.Indicators.Count > 0)
        {
            foreach (IndicatorProperty property in session.Indicators[0].Properties)
            {
                properties.Add(property.Label + ": " + property.Value);
            }
        }

        _properties.ItemsSource = properties;
    }
}
