using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Fxpa.App;

/// <summary>
/// The tool row's line. In a window too narrow for every tool, the
/// groups named as able to give way leave the row, the first named
/// first, and a button at the row's end opens a menu of what has left:
/// the row stays one line, as the source's tool strip does with its
/// chevron. Narrower than the smallest window a trader can make, what
/// is left wraps.
/// </summary>
internal sealed class ToolRow : WrapPanel
{
    private readonly List<(Control[] Tools, MenuItem[] StandIns)> _givingWay = new();
    private readonly Dictionary<Control, double> _across = new();
    private readonly MenuFlyout _left = new() { Placement = PlacementMode.BottomEdgeAlignedRight };

    public ToolRow(Button more)
    {
        Orientation = Orientation.Horizontal;
        More = more;
        More.Flyout = _left;
    }

    /// <summary>
    /// Opens the menu of the tools that have left the row. It is the
    /// row's last control, and is shown only while some have left.
    /// </summary>
    public Button More { get; }

    /// <summary>
    /// Names a group of the row's tools that gives way when the row is
    /// too narrow, and the menu items that then stand in for it.
    /// </summary>
    public void GivesWay(Control[] tools, params MenuItem[] standIns)
    {
        _givingWay.Add((tools, standIns));
        foreach (MenuItem standIn in standIns)
        {
            _left.Items.Add(standIn);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double row = 0;
        foreach (Control tool in Children)
        {
            row += ReferenceEquals(tool, More) ? 0 : Across(tool);
        }

        int leaving = 0;
        if (row > availableSize.Width)
        {
            row += Across(More);
            while (leaving < _givingWay.Count && row > availableSize.Width)
            {
                foreach (Control tool in _givingWay[leaving].Tools)
                {
                    row -= _across[tool];
                }

                leaving++;
            }
        }

        for (int group = 0; group < _givingWay.Count; group++)
        {
            bool onTheRow = group >= leaving;
            foreach (Control tool in _givingWay[group].Tools)
            {
                tool.IsVisible = onTheRow;
            }

            foreach (MenuItem standIn in _givingWay[group].StandIns)
            {
                standIn.IsVisible = !onTheRow;
            }
        }

        More.IsVisible = leaving > 0;
        return base.MeasureOverride(availableSize);
    }

    /// <summary>
    /// How much of the row a tool takes. One that has left the row
    /// measures as nothing, so its width is kept from when it was on it.
    /// </summary>
    private double Across(Control tool)
    {
        if (tool.IsVisible)
        {
            tool.Measure(Size.Infinity);
            _across[tool] = tool.DesiredSize.Width;
        }

        return _across.GetValueOrDefault(tool);
    }
}
