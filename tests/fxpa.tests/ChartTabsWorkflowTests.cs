using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The open charts' tabs in the window, worked by the trader's hand: a
/// double-click on a watchlist row and File › New chart open a tab, a
/// click on a tab shows its chart, Ctrl+Tab and Ctrl+Shift+Tab go round,
/// and Ctrl+F4, the tab's close mark and File › Close chart close one -
/// never the last. A chart shown again is not loaded or computed again.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class ChartTabsWorkflowTests
{
    /// <summary>
    /// What showing another tab may take from the managed heap: no more
    /// than one whole paint of the chart may.
    /// </summary>
    private const long SwitchBudget = 2 * 1024 * 1024;

    private static string[] Titles(WindowStage stage)
        => Enumerable.Range(0, stage.Workspace.ChartTabs.Count).Select(stage.Workspace.ChartTabs.Title).ToArray();

    private static MenuItem FileItem(WindowStage stage, string header)
    {
        MenuItem file = stage.ChooseFromMenu("File");
        MenuItem item = file.Items.OfType<MenuItem>().Single(entry => (entry.Header as string)?.Replace("_", string.Empty) == header);
        stage.Key(PhysicalKey.Escape);
        stage.Key(PhysicalKey.Escape);
        return item;
    }

    [Fact]
    public void Charts_open_in_tabs_under_the_chart_are_shown_by_a_click_and_by_the_keys_and_close_to_the_last()
    {
        WindowStage.Run("tabs", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            ChartTabs tabs = workspace.ChartTabs;
            double chartHigh = stage.Chart.Bounds.Height;

            // One chart: no strip, and the chart keeps the height.
            Assert.False(tabs.IsVisible);
            Assert.False(FileItem(stage, "Close chart").IsEnabled);

            stage.DoubleClick(workspace.Watchlist.RowOf("EURUSD")!);
            Assert.True(tabs.IsVisible);
            Assert.True(stage.IsOnTheWindow(tabs));
            Assert.Equal(new[] { "GBPUSD · M1", "EURUSD · M1" }, Titles(stage));
            Assert.Equal(1, tabs.Active);
            Assert.Equal(Symbol.EURUSD, workspace.Editor.Session!.Symbol);

            // Only the pound's history is bundled: the chart opened says why it is empty.
            Assert.StartsWith("Failed data load: ", workspace.FailureText);
            Assert.True(stage.Bottom(stage.Chart) <= stage.Top(tabs) + 0.5, "the tabs are not under the chart");
            Assert.True(stage.Chart.Bounds.Height < chartHigh);
            Assert.True(FileItem(stage, "Close chart").IsEnabled);
            stage.Shot("two-tabs");

            stage.Click(tabs.Tab(0));
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(0, tabs.Active);
            Assert.StartsWith("GBPUSD · M1", workspace.SummaryText);

            stage.ChooseFromMenu("File", "New chart", "USDCHF");
            Assert.Equal(new[] { "GBPUSD · M1", "EURUSD · M1", "USDCHF · M1" }, Titles(stage));
            Assert.Equal(2, tabs.Active);
            stage.Shot("three-tabs");

            stage.Key(PhysicalKey.Tab, RawInputModifiers.Control);
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            stage.Key(PhysicalKey.Tab, RawInputModifiers.Control | RawInputModifiers.Shift);
            Assert.Equal(Symbol.USDCHF, workspace.Editor.Session!.Symbol);

            // A tab not shown closed by its mark leaves the chart shown alone.
            stage.ChooseFromMenu("File", "New chart", "AUDUSD");
            stage.Click(tabs.Tab(0));
            stage.Click(tabs.CloseButton(2));
            Assert.Equal(new[] { "GBPUSD · M1", "EURUSD · M1", "AUDUSD · M1" }, Titles(stage));
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(0, tabs.Active);
            stage.Click(tabs.CloseButton(2));
            stage.Click(tabs.Tab(0));
            stage.ChooseFromMenu("File", "New chart", "USDCHF");
            Assert.Equal(new[] { "GBPUSD · M1", "EURUSD · M1", "USDCHF · M1" }, Titles(stage));
            Assert.Equal(Symbol.USDCHF, workspace.Editor.Session!.Symbol);

            // The chart shown closed gives way to the one on its left,
            // being the last; a tab's close mark closes its own chart.
            stage.Key(PhysicalKey.F4, RawInputModifiers.Control);
            Assert.Equal(new[] { "GBPUSD · M1", "EURUSD · M1" }, Titles(stage));
            Assert.Equal(Symbol.EURUSD, workspace.Editor.Session!.Symbol);

            stage.Click(tabs.CloseButton(1));
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.False(tabs.IsVisible);
            Assert.Equal(chartHigh, stage.Chart.Bounds.Height, 1);

            // The last chart stays, whichever way the trader asks.
            stage.Key(PhysicalKey.F4, RawInputModifiers.Control);
            Assert.Equal(new[] { Symbol.GBPUSD }, workspace.Editor.Tabs);
            Assert.False(FileItem(stage, "Close chart").IsEnabled);
            stage.Shot("one-again");
        });
    }

    [Fact]
    public void A_chart_shown_again_by_its_tab_is_not_loaded_or_computed_again_and_the_switch_is_light()
    {
        WindowStage.Run("tabs-switch", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            AnalysisSession pound = stage.Session;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            IReadOnlyList<Bar> bars = pound.Bars;
            double[] values = pound.Indicators[0].Outputs[0].Values;

            stage.ChooseFromMenu("File", "New chart", "EURUSD");
            AnalysisSession euro = workspace.Editor.Session!;
            Assert.NotSame(pound, euro);

            stage.Click(workspace.ChartTabs.Tab(0));
            Assert.Same(pound, workspace.Editor.Session);
            Assert.Same(bars, pound.Bars);
            Assert.Same(values, pound.Indicators[0].Outputs[0].Values);
            Assert.Single(workspace.Editor.IndicatorTitles);

            for (int warm = 0; warm < 4; warm++)
            {
                stage.Key(PhysicalKey.Tab, RawInputModifiers.Control);
            }

            const int switches = 10;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < switches; i++)
            {
                stage.Key(PhysicalKey.Tab, RawInputModifiers.Control);
            }

            long aSwitch = (GC.GetAllocatedBytesForCurrentThread() - before) / switches;
            Assert.Same(bars, pound.Bars);
            Assert.Same(values, pound.Indicators[0].Outputs[0].Values);
            Assert.True(aSwitch < SwitchBudget, $"a switch of tabs took {aSwitch:N0} bytes; the budget is {SwitchBudget:N0}");
        });
    }

    [Fact]
    public void A_chart_closed_and_opened_again_from_the_watchlist_has_its_indicator_as_it_was()
    {
        WindowStage.Run("tabs-reopen", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            stage.DoubleClick(workspace.Watchlist.RowOf("EURUSD")!);
            stage.Click(workspace.ChartTabs.Tab(0));
            Assert.Single(workspace.Editor.IndicatorTitles);

            stage.Click(workspace.ChartTabs.CloseButton(0));
            Assert.Equal(Symbol.EURUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(new[] { Symbol.EURUSD }, workspace.Editor.Tabs);
            Assert.Empty(workspace.Editor.IndicatorTitles);

            stage.DoubleClick(workspace.Watchlist.RowOf("GBPUSD")!);
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(new[] { Symbol.EURUSD, Symbol.GBPUSD }, workspace.Editor.Tabs);
            Assert.Equal(new[] { "RSI (14)" }, workspace.Editor.IndicatorTitles);
            stage.Shot("reopened");
        });
    }
}
