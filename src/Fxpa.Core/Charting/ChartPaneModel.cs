using System;
using System.Collections.Generic;

namespace Fxpa.Core.Charting;

/// <summary>
/// What a right-drag does in a pane. The source sets a newly created
/// slave pane's right-drag to horizontal zoom; the selection rectangle
/// and its drag-zoom stay out of the rewrite, so only the mode is
/// carried.
/// </summary>
public enum PaneRightDragMode
{
    None,
    HorizontalZoom,
}

/// <summary>
/// One pane of a chart: its own vertical scale, the horizontal scale it
/// shares with the main pane, the item pitch it draws its bars with and
/// the left margin it proposes.
/// </summary>
public sealed class ChartPaneModel
{
    public ChartPaneModel(string name, bool isMain)
    {
        Name = name;
        IsMain = isMain;
    }

    public string Name { get; }

    public bool IsMain { get; }

    public ChartTransform Transform { get; set; } = new();

    public float ItemWidth { get; set; } = 6f;

    public float ItemMargin { get; set; } = 2f;

    public int LeftMargin { get; set; }

    /// <summary>
    /// What the pane's right-drag does. The source sets a slave pane's to
    /// horizontal zoom when the pane is created.
    /// </summary>
    public PaneRightDragMode RightDragMode { get; set; } = PaneRightDragMode.None;

    /// <summary>
    /// Copies the main pane's horizontal scale and translation. The pane's
    /// own vertical scale and translation are left alone.
    /// </summary>
    public void SynchronizeXAxisWith(ChartPaneModel main)
        => Transform.SynchronizeDrawingSpaceXAxis(main.Transform);

    /// <summary>
    /// Takes the main pane's item pitch, so that the panes' series line
    /// up with each other.
    /// </summary>
    public void InheritItemMetricsFrom(ChartPaneModel main)
    {
        ItemWidth = main.ItemWidth;
        ItemMargin = main.ItemMargin;
    }
}

/// <summary>
/// A chart's panes: one main pane and any number of sub panes. They share
/// one horizontal axis, one left margin and one item pitch.
/// </summary>
public sealed class ChartModel
{
    private readonly List<ChartPaneModel> _subPanes = new();

    public ChartModel(ChartPaneModel mainPane)
    {
        MainPane = mainPane;
    }

    public ChartPaneModel MainPane { get; }

    public IReadOnlyList<ChartPaneModel> SubPanes => _subPanes;

    public ChartPaneModel AddSubPane(string name)
    {
        var pane = new ChartPaneModel(name, isMain: false);
        pane.InheritItemMetricsFrom(MainPane);
        _subPanes.Add(pane);
        return pane;
    }

    /// <summary>
    /// The shared left margin: the widest of the panes' own margins.
    /// </summary>
    public int SharedLeftMargin
    {
        get
        {
            int margin = MainPane.LeftMargin;
            foreach (ChartPaneModel pane in _subPanes)
            {
                margin = Math.Max(margin, pane.LeftMargin);
            }

            return margin;
        }
    }

    /// <summary>
    /// Every sub pane follows the main pane's horizontal scale and
    /// translation.
    /// </summary>
    public void SynchronizePanes()
    {
        foreach (ChartPaneModel pane in _subPanes)
        {
            pane.SynchronizeXAxisWith(MainPane);
        }
    }
}
