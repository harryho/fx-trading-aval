using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Fxpa.App;

/// <summary>
/// A colour on the property surface: a swatch of it and its code, on a
/// button that opens the picker under it. A colour chosen there is
/// written at once and the picker closes; Esc, or a click elsewhere,
/// closes it with nothing changed.
/// </summary>
public sealed class ColourField : Button
{
    private readonly Func<string> _read;
    private readonly Border _swatch = new();
    private readonly TextBlock _code = new();
    private readonly ColourPicker _picker = new();
    private readonly Flyout _flyout = new();

    /// <param name="read">The colour as its owner now holds it.</param>
    /// <param name="write">Hands a chosen colour to its owner.</param>
    public ColourField(Func<string> read, Action<string> write)
    {
        _read = read;

        _swatch.Width = Chrome.Em(1.3);
        _swatch.Height = Chrome.Em(1.3);
        _swatch.BorderBrush = Chrome.Line;
        _swatch.BorderThickness = new Thickness(1);
        _swatch.VerticalAlignment = VerticalAlignment.Center;

        // A size smaller than the labels: the code is whole beside its
        // swatch even when the rows' scroll bar takes its share.
        _code.FontSize = Chrome.Em(0.9);
        _code.VerticalAlignment = VerticalAlignment.Center;
        _code.Margin = new Thickness(Chrome.Em(0.35), 0, Chrome.Em(0.2), 0);

        var opens = new Path
        {
            Data = Geometry.Parse("M0,0 L8,0 L4,5 Z"),
            Fill = Chrome.Muted,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var face = new Grid();
        face.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        face.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        face.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(_code, 1);
        Grid.SetColumn(opens, 2);
        face.Children.Add(_swatch);
        face.Children.Add(_code);
        face.Children.Add(opens);

        Content = face;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        MinHeight = 0;
        Padding = new Thickness(Chrome.Em(0.3), 2);
        ToolTip.SetTip(this, "Choose a colour.");

        _flyout.Content = _picker;
        _flyout.Placement = PlacementMode.BottomEdgeAlignedLeft;
        _flyout.Opened += (_, _) => _picker.Show(Colour);
        Flyout = _flyout;

        _picker.Picked += colour =>
        {
            write(colour);
            _flyout.Hide();
            ShowColour();
        };

        ShowColour();
    }

    /// <summary>The colour the field shows, as its code.</summary>
    public string Colour { get; private set; } = string.Empty;

    /// <summary>The square that is filled with the colour.</summary>
    public Border Swatch => _swatch;

    public ColourPicker Picker => _picker;

    /// <summary>Whether the picker is open under the field.</summary>
    public bool IsOpen => _flyout.IsOpen;

    private void ShowColour()
    {
        Colour = _read();
        _code.Text = Colour;
        if (Color.TryParse(Colour, out Color parsed))
        {
            _swatch.Background = new SolidColorBrush(parsed);
        }
    }
}
