using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Fxpa.Core.Indicators;

namespace Fxpa.App;

/// <summary>
/// The workspace's side column: the watchlist, the session's indicators
/// and the property surface of whatever is selected.
/// </summary>
public sealed partial class WorkspaceControl
{
    private const string NothingSelected = "Select an indicator or a drawing to edit it.";

    private const int WatchlistSection = 0;
    private const int IndicatorsSection = 1;

    /// <summary>
    /// The side column, in headed sections from the top: the watchlist,
    /// the session's indicators and the properties of whatever is
    /// selected. The two lists' headings say how many rows they hold.
    /// </summary>
    private Control BuildSideColumn()
    {
        _indicators.BorderThickness = new Thickness(0);

        // Room above the rows would scroll with them, and cut the row
        // at the list's top by as much.
        _indicators.Padding = new Thickness(4, 0);
        _indicators.MaxHeight = Chrome.Em(8);

        // A row is as wide as the list and no wider: a long title is
        // cut with an ellipsis, not scrolled sideways.
        ScrollViewer.SetHorizontalScrollBarVisibility(_indicators, ScrollBarVisibility.Disabled);
        _indicators.ItemTemplate = new FuncDataTemplate<IndicatorRow>(
            (row, _) => row is null ? new Panel() : BuildIndicatorRow(row));
        _indicators.SelectionChanged += (_, _) => OnIndicatorChosen();
        _indicators.AddHandler(PointerPressedEvent, OnIndicatorRowPressed, RoutingStrategies.Tunnel);

        _noIndicators.Text = "None yet. Each one opens its own pane under the prices.";
        _noIndicators.Foreground = Chrome.Muted;
        _noIndicators.TextWrapping = TextWrapping.Wrap;
        _noIndicators.Margin = new Thickness(Chrome.Em(0.5), Chrome.Em(0.3));

        var addCaption = new StackPanel { Orientation = Orientation.Horizontal };
        addCaption.Children.Add(ToolIcons.For(_add, ToolIcons.Add, ems: 0.9));
        addCaption.Children.Add(new TextBlock
        {
            Text = "Add indicator…",
            Margin = new Thickness(Chrome.Em(0.3), 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        _add.Content = addCaption;
        _add.HorizontalAlignment = HorizontalAlignment.Stretch;
        _add.Margin = new Thickness(Chrome.Em(0.5), Chrome.Em(0.2), Chrome.Em(0.5), Chrome.Em(0.4));
        _add.Click += (_, _) => ShowIndicatorPicker();

        _subject.FontWeight = FontWeight.SemiBold;
        _subject.TextWrapping = TextWrapping.Wrap;
        _subject.Margin = new Thickness(Chrome.Em(0.5), Chrome.Em(0.3), Chrome.Em(0.5), Chrome.Em(0.1));
        _properties.Margin = new Thickness(Chrome.Em(0.5), 0);

        // The subject stays above the rows, and the rows scroll whole:
        // every one is one height, so none is cut at the section's foot.
        var propertiesScroll = new DockPanel();
        DockPanel.SetDock(_subject, Dock.Top);
        propertiesScroll.Children.Add(_subject);
        propertiesScroll.Children.Add(new WholeRows(
            new ScrollViewer
            {
                Content = _properties,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
            () => _properties.Children.Count == 0 ? 0 : _properties.Children[0].DesiredSize.Height));

        var indicators = new DockPanel();
        DockPanel.SetDock(_noIndicators, Dock.Top);
        DockPanel.SetDock(_add, Dock.Bottom);
        indicators.Children.Add(_noIndicators);
        indicators.Children.Add(_add);

        // The list makes rows only for the indicators in sight, so any
        // one of those says how high a row is.
        indicators.Children.Add(new WholeRows(
            _indicators, () => _indicators.GetRealizedContainers().FirstOrDefault()?.DesiredSize.Height ?? 0));

        // The watchlist gives way first, then the properties, then the
        // indicators: two symbols under the headers, two indicators and
        // two properties stay in sight in the shortest window, where
        // the three leasts fill the column to the pixel.
        var column = new SideColumn
        {
            Least = new[] { Chrome.Em(8.15), Chrome.Em(7.5), Chrome.Em(8.5) },
            GivingWay = new[] { 0, 2, 1 },
        };
        Control[] bodies = { _watchlist, indicators, propertiesScroll };
        for (int i = 0; i < bodies.Length; i++)
        {
            var section = new SideSection(Fxpa.Core.Session.SideColumnSplit.Sections[i], bodies[i]);
            _sections.Add(section);
            column.Children.Add(section);
        }

        // The handle beside the column draws the line between it and the chart.
        return new Border { ClipToBounds = true, Child = column };
    }

    /// <summary>
    /// One row of the indicator list: the indicator's short name and
    /// settings, and a mark that removes it. The tooltip has the title
    /// whole, for a row too narrow for it, and the indicator's full name.
    /// </summary>
    private Control BuildIndicatorRow(IndicatorRow row)
    {
        var title = new TextBlock
        {
            Text = row.Title,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(title, row.Title + "\n" + row.FullName);
        row.TitleChanged = text =>
        {
            title.Text = text;
            ToolTip.SetTip(title, text + "\n" + row.FullName);
        };

        var remove = new Button
        {
            Width = Chrome.Em(1.5),
            Height = Chrome.Em(1.5),
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        remove.Classes.Add("remove");
        remove.Content = ToolIcons.For(remove, ToolIcons.Close, ems: 0.8);
        ToolTip.SetTip(remove, "Remove " + row.Title);
        remove.Click += (_, _) => _editor.RemoveAt(_rows.IndexOf(row));

        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        line.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(remove, 1);
        line.Children.Add(title);
        line.Children.Add(remove);
        return line;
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
    /// surface back from a selected drawing. A press on the row's remove
    /// mark is the mark's own. A shut section stays shut on a press, the
    /// trader having shut it; a double-click asks for the properties, and
    /// opens their section.
    /// </summary>
    private void OnIndicatorRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_indicators).Properties.IsLeftButtonPressed
            || e.Source is not Visual source
            || source.FindAncestorOfType<Button>(includeSelf: true) is not null
            || source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { } row)
        {
            return;
        }

        int pressed = _indicators.IndexFromContainer(row);
        if (pressed >= 0 && pressed == _editor.SelectedIndex)
        {
            _editor.Select(pressed);
        }

        if (e.ClickCount == 2)
        {
            _sections[2].IsOpen = true;
        }
    }

    /// <summary>
    /// Writes the indicator list and the row it has selected. The rows
    /// are replaced only when the indicators themselves changed: a changed
    /// setting rewords its row where it stands, so the list is not rebuilt
    /// under the trader. Neither write reaches the selection handler: the
    /// handler acts on the trader's pick, not on the workspace's own
    /// write. Replacing the list's source clears the selection and
    /// restores it, and the handler would read both of those transient
    /// states as the trader's choice.
    /// </summary>
    private void ApplyList()
    {
        IReadOnlyList<string> names = _editor.IndicatorNames;
        IReadOnlyList<string> titles = _editor.IndicatorTitles;
        _writing = true;
        try
        {
            if (!SameNames(names))
            {
                _shown = names;
                _rows.Clear();
                for (int i = 0; i < names.Count; i++)
                {
                    _rows.Add(new IndicatorRow(titles[i], names[i]));
                }

                _indicators.ItemsSource = new List<IndicatorRow>(_rows);
            }
            else
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Reword(titles[i]);
                }
            }

            if (_indicators.SelectedIndex != _editor.SelectedIndex)
            {
                _indicators.SelectedIndex = _editor.SelectedIndex;
            }

            _noIndicators.IsVisible = names.Count == 0;
            _indicators.IsVisible = names.Count > 0;
            _sections[IndicatorsSection].Count = names.Count;
        }
        finally
        {
            _writing = false;
        }
    }

    /// <summary>Whether the list already shows these indicators.</summary>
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
    /// number, a drop-down for the moving-average type, a field that
    /// opens the colour picker for a colour, a text field for a wording,
    /// and plain text for a value that is only shown. The rewrite's own
    /// control shapes; the picker stands for the colour dialog the
    /// source's pen control opens. The rows are built when the subject
    /// changes, so a change under the trader's cursor does not replace
    /// the control they are typing in.
    /// </summary>
    private void BuildPropertyRows()
    {
        string subject = _editor.PropertiesSubject;
        _subject.Text = subject.Length == 0 ? NothingSelected : subject;
        _subject.Foreground = subject.Length == 0 ? Chrome.Muted : Foreground;
        _subject.FontWeight = subject.Length == 0 ? FontWeight.Normal : FontWeight.SemiBold;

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

            var row = new Grid { Margin = new Thickness(0, 1), Height = PropertyRowHeight };
            row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Chrome.Em(7.2))));
            row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var label = new TextBlock
            {
                Text = _editor.PropertyLabel(index),
                Foreground = Chrome.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, Chrome.Em(0.3), 0),
            };
            ToolTip.SetTip(label, label.Text);
            row.Children.Add(label);

            Control editor;
            if (property.Kind == IndicatorPropertyKind.ReadOnly)
            {
                editor = new TextBlock { Text = _editor.PropertyText(index), VerticalAlignment = VerticalAlignment.Center };
            }
            else if (property.Kind == IndicatorPropertyKind.Number)
            {
                var box = new NumericUpDown
                {
                    Minimum = decimal.MinValue,
                    Maximum = decimal.MaxValue,
                    Value = ToDecimal(property.Value),
                    MinHeight = 0,
                    Padding = new Thickness(Chrome.Em(0.3), 0),
                    VerticalContentAlignment = VerticalAlignment.Center,
                };
                box.ValueChanged += (_, _) => WriteProperty(properties, captured, box.Value);
                editor = box;
            }
            else if (property.Kind == IndicatorPropertyKind.MovingAverageType)
            {
                var box = new ComboBox
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    MinHeight = 0,
                    Padding = new Thickness(Chrome.Em(0.3), 1),
                };
                foreach (object choice in property.Choices)
                {
                    box.Items.Add(choice);
                }

                box.SelectedItem = property.Value;
                box.SelectionChanged += (_, _) => WriteProperty(properties, captured, box.SelectedItem);
                editor = box;
            }
            else if (property.Kind == IndicatorPropertyKind.Colour)
            {
                editor = new ColourField(
                    () => property.Value as string ?? string.Empty,
                    colour => WriteProperty(properties, captured, colour));
            }
            else
            {
                var box = new TextBox
                {
                    Text = property.Value as string ?? string.Empty,
                    MinHeight = 0,
                    Padding = new Thickness(Chrome.Em(0.3), 1),
                };
                box.TextChanged += (_, _) => WriteProperty(properties, captured, box.Text);
                editor = box;
            }

            editor.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(editor, 1);
            row.Children.Add(editor);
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

    /// <summary>A property's row: as high as its tallest field, the colour's.</summary>
    public static double PropertyRowHeight => Chrome.Em(2);

    private static decimal? ToDecimal(object? value)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// One row of the indicator list. It is the same object for as long
    /// as its indicator is in the list, and is reworded in place.
    /// </summary>
    private sealed class IndicatorRow
    {
        public IndicatorRow(string title, string fullName)
        {
            Title = title;
            FullName = fullName;
        }

        public string Title { get; private set; }

        public string FullName { get; }

        public Action<string>? TitleChanged { get; set; }

        public void Reword(string title)
        {
            if (title == Title)
            {
                return;
            }

            Title = title;
            TitleChanged?.Invoke(title);
        }

        public override string ToString() => Title;
    }
}
