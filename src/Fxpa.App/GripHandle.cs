using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Fxpa.Core.Charting;

namespace Fxpa.App;

/// <summary>
/// A bar the trader takes hold of to give one part of the window more
/// room and its neighbour less: in the grey of the bars between the
/// chart's panes, with a row of dots at its middle. A drag reports how
/// far the pointer has gone since the press, a double-click asks for
/// the first sizes back, and with the keyboard's focus on it the arrow
/// keys move it a step and Home does what the double-click does. A
/// press of the mouse gives it the keys only until the button comes
/// up: <see cref="LetGo"/> is where they are handed on. While the
/// window has no room to give, it keeps the arrow and says why.
/// </summary>
public abstract class GripHandle : Control
{
    private const double DotSize = 3;
    private const double DotPitch = 7;

    private static readonly IBrush Plain = new SolidColorBrush(Color.Parse(PaneSplitters.Fill));
    private static readonly IBrush Lit = new SolidColorBrush(Color.Parse("#DCE9F8"));
    private static readonly IBrush Edge = new SolidColorBrush(Color.Parse(PaneSplitters.Edge));

    private readonly bool _across;
    private readonly double _thickness;
    private readonly int _dots;
    private readonly string _movesTip;
    private readonly string _stuckTip;

    private Cursor? _resize;
    private bool _canMove;
    private bool _dragging;
    private double _pressedAt;

    /// <param name="across">Whether the bar lies across the window and moves up and down; otherwise it stands and moves sideways.</param>
    protected GripHandle(bool across, double thickness, int dots, string movesTip, string stuckTip)
    {
        _across = across;
        _thickness = thickness;
        _dots = dots;
        _movesTip = movesTip;
        _stuckTip = stuckTip;
        if (across)
        {
            Height = thickness;
        }
        else
        {
            Width = thickness;
        }

        Focusable = true;
        ToolTip.SetTip(this, stuckTip);
    }

    /// <summary>A press that starts a drag.</summary>
    public event Action? DragStarted;

    /// <summary>
    /// How far the pointer has gone since the press, in pixels: up for a
    /// bar that lies across, to the right for one that stands. The other
    /// way is below nought.
    /// </summary>
    public event Action<double>? Dragged;

    /// <summary>So many presses of an arrow key, in the direction a drag counts above nought.</summary>
    public event Action<int>? Stepped;

    /// <summary>A double-click, or Home.</summary>
    public event Action? ResetRequested;

    /// <summary>The mouse's button has come up from a press on the handle.</summary>
    public event Action? LetGo;

    /// <summary>Whether a drag has anywhere to go in the window as it is.</summary>
    public bool CanMove
    {
        get => _canMove;
        set
        {
            if (_canMove == value)
            {
                return;
            }

            _canMove = value;
            Cursor = value
                ? _resize ??= new Cursor(_across ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeWestEast)
                : null;
            ToolTip.SetTip(this, value ? _movesTip : _stuckTip);
            InvalidateVisual();
        }
    }

    /// <summary>Whether the handle is lit: it can move, and the pointer is on it or it has the keys, as it has all through a drag.</summary>
    public bool IsHot => _canMove && (IsPointerOver || IsFocused);

    /// <summary>What the bar is filled with.</summary>
    public IBrush Fill => IsHot ? Lit : Plain;

    /// <summary>What the dots are drawn in.</summary>
    public IBrush GripInk => IsHot ? Chrome.Accent : Chrome.Muted;

    public override void Render(DrawingContext context)
    {
        double length = _across ? Bounds.Width : Bounds.Height;
        context.FillRectangle(Fill, Along(0, 0, length, _thickness));
        context.FillRectangle(Edge, Along(0, 0, length, 1));
        context.FillRectangle(Edge, Along(0, _thickness - 1, length, 1));

        double first = Math.Round((length - ((_dots - 1) * DotPitch + DotSize)) / 2);
        double inset = (_thickness - DotSize) / 2;
        for (int dot = 0; dot < _dots; dot++)
        {
            context.FillRectangle(GripInk, Along(first + dot * DotPitch, inset, DotSize, DotSize));
        }
    }

    /// <summary>A rectangle given along the bar and across it.</summary>
    private Rect Along(double along, double acrossTheBar, double length, double thickness)
        => _across ? new Rect(along, acrossTheBar, length, thickness) : new Rect(acrossTheBar, along, thickness, length);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsFocusedProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        Key more = _across ? Key.Up : Key.Right;
        Key fewer = _across ? Key.Down : Key.Left;
        if (e.Key == Key.Home)
        {
            ResetRequested?.Invoke();
            e.Handled = true;
        }
        else if (e.Key == more || e.Key == fewer)
        {
            if (_canMove)
            {
                Stepped?.Invoke(e.Key == more ? 1 : -1);
            }

            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        e.Handled = true;
        if (e.ClickCount == 2)
        {
            ResetRequested?.Invoke();
            return;
        }

        if (!_canMove)
        {
            return;
        }

        // The pointer is measured on the window: the bar itself moves
        // under it as its neighbours change size.
        _pressedAt = OnTheWindow(e);
        _dragging = true;
        e.Pointer.Capture(this);
        DragStarted?.Invoke();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging)
        {
            Dragged?.Invoke(_across ? _pressedAt - OnTheWindow(e) : OnTheWindow(e) - _pressedAt);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            e.Pointer.Capture(null);
            EndDrag();
        }

        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            LetGo?.Invoke();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private void EndDrag() => _dragging = false;

    private double OnTheWindow(PointerEventArgs e)
    {
        Point at = e.GetPosition(TopLevel.GetTopLevel(this));
        return _across ? at.Y : at.X;
    }
}
