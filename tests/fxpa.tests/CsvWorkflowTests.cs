using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// CSV files in the window, worked through the File menu: Open CSV asks
/// for a file, then what its bars are, and charts them in the symbol's
/// tab; a file that cannot be charted is told and changes no chart; and
/// Export CSV writes the bars the chart shows. The platform's file
/// dialog is stood in for by the file the fact names.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class CsvWorkflowTests : IDisposable
{
    private readonly FactFolders _made = new();

    public void Dispose() => _made.Dispose();

    /// <summary>A click on a control of a dialog, delivered to the dialog's own window.</summary>
    private static void Click(Window dialog, Control control)
        => IndicatorPickerDriver.Click(dialog, IndicatorPickerDriver.Centre(control, dialog));

    private static void Choose(Window dialog, ComboBox box, int index)
    {
        Click(dialog, box);
        Assert.True(box.IsDropDownOpen, "the drop-down did not open");
        Click(dialog, box.ContainerFromIndex(index)!);
    }

    [Fact]
    public void Open_CSV_asks_what_the_bars_are_and_charts_them_in_the_symbols_tab_at_their_period()
    {
        string path = CsvFeedTests.Written(_made, "EURUSD_H1.csv", CsvFeedTests.Hourly(400));
        WindowStage.Run("csv-open", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            workspace.PickBarsFile = () => Task.FromResult<string?>(path);

            stage.ChooseFromMenu("File", "Open CSV…");
            OpenBarsDialog dialog = workspace.OpenBarsBox!;
            Assert.NotNull(dialog);
            Assert.True(dialog.IsVisible);
            Assert.Equal("Open bars from EURUSD_H1.csv", dialog.Title);
            Assert.Equal(Symbol.EURUSD, dialog.SymbolBox.SelectedItem);
            Assert.Equal(Interval.MIN60, dialog.PeriodBox.SelectedItem);
            Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(), text => text.Text?.StartsWith("400 bars, from 2010-12-01 00:00 to ", StringComparison.Ordinal) == true);
            stage.Shot("asked", dialog);

            Choose(dialog, dialog.SymbolBox, workspace.Editor.Symbols.ToList().IndexOf(Symbol.USDCHF));
            Assert.Equal(Symbol.USDCHF, dialog.SymbolBox.SelectedItem);
            Click(dialog, dialog.OpenButton);
            stage.Settle();

            Assert.Null(workspace.OpenBarsBox);
            AnalysisSession swiss = workspace.Editor.Session!;
            Assert.Equal(Symbol.USDCHF, swiss.Symbol);
            Assert.Equal(400, swiss.Bars.Count);
            Assert.Equal(Interval.MIN60, swiss.Period);
            Assert.Equal(path, swiss.FeedFile);
            Assert.Equal(new[] { Symbol.GBPUSD, Symbol.USDCHF }, workspace.Editor.Tabs);
            Assert.Equal("USDCHF · H1", workspace.ChartTabs.Title(1));
            Assert.Contains(path, ToolTip.GetTip(workspace.ChartTabs.Tab(1)) as string);
            Assert.StartsWith("USDCHF · H1 · 400 bars", workspace.SummaryText);
            Assert.Equal(string.Empty, workspace.FailureText);
            Assert.Equal(new[] { Interval.MIN60, Interval.MIN120, Interval.DAY1 }, workspace.PeriodChooser.ItemsSource!.Cast<Interval>());
            MenuItem periods = stage.ChooseFromMenu("Chart", "Period");
            Assert.Equal(
                new[] { "M1:False", "M3:False", "M5:False", "M15:False", "M30:False", "H1:True", "H2:True", "D1:True" },
                periods.Items.OfType<MenuItem>().Select(item => $"{(item.Header as string)?.Replace("_", string.Empty)}:{item.IsEnabled}"));
            stage.Key(PhysicalKey.Escape);
            stage.Key(PhysicalKey.Escape);
            stage.Key(PhysicalKey.Escape);
            stage.Shot("charted");
        });
    }

    [Fact]
    public void Cancel_leaves_every_chart_as_it_was_and_a_file_that_cannot_be_charted_is_told()
    {
        string folder = _made.Create("fxpa-csv-");
        string bad = Path.Combine(folder, "bad.csv");
        File.WriteAllLines(bad, new[] { "not,a,bar" });
        string good = CsvFeedTests.Written(_made, "GBPUSD_H1.csv", CsvFeedTests.Hourly(50));
        WindowStage.Run("csv-refused", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            AnalysisSession pound = stage.Session;
            IReadOnlyList<Bar> bars = pound.Bars;

            workspace.PickBarsFile = () => Task.FromResult<string?>(good);
            stage.ChooseFromMenu("File", "Open CSV…");
            Assert.Equal(Symbol.GBPUSD, workspace.OpenBarsBox!.SymbolBox.SelectedItem);
            Click(workspace.OpenBarsBox, workspace.OpenBarsBox.CancelButton);
            stage.Settle();
            Assert.Null(workspace.OpenBarsBox);
            Assert.Same(bars, pound.Bars);
            Assert.Null(pound.FeedFile);

            workspace.PickBarsFile = () => Task.FromResult<string?>(null);
            stage.Key(PhysicalKey.O, RawInputModifiers.Control);
            Assert.Null(workspace.OpenBarsBox);

            workspace.PickBarsFile = () => Task.FromResult<string?>(bad);
            stage.Key(PhysicalKey.O, RawInputModifiers.Control);
            Assert.Null(workspace.OpenBarsBox);
            Assert.Same(bars, pound.Bars);
            Assert.Equal(new[] { Symbol.GBPUSD }, workspace.Editor.Tabs);
            Assert.StartsWith("Failed file open: bad.csv could not be read as bars", workspace.FailureText);
            stage.Shot("refused");
        });
    }

    [Fact]
    public void Export_CSV_writes_the_bars_the_chart_shows_at_its_period_and_they_read_back_whole()
    {
        string folder = _made.Create("fxpa-csv-");
        WindowStage.Run("csv-export", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.ChooseFromMenu("Chart", "Period", "M5");
            IReadOnlyList<Bar> shown = stage.Session.Bars;
            string? offered = null;
            string path = Path.Combine(folder, "pound.csv");
            workspace.PickExportFile = name =>
            {
                offered = name;
                return Task.FromResult<string?>(path);
            };

            stage.ChooseFromMenu("File", "Export CSV…");
            Assert.Equal("GBPUSD_M5.csv", offered);
            Assert.True(CsvFeed.TryRead(path, out List<Bar> read, out _));
            Assert.Equal(shown.Count, read.Count);
            Assert.Equal(shown.Select(bar => bar.Time), read.Select(bar => bar.Time));
            Assert.Equal(shown[^1].Close, read[^1].Close, 10);
            Assert.Equal(Interval.MIN5, CsvFeed.GuessPeriod(read));

            File.WriteAllText(Path.Combine(folder, "blocked"), string.Empty);
            workspace.PickExportFile = _ => Task.FromResult<string?>(Path.Combine(folder, "blocked", "x.csv"));
            stage.ChooseFromMenu("File", "Export CSV…");
            Assert.StartsWith("Failed file write: could not write ", workspace.FailureText);

            // A chart with no bars has none to write.
            stage.DoubleClick(workspace.Watchlist.RowOf("EURUSD")!);
            Assert.Empty(workspace.Editor.Session!.Bars);
            MenuItem file = stage.ChooseFromMenu("File");
            MenuItem export = file.Items.OfType<MenuItem>().Single(entry => (entry.Header as string)?.Replace("_", string.Empty) == "Export CSV…");
            Assert.False(export.IsEnabled);
            stage.Key(PhysicalKey.Escape);
            stage.Key(PhysicalKey.Escape);
        });
    }

    [Fact]
    public void A_file_chart_closed_and_opened_again_charts_the_symbols_own_history()
    {
        string path = CsvFeedTests.Written(_made, "GBPUSD_H1.csv", CsvFeedTests.Hourly(60));
        WindowStage.Run("csv-let-go", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.DoubleClick(workspace.Watchlist.RowOf("EURUSD")!);
            workspace.PickBarsFile = () => Task.FromResult<string?>(path);
            stage.Key(PhysicalKey.O, RawInputModifiers.Control);
            Click(workspace.OpenBarsBox!, workspace.OpenBarsBox!.OpenButton);
            stage.Settle();
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(60, stage.Session.Bars.Count);

            stage.Click(workspace.ChartTabs.CloseButton(0));
            stage.DoubleClick(workspace.Watchlist.RowOf("GBPUSD")!);
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.Null(stage.Session.FeedFile);
            Assert.Equal(Interval.MIN60, stage.Session.Period);
            Assert.True(stage.Session.Bars.Count > 60, "the symbol's history was not charted again");
            Assert.Contains("the bundled history", ToolTip.GetTip(workspace.ChartTabs.Tab(1)) as string);
        });
    }
}
