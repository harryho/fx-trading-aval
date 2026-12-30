using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// Gives a list's scroller whole rows only, and keeps a row's top at
/// the scroller's top whatever moved the rows: the wheel, which turns
/// one row a notch, the bar, a key, or a row brought into sight. No row
/// is cut above or below. The rows follow the bar's thumb while it is
/// held, and come to rest when it is let go. The list says how high
/// one of its rows is.
/// </summary>
internal sealed class WholeRows : Decorator
{
    private readonly Func<double> _rowHeight;
    private ScrollViewer? _scroll;
    private bool _thumbHeld;

    public WholeRows(Control list, Func<double> rowHeight)
    {
        _rowHeight = rowHeight;
        Child = list;
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);

        // A hand moves the thumb less than half a row between two
        // readings of the pointer: rows put back at each would never
        // leave the row they are on.
        AddHandler(Thumb.DragStartedEvent, (_, _) => _thumbHeld = true, handledEventsToo: true);
        AddHandler(Thumb.DragCompletedEvent, OnThumbLetGo, handledEventsToo: true);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // The rows are measured with the list, so how high one is is
        // known only after. A list that then wants a part of a row is
        // measured again in the whole rows of what it wanted, so that
        // what stands under the list stands under a row, and the
        // scroller knows how much of the rows it shows.
        Size wanted = base.MeasureOverride(availableSize);
        double whole = RowWindow.Whole(wanted.Height, _rowHeight());
        return whole < wanted.Height ? base.MeasureOverride(availableSize.WithHeight(whole)) : wanted;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(new Rect(0, 0, finalSize.Width, RowWindow.Whole(finalSize.Height, _rowHeight())));
        if (_scroll is null && Scroller() is { } found)
        {
            _scroll = found;
            found.ScrollChanged += (_, _) => Rest();
        }

        return finalSize;
    }

    // A list box keeps its scroller inside itself, and has none before
    // it is first laid out.
    private ScrollViewer? Scroller()
        => Child as ScrollViewer ?? Child?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

    private double Last => _scroll is null ? 0 : _scroll.Extent.Height - _scroll.Viewport.Height;

    private void OnThumbLetGo(object? sender, VectorEventArgs e)
    {
        _thumbHeld = false;
        Rest();
    }

    private void Rest()
    {
        if (_scroll is null || _thumbHeld)
        {
            return;
        }

        double rest = RowWindow.Rest(_scroll.Offset.Y, _rowHeight(), Last);
        if (Math.Abs(rest - _scroll.Offset.Y) > 0.01)
        {
            _scroll.Offset = _scroll.Offset.WithY(rest);
        }
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        double row = _rowHeight();
        if (_scroll is null || row <= 0)
        {
            return;
        }

        _scroll.Offset = _scroll.Offset.WithY(RowWindow.Step(_scroll.Offset.Y, row, -Math.Sign(e.Delta.Y), Last));
        e.Handled = true;
    }
}
