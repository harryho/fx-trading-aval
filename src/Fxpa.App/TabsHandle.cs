namespace Fxpa.App;

/// <summary>
/// The handle between the chart and the tabs under it, across the
/// window: dragged up it shows more orders, and down, fewer.
/// </summary>
public sealed class TabsHandle : GripHandle
{
    public const double BarHeight = 7;

    public const int Dots = 9;

    public TabsHandle()
        : base(
            across: true,
            BarHeight,
            Dots,
            "Drag to show more orders, or fewer. Double-click for three rows again. With the keyboard: Up, Down and Home.",
            "No room to show more orders: make the window taller.")
    {
    }
}

/// <summary>
/// The handle between the side column and the chart, the source's own
/// five pixels: dragged right it widens the column.
/// </summary>
public sealed class SideHandle : GripHandle
{
    public const double BarWidth = Fxpa.Core.Session.SideColumnSplit.HandleWidth;

    public const int Dots = 5;

    public SideHandle()
        : base(
            across: false,
            BarWidth,
            Dots,
            "Drag to widen the side column, or narrow it. Double-click for its own width again. With the keyboard: Right, Left and Home.",
            "No room to widen the side column: make the window wider.")
    {
    }
}
