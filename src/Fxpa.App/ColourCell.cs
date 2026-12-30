using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Fxpa.Core.Charting;

namespace Fxpa.App;

/// <summary>
/// One colour of the picker: a square of it that a click chooses. The
/// colour now in use is ringed in black and white, which shows on any
/// colour; the one the pointer or the keys are on is edged darker.
/// </summary>
public sealed class ColourCell : Control
{
    public const double Side = 21;

    private static readonly IBrush Edge = Chrome.Line;
    private static readonly IBrush EdgeUnder = new SolidColorBrush(Color.Parse("#333333"));

    private readonly IBrush _fill;
    private bool _current;
    private bool _pressed;
    private bool _reachedByKeys;

    public ColourCell(PaletteColour colour)
    {
        Colour = colour;
        _fill = new SolidColorBrush(Color.Parse(colour.Code));
        Width = Side;
        Height = Side;
        Margin = new Thickness(1.5);
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, colour.Name + "  " + colour.Code);
    }

    public PaletteColour Colour { get; }

    /// <summary>A click on the cell, or Enter or the space bar with the keys on it.</summary>
    public event Action<ColourCell>? Chosen;

    /// <summary>Whether this is the colour now in use.</summary>
    public bool IsCurrent
    {
        get => _current;
        set
        {
            _current = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        var whole = new Rect(Bounds.Size);
        if (_current)
        {
            context.FillRectangle(Brushes.Black, whole);
            context.FillRectangle(Brushes.White, whole.Deflate(2));
            context.FillRectangle(_fill, whole.Deflate(3));
            return;
        }

        bool under = IsPointerOver || (IsFocused && _reachedByKeys);
        context.FillRectangle(under ? EdgeUnder : Edge, whole);
        context.FillRectangle(_fill, whole.Deflate(under ? 2 : 1));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsFocusedProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _reachedByKeys = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressed = true;
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        bool chosen = _pressed && new Rect(Bounds.Size).Contains(e.GetPosition(this));
        _pressed = false;
        if (chosen)
        {
            e.Handled = true;
            Chosen?.Invoke(this);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            Chosen?.Invoke(this);
        }
    }
}
