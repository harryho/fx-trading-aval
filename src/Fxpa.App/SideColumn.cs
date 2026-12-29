using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace Fxpa.App;

/// <summary>
/// Stacks the side column's sections from the top at their own heights.
/// In a window too short for them all they give way in a stated order,
/// each down to its least height and each scrolling what it can no
/// longer show.
/// </summary>
internal sealed class SideColumn : Panel
{
    private double[] _heights = Array.Empty<double>();

    /// <summary>The least height of each section, in the sections' order.</summary>
    public IReadOnlyList<double> Least { get; init; } = Array.Empty<double>();

    /// <summary>The sections' indexes, the first to give way first.</summary>
    public IReadOnlyList<int> GivingWay { get; init; } = Array.Empty<int>();

    protected override Size MeasureOverride(Size availableSize)
    {
        var natural = new double[Children.Count];
        double total = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(availableSize.Width, double.PositiveInfinity));
            natural[i] = Children[i].DesiredSize.Height;
            total += natural[i];
        }

        _heights = (double[])natural.Clone();
        double over = double.IsInfinity(availableSize.Height) ? 0 : total - availableSize.Height;
        foreach (int section in GivingWay)
        {
            if (over <= 0 || section >= natural.Length)
            {
                continue;
            }

            double least = section < Least.Count ? Math.Min(natural[section], Least[section]) : natural[section];
            double given = Math.Min(over, natural[section] - least);
            _heights[section] -= given;
            over -= given;
        }

        double width = 0;
        double height = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            // Only a section that gave way is measured again, in the
            // height it is left. One at its own height stays measured
            // without a limit, so that when it grows the column hears
            // of it and shares the height out again.
            if (_heights[i] < natural[i])
            {
                Children[i].Measure(new Size(availableSize.Width, _heights[i]));
            }

            width = Math.Max(width, Children[i].DesiredSize.Width);
            height += _heights[i];
        }

        return new Size(width, double.IsInfinity(availableSize.Height) ? height : Math.Min(height, availableSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double top = 0;
        for (int i = 0; i < Children.Count && i < _heights.Length; i++)
        {
            Children[i].Arrange(new Rect(0, top, finalSize.Width, _heights[i]));
            top += _heights[i];
        }

        return finalSize;
    }
}
