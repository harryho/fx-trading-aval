using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Fxpa.Core.Charting;

namespace Fxpa.App;

/// <summary>
/// The handle between the chart and the tabs under it: a bar across the
/// window in the grey of the bars between the chart's panes, with a row
/// of dots at its middle to show that it can be taken hold of. A drag
/// on it reports how far the pointer has risen since the press, and a
/// double-click asks for the tabs' own height back. While the window
/// has no room to give, it keeps the arrow and says why.
/// </summary>
public sealed class TabsHandle : Control
{
    public const double BarHeight = 7;

    public const int Dots = 9;

    private const double DotSize = 3;
    private const double DotPitch = 7;
    private const string MovesTip = "Drag to show more orders, or fewer. Double-click for three rows again.";
    private const string StuckTip = "No room to show more orders: make the window taller.";

    private static readonly IBrush Plain = new SolidColorBrush(Color.Parse(PaneSplitters.Fill));
    private static readonly IBrush Lit = new SolidColorBrush(Color.Parse("#DCE9F8"));
    private static readonly IBrush Edge = new SolidColorBrush(Color.Parse(PaneSplitters.Edge));

    private Cursor? _resize;
    private bool _canMove;
    private bool _dragging;
    private double _pressedAt;

    public TabsHandle()
    {
        Height = BarHeight;
        ToolTip.SetTip(this, StuckTip);
    }

    /// <summary>A press that starts a drag.</summary>
    public event Action? DragStarted;

    /// <summary>The pointer's rise since the press, in pixels; a fall is below nought.</summary>
    public event Action<double>? Dragged;

    /// <summary>A double-click.</summary>
    public event Action? ResetRequested;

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
            Cursor = value ? _resize ??= new Cursor(StandardCursorType.SizeNorthSouth) : null;
            ToolTip.SetTip(this, value ? MovesTip : StuckTip);
            InvalidateVisual();
        }
    }

    /// <summary>Whether the handle is lit: the pointer is on it or dragging it, and it can move.</summary>
    public bool IsHot => _canMove && (IsPointerOver || _dragging);

    /// <summary>What the bar is filled with.</summary>
    public IBrush Fill => IsHot ? Lit : Plain;

    /// <summary>What the dots are drawn in.</summary>
    public IBrush GripInk => IsHot ? Chrome.Accent : Chrome.Muted;

    public override void Render(DrawingContext context)
    {
        double width = Bounds.Width;
        context.FillRectangle(Fill, new Rect(0, 0, width, BarHeight));
        context.FillRectangle(Edge, new Rect(0, 0, width, 1));
        context.FillRectangle(Edge, new Rect(0, BarHeight - 1, width, 1));

        double left = Math.Round((width - ((Dots - 1) * DotPitch + DotSize)) / 2);
        double top = (BarHeight - DotSize) / 2;
        for (int dot = 0; dot < Dots; dot++)
        {
            context.FillRectangle(GripInk, new Rect(left + dot * DotPitch, top, DotSize, DotSize));
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty)
        {
            InvalidateVisual();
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
        // under it as the tabs grow.
        _pressedAt = WindowY(e);
        _dragging = true;
        e.Pointer.Capture(this);
        DragStarted?.Invoke();
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging)
        {
            Dragged?.Invoke(_pressedAt - WindowY(e));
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
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    private void EndDrag()
    {
        if (_dragging)
        {
            _dragging = false;
            InvalidateVisual();
        }
    }

    private double WindowY(PointerEventArgs e) => e.GetPosition(TopLevel.GetTopLevel(this)).Y;
}
