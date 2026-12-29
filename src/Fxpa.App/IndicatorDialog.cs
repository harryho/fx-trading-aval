using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The indicator picker: every indicator by its full name, narrowed as
/// the trader types. Choosing a row is the editing surface's choice of a
/// type and Add is its add, so the rule is the surface's own: nothing is
/// chosen until the trader chooses, and Add is live only then.
/// </summary>
public sealed class IndicatorDialog : Window
{
    private readonly WorkspaceEditor _editor;
    private readonly TextBox _search = new() { PlaceholderText = "Search: RSI, moving average, Bollinger…" };
    private readonly ListBox _list = new();
    private readonly TextBlock _count = new() { Foreground = Chrome.Muted, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _add = new() { Content = "Add", IsDefault = true, MinWidth = Chrome.Em(5) };
    private readonly Button _cancel = new() { Content = "Cancel", IsCancel = true, MinWidth = Chrome.Em(5) };
    private IReadOnlyList<string> _shown = Array.Empty<string>();
    private bool _filling;

    public IndicatorDialog(WorkspaceEditor editor)
    {
        _editor = editor;
        Title = "Add indicator";
        Width = Chrome.Em(36);
        Height = Chrome.Em(34);
        MinWidth = Chrome.Em(22);
        MinHeight = Chrome.Em(16);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _add.HorizontalContentAlignment = HorizontalAlignment.Center;
        _cancel.HorizontalContentAlignment = HorizontalAlignment.Center;
        _cancel.Margin = new Thickness(Chrome.Em(0.5), 0, 0, 0);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(_add);
        buttons.Children.Add(_cancel);

        var foot = new Grid { Margin = new Thickness(0, Chrome.Em(0.6), 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        foot.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(buttons, 1);
        foot.Children.Add(_count);
        foot.Children.Add(buttons);

        _list.Margin = new Thickness(0, Chrome.Em(0.5), 0, 0);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);

        var body = new DockPanel { Margin = new Thickness(Chrome.Em(0.8)) };
        DockPanel.SetDock(_search, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        body.Children.Add(_search);
        body.Children.Add(foot);
        body.Children.Add(_list);
        Content = body;

        _search.TextChanged += (_, _) => Fill();
        _search.KeyDown += OnSearchKeyDown;
        _list.SelectionChanged += (_, _) => OnRowChosen();
        _list.DoubleTapped += (_, _) => AddAndClose(takeTheOnlyRow: false);
        _add.Click += (_, _) => AddAndClose(takeTheOnlyRow: false);
        _cancel.Click += (_, _) => Close();

        // The picker opens on no choice, whatever an earlier one left.
        _editor.ChooseType(null);
        Fill();
        _editor.Changed += OnEditorChanged;
    }

    public TextBox SearchBox => _search;

    public ListBox Rows => _list;

    public Button AddButton => _add;

    public Button CancelButton => _cancel;

    /// <summary>The offered names behind the rows now shown, in the rows' order.</summary>
    public IReadOnlyList<string> ShownNames => _shown;

    /// <summary>What the picker says of how many rows the search leaves.</summary>
    public string CountText => _count.Text ?? string.Empty;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _search.Focus();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _editor.Changed -= OnEditorChanged;

        // A choice not added is taken back with the picker.
        _editor.ChooseType(null);
    }

    /// <summary>
    /// The choice is the editing surface's: the rows and Add show the
    /// one it holds, whoever made it.
    /// </summary>
    private void OnEditorChanged(WorkspaceEditor editor)
    {
        int row = -1;
        for (int i = 0; i < _shown.Count; i++)
        {
            if (_shown[i] == editor.ChosenType)
            {
                row = i;
            }
        }

        if (_list.SelectedIndex != row)
        {
            _filling = true;
            _list.SelectedIndex = row;
            _filling = false;
        }

        _add.IsEnabled = editor.CanAdd;
    }

    private void Fill()
    {
        string? chosen = _editor.ChosenType;
        _shown = IndicatorPicker.Search(_search.Text);
        var labels = new List<string>(_shown.Count);
        int keep = -1;
        for (int i = 0; i < _shown.Count; i++)
        {
            labels.Add(IndicatorPicker.LabelFor(_shown[i]));
            if (_shown[i] == chosen)
            {
                keep = i;
            }
        }

        // The rows are replaced under the choice: one still shown stays
        // chosen, and one narrowed away is taken back below.
        _filling = true;
        _list.ItemsSource = labels;
        _list.SelectedIndex = keep;
        _filling = false;
        OnRowChosen();

        _count.Text = _shown.Count == 0
            ? "No indicator matches"
            : _shown.Count == 1 ? "1 indicator: Enter adds it" : _shown.Count + " indicators";
    }

    private void OnRowChosen()
    {
        if (_filling)
        {
            return;
        }

        int row = _list.SelectedIndex;
        _editor.ChooseType(row >= 0 && row < _shown.Count ? _shown[row] : null);
        _add.IsEnabled = _editor.CanAdd;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddAndClose(takeTheOnlyRow: true);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Down || _shown.Count == 0)
        {
            return;
        }

        _list.SelectedIndex = Math.Max(0, _list.SelectedIndex);
        _list.Focus();
        e.Handled = true;
    }

    /// <summary>
    /// Adds the chosen type and closes; with nothing chosen it does
    /// neither. Enter on a search that leaves one row means that row.
    /// </summary>
    private void AddAndClose(bool takeTheOnlyRow)
    {
        if (takeTheOnlyRow && _editor.ChosenType is null && _shown.Count == 1)
        {
            _list.SelectedIndex = 0;
        }

        if (!_editor.CanAdd)
        {
            return;
        }

        try
        {
            _editor.AddChosen();
        }
        catch (Exception)
        {
            // The core records the failure; the workspace shows it.
        }

        Close();
    }
}
