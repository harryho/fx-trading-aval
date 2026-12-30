using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Charting;

namespace Fxpa.App;

/// <summary>
/// What the colour field opens: the palette's colours in rows, each
/// chosen by one click, and under them a field for a colour typed as a
/// code. The arrow keys walk the rows, and Enter chooses.
/// </summary>
public sealed class ColourPicker : StackPanel
{
    private readonly List<ColourCell> _cells = new();
    private readonly UniformGrid _rows = new() { Columns = ColourPalette.Columns };
    private readonly TextBox _custom = new();
    private readonly Border _typed = new();
    private readonly Button _apply = new();

    public ColourPicker()
    {
        KeyboardNavigation.SetTabNavigation(_rows, KeyboardNavigationMode.Once);
        foreach (PaletteColour colour in ColourPalette.Presets)
        {
            var cell = new ColourCell(colour);
            cell.Chosen += chosen => Picked?.Invoke(chosen.Colour.Code);
            _cells.Add(cell);
            _rows.Children.Add(cell);
        }

        _custom.Width = Chrome.Em(5.4);
        _custom.MaxLength = 7;
        _custom.MinHeight = 0;
        _custom.Padding = new Thickness(Chrome.Em(0.3), 1);
        _custom.VerticalAlignment = VerticalAlignment.Center;
        _custom.TextChanged += (_, _) => ShowTyped();
        _custom.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                PickTyped();
            }
        };
        ToolTip.SetTip(_custom, "Six hex digits, such as #2981E7.");

        _typed.Width = ColourCell.Side;
        _typed.Height = ColourCell.Side;
        _typed.BorderBrush = Chrome.Line;
        _typed.BorderThickness = new Thickness(1);
        _typed.Margin = new Thickness(Chrome.Em(0.3), 0);
        _typed.VerticalAlignment = VerticalAlignment.Center;

        _apply.Content = "Apply";
        _apply.MinHeight = 0;
        _apply.Padding = new Thickness(Chrome.Em(0.5), 1);
        _apply.VerticalAlignment = VerticalAlignment.Center;
        _apply.Click += (_, _) => PickTyped();

        var customRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(1.5, Chrome.Em(0.4), 1.5, 0),
        };
        customRow.Children.Add(new TextBlock
        {
            Text = "Custom",
            Foreground = Chrome.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, Chrome.Em(0.4), 0),
        });
        customRow.Children.Add(_custom);
        customRow.Children.Add(_typed);
        customRow.Children.Add(_apply);

        Children.Add(_rows);
        Children.Add(customRow);
    }

    /// <summary>A colour chosen: a cell clicked, or a typed code applied.</summary>
    public event Action<string>? Picked;

    public IReadOnlyList<ColourCell> Cells => _cells;

    /// <summary>The field a colour is typed into as a code.</summary>
    public TextBox Custom => _custom;

    /// <summary>The square beside the field, filled with the typed code while it is a colour.</summary>
    public Border Preview => _typed;

    /// <summary>The button that applies the typed code; live while the code is a colour.</summary>
    public Button Apply => _apply;

    /// <summary>
    /// Shows the colour now in use: its cell is ringed, where it is one
    /// of the palette's, and its code stands in the custom field.
    /// </summary>
    public void Show(string colour)
    {
        int current = ColourPalette.IndexOf(colour);
        for (int i = 0; i < _cells.Count; i++)
        {
            _cells[i].IsCurrent = i == current;
        }

        _custom.Text = colour;
        ShowTyped();

        // The flyout gives the keys to the rows' own stop as it opens,
        // so the cell the keys start on is named as that stop.
        KeyboardNavigation.SetTabOnceActiveElement(_rows, _cells[Math.Max(current, 0)]);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int from = _cells.FindIndex(cell => cell.IsFocused);
        int step = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -ColourPalette.Columns,
            Key.Down => ColourPalette.Columns,
            _ => 0,
        };
        if (from < 0 || step == 0)
        {
            return;
        }

        e.Handled = true;
        int to = from + step;
        if (to >= 0 && to < _cells.Count)
        {
            _cells[to].Focus(NavigationMethod.Directional);
        }
    }

    private void ShowTyped()
    {
        string? typed = ColourCode.Read(_custom.Text);
        _apply.IsEnabled = typed is not null;
        _typed.Background = typed is null ? null : new SolidColorBrush(Color.Parse(typed));
    }

    private void PickTyped()
    {
        string? typed = ColourCode.Read(_custom.Text);
        if (typed is not null)
        {
            Picked?.Invoke(typed);
        }
    }
}
