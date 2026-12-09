using System;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Contracts for the pane model: the panes share one horizontal axis,
/// keep their own vertical scale, share one left margin and draw their
/// bars with the main pane's item pitch.
/// </summary>
public class ChartPaneModelTests
{
    [Fact]
    public void A_sub_pane_copies_the_main_panes_horizontal_scale_and_translation()
    {
        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));
        ChartPaneModel main = chart.MainPane;
        main.Transform.ScaleDrawingSpaceTransform(13f, 2f);
        main.Transform.TranslateDrawingSpaceTransform(40f, 500f);

        ChartPaneModel sub = chart.AddSubPane("sub");
        sub.Transform.ScaleDrawingSpaceTransform(0.5f, 9f);
        sub.Transform.TranslateDrawingSpaceTransform(-17f, 3f);

        float[] subBefore = sub.Transform.DrawingSpaceTransform.Elements;
        chart.SynchronizePanes();

        float[] mainElements = main.Transform.DrawingSpaceTransform.Elements;
        float[] subElements = sub.Transform.DrawingSpaceTransform.Elements;

        Assert.Equal(mainElements[0], subElements[0], 5); // the horizontal scale is copied
        Assert.Equal(mainElements[4], subElements[4], 5); // the horizontal translation is copied

        Assert.Equal(subBefore[3], subElements[3], 5);   // the vertical scale is untouched
        Assert.Equal(subBefore[5], subElements[5], 5);   // the vertical translation is untouched
        Assert.Equal(-9f, subElements[3], 5);
    }

    [Fact]
    public void All_panes_share_the_widest_left_margin()
    {
        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));
        chart.MainPane.LeftMargin = 40;

        ChartPaneModel sub = chart.AddSubPane("sub");
        sub.LeftMargin = 60;

        Assert.Equal(60, chart.SharedLeftMargin);

        sub.LeftMargin = 20;
        Assert.Equal(40, chart.SharedLeftMargin);
    }

    [Fact]
    public void A_sub_pane_inherits_the_main_panes_item_pitch()
    {
        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));
        chart.MainPane.ItemWidth = 12f;
        chart.MainPane.ItemMargin = 2f;

        ChartPaneModel sub = chart.AddSubPane("sub");
        Assert.Equal(12f, sub.ItemWidth, 5);
        Assert.Equal(2f, sub.ItemMargin, 5);

        // A sub pane that changes its own pitch afterwards is corrected on
        // the next synchronisation.
        sub.ItemWidth = 6f;
        sub.InheritItemMetricsFrom(chart.MainPane);
        Assert.Equal(12f, sub.ItemWidth, 5);
    }
}
