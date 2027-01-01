using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The workspace a trader comes back to, worked through the window: the
/// tabs titled by their charts before any is shown, a tab shown that
/// changes no chart's period, a file let go with its tab, a chart in no
/// tab kept with the work on it, what cannot be put back said by its
/// chart and the file copied first, a save that fails tried again, even
/// with the choice put back, a file that cannot be read at one start
/// remembered for the next, a file and a file chart's close refused while
/// a replay has orders, and the tab shown in view.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class WorkspaceReturnsWorkflowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fxpa-returns-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string SettingsPath => Path.Combine(_folder, SettingsFile.Name);

    private string Csv(string name, int bars)
    {
        string folder = Path.Combine(_folder, "bars");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        Assert.True(Fxpa.Core.Data.CsvFormat.Save(path, CsvFeedTests.Hourly(bars)));
        return path;
    }

    private static void Click(Window dialog, Control control)
        => IndicatorPickerDriver.Click(dialog, IndicatorPickerDriver.Centre(control, dialog));

    /// <summary>Opens a file by File › Open CSV, for the symbol given.</summary>
    private static void OpenFileAs(WindowStage stage, string path, Symbol symbol)
    {
        WorkspaceControl workspace = stage.Workspace;
        workspace.PickBarsFile = () => Task.FromResult<string?>(path);
        stage.ChooseFromMenu("File", "Open CSV…");
        OpenBarsDialog dialog = workspace.OpenBarsBox!;
        Assert.NotNull(dialog);
        if (!Equals(dialog.SymbolBox.SelectedItem, symbol))
        {
            Click(dialog, dialog.SymbolBox);
            Click(dialog, dialog.SymbolBox.ContainerFromIndex(workspace.Editor.Symbols.ToList().IndexOf(symbol))!);
        }

        Click(dialog, dialog.OpenButton);
        stage.Settle();
    }

    private static string[] Titles(WindowStage stage)
        => Enumerable.Range(0, stage.Workspace.ChartTabs.Count).Select(stage.Workspace.ChartTabs.Title).ToArray();

    private static string Tip(Control control) => ToolTip.GetTip(control) as string ?? string.Empty;

    private static string Periods(WorkspaceEditor editor)
        => string.Join(", ", editor.Tabs.Select((symbol, i) => symbol + "=" + Intervals.Label(editor.TabSession(i).Period)));

    private string ChartText(Symbol symbol)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        return document.RootElement.GetProperty("charts").EnumerateArray()
            .Single(chart => chart.GetProperty("symbol").GetString() == symbol.ToString()).GetRawText();
    }

    [Fact]
    public void The_tabs_come_back_titled_by_their_charts_before_any_is_shown_and_one_never_shown_is_written_back_as_read()
    {
        string csv = Csv("USDCHF_H1.csv", 200);
        WindowStage.RunTrader("returns-titles-left", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.ChooseFromMenu("Chart", "Period", "M5");
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            OpenFileAs(stage, csv, Symbol.USDCHF);
            stage.ChooseFromMenu("Chart", "Period", "H2");
            stage.ChooseFromMenu("File", "New chart", "EURUSD");
            stage.ChooseFromMenu("Chart", "Period", "D1");
            stage.Click(workspace.ChartTabs.Tab(1));
        });

        string euro = ChartText(Symbol.EURUSD);
        WindowStage.RunTrader("returns-titles-again", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(new[] { "GBPUSD · M5", "USDCHF · H2", "EURUSD · D1" }, Titles(stage));
            Assert.StartsWith("GBPUSD · M5: the bundled history.", Tip(workspace.ChartTabs.Tab(0)));
            Assert.StartsWith("USDCHF · H2: bars from " + csv + ".", Tip(workspace.ChartTabs.Tab(1)));
            Assert.StartsWith("EURUSD · D1: the bundled history.", Tip(workspace.ChartTabs.Tab(2)));
            stage.Shot("titled");

            stage.Click(workspace.ChartTabs.Tab(0));
            AnalysisSession pound = workspace.Editor.Session!;
            Assert.Equal(Interval.MIN5, pound.Period);
            Assert.Single(pound.Indicators);
            Assert.Equal(new[] { "GBPUSD · M5", "USDCHF · H2", "EURUSD · D1" }, Titles(stage));
        });

        Assert.Equal(euro, ChartText(Symbol.EURUSD));
    }

    [Fact]
    public void Showing_a_tab_never_changes_the_period_of_any_chart_whichever_way_round()
    {
        string csv = Csv("USDCHF_H1.csv", 200);
        WindowStage.Run("returns-periods", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.ChooseFromMenu("Chart", "Period", "M5");
            OpenFileAs(stage, csv, Symbol.USDCHF);
            stage.ChooseFromMenu("Chart", "Period", "H2");
            stage.ChooseFromMenu("File", "New chart", "EURUSD");
            stage.ChooseFromMenu("Chart", "Period", "D1");
            const string Set = "GBPUSD=M5, USDCHF=H2, EURUSD=D1";
            Assert.Equal(Set, Periods(workspace.Editor));

            foreach (int tab in new[] { 1, 2, 0, 1, 0, 2, 1 })
            {
                stage.Click(workspace.ChartTabs.Tab(tab));
                Assert.Equal(Set, Periods(workspace.Editor));
                Assert.Equal(workspace.Editor.Period, workspace.PeriodChooser.SelectedItem);
            }

            stage.Click(stage.InPlot(0.5, 0.5));
            for (int i = 0; i < 4; i++)
            {
                stage.Key(PhysicalKey.Tab, RawInputModifiers.Control);
                Assert.Equal(Set, Periods(workspace.Editor));
            }

            // The pound at another period, the other way round.
            stage.Click(workspace.ChartTabs.Tab(0));
            stage.ChooseFromMenu("Chart", "Period", "M15");
            stage.Click(workspace.ChartTabs.Tab(1));
            stage.Click(workspace.ChartTabs.Tab(0));
            Assert.Equal("GBPUSD=M15, USDCHF=H2, EURUSD=D1", Periods(workspace.Editor));
        });
    }

    [Fact]
    public void A_kept_file_chart_closed_before_it_was_shown_lets_its_file_go()
    {
        string csv = Csv("USDCHF_H1.csv", 120);
        WindowStage.RunTrader("returns-unseen-left", _folder, stage =>
        {
            OpenFileAs(stage, csv, Symbol.USDCHF);
            stage.Click(stage.Workspace.ChartTabs.Tab(0));
        });

        WindowStage.RunTrader("returns-unseen-again", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            stage.Click(workspace.ChartTabs.CloseButton(1));
            stage.ChooseFromMenu("File", "New chart", "USDCHF");
            Assert.Null(workspace.Editor.Session!.FeedFile);
            Assert.Contains(": the bundled history.", Tip(workspace.ChartTabs.Tab(1)));
        });

        Assert.DoesNotContain(csv.Replace("\\", "\\\\", StringComparison.Ordinal), File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void A_symbol_changed_in_the_box_keeps_its_chart_with_the_work_on_it_for_the_next_run()
    {
        WindowStage.RunTrader("returns-kept-left", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            stage.Click(workspace.ToolButton(DrawingKind.HorizontalLine));
            stage.Click(stage.PanePlot(0).Center);
            stage.ChooseSymbol(Symbol.EURUSD);
            Assert.Equal(new[] { Symbol.EURUSD }, workspace.Editor.Tabs);
        });

        using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(SettingsPath)))
        {
            JsonElement kept = Assert.Single(document.RootElement.GetProperty("keptCharts").EnumerateArray().ToArray());
            Assert.Equal("GBPUSD", kept.GetProperty("symbol").GetString());
        }

        WindowStage.RunTrader("returns-kept-again", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(new[] { Symbol.EURUSD }, workspace.Editor.Tabs);
            stage.ChooseSymbol(Symbol.GBPUSD);
            AnalysisSession pound = workspace.Editor.Session!;
            Assert.Equal(Symbol.GBPUSD, pound.Symbol);
            Assert.Equal("RSI (14)", Assert.Single(pound.Indicators).Title);
            Assert.Equal(1, pound.Drawings.Count);
            stage.Shot("put-back");
        });
    }

    [Fact]
    public void What_cannot_be_put_back_is_said_once_by_its_chart_the_rest_comes_back_and_the_file_is_copied_first()
    {
        WindowStage.RunTrader("returns-spoiled-left", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            stage.Click(workspace.ToolButton(DrawingKind.HorizontalLine));
            stage.Click(stage.PanePlot(0).Center);
            stage.ChooseFromMenu("File", "New chart", "EURUSD");
            stage.Click(workspace.ChartTabs.Tab(0));
        });

        JsonNode root = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        JsonNode pound = root["charts"]![0]!;
        JsonArray indicators = pound["indicators"]!.AsArray();
        indicators.Add(JsonNode.Parse("{ \"name\": \"NOSUCH\" }"));
        indicators[0]!["settings"]!.AsObject()["No such setting"] = 3;
        indicators[0]!["colours"]!.AsObject()["No such line"] = "#FF0000";
        pound["drawings"]!.AsArray().Add(JsonNode.Parse("{ \"kind\": \"Teapot\", \"colour\": \"#FFFFFF\", \"points\": [] }"));
        root["charts"]!.AsArray().Add(JsonNode.Parse("{ \"symbol\": \"GBPUSD\", \"period\": \"DAY1\" }"));
        root["charts"]!.AsArray().Add(JsonNode.Parse("{ \"symbol\": \"XAUUSD\" }"));
        root["activeChart"] = 9;
        File.WriteAllText(SettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        byte[] spoiled = File.ReadAllBytes(SettingsPath);

        WindowStage.RunTrader("returns-spoiled-again", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, workspace.Editor.Tabs);
            AnalysisSession shown = workspace.Editor.Session!;
            Assert.Equal(Symbol.GBPUSD, shown.Symbol);
            Assert.Single(shown.Indicators);
            Assert.Equal(1, shown.Drawings.Count);

            string[] said = workspace.HostFacts.Where(fact => fact.Key == "settings").Select(fact => fact.Value).ToArray();
            Assert.Equal(said.Length, said.Distinct().Count());
            Assert.All(said, line => Assert.True(line.Contains("GBPUSD", StringComparison.Ordinal) || line.Contains("XAUUSD", StringComparison.Ordinal), line));
            Assert.Contains(said, line => line.Contains("NOSUCH", StringComparison.Ordinal));
            Assert.Contains(said, line => line.Contains("Teapot", StringComparison.Ordinal));
            Assert.Contains(said, line => line.Contains("No such setting", StringComparison.Ordinal));
            Assert.Contains(said, line => line.Contains("No such line", StringComparison.Ordinal));
            Assert.Contains(said, line => line.Contains("second chart of GBPUSD", StringComparison.Ordinal));
            Assert.Contains(said, line => line.Contains("\"activeChart\"", StringComparison.Ordinal));
        });

        Assert.Equal(spoiled, File.ReadAllBytes(Path.Combine(_folder, SettingsFile.OwnCopyName)));
        Assert.DoesNotContain("NOSUCH", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void What_a_chart_could_not_take_owes_a_copy_of_the_file_that_held_it()
    {
        WindowStage.RunTrader("returns-owed-left", _folder, stage => IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi"));
        JsonNode root = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        root["charts"]![0]!["indicators"]![0]!["settings"]!.AsObject()["No such setting"] = 3;
        File.WriteAllText(SettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        byte[] before = File.ReadAllBytes(SettingsPath);

        WindowStage.RunTrader("returns-owed-again", _folder, stage =>
        {
            Assert.Contains(stage.Workspace.HostFacts, fact => fact.Value.Contains("no setting \"No such setting\"", StringComparison.Ordinal));
            stage.ChooseFromMenu("View", "Scheme", "Light");
            Assert.True(((TraderWindow)stage.Window).SaveIfChanged());
        });

        Assert.Equal(before, File.ReadAllBytes(Path.Combine(_folder, SettingsFile.OwnCopyName)));
    }

    [Fact]
    public void A_save_that_fails_is_tried_again_at_the_next_tick_and_the_notice_goes_once_it_is_saved()
    {
        Directory.CreateDirectory(SettingsPath);
        WindowStage.RunTrader("returns-save-again", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;
            stage.ChooseFromMenu("View", "Scheme", "Light");
            Assert.False(window.SaveIfChanged());
            Assert.StartsWith($"The settings could not be saved to {SettingsPath}: ", stage.Workspace.FailureText);

            Directory.Delete(SettingsPath);
            Assert.True(window.SaveIfChanged());
            stage.Settle();
            Assert.Equal(string.Empty, stage.Workspace.FailureText);
            Assert.Contains("\"scheme\": \"Light\"", File.ReadAllText(SettingsPath));
            Assert.False(window.SaveIfChanged());
        });
    }

    [Fact]
    public void A_save_that_fails_is_tried_again_with_the_choice_put_back_and_the_notice_goes_once_it_is_saved()
    {
        Directory.CreateDirectory(SettingsPath);
        WindowStage.RunTrader("returns-save-back", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;
            stage.ChooseFromMenu("View", "Scheme", "Light");
            Assert.False(window.SaveIfChanged());
            stage.ChooseFromMenu("View", "Scheme", "Dark natural");
            Assert.False(window.SaveIfChanged());
            Assert.StartsWith($"The settings could not be saved to {SettingsPath}: ", stage.Workspace.FailureText);

            Directory.Delete(SettingsPath);
            Assert.True(window.SaveIfChanged());
            stage.Settle();
            Assert.Equal(string.Empty, stage.Workspace.FailureText);
            Assert.Contains("\"scheme\": \"DarkNatural\"", File.ReadAllText(SettingsPath));
            Assert.False(window.SaveIfChanged());
        });
    }

    [Fact]
    public void A_kept_file_that_cannot_be_read_at_one_start_is_said_remembered_and_charted_again_at_the_next()
    {
        string csv = Csv("USDCHF_H1.csv", 150);
        WindowStage.RunTrader("returns-away-left", _folder, stage => OpenFileAs(stage, csv, Symbol.USDCHF));

        string away = csv + ".away";
        File.Move(csv, away);
        WindowStage.RunTrader("returns-away-gone", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(Symbol.USDCHF, workspace.Editor.Session!.Symbol);
            Assert.Null(workspace.Editor.Session!.FeedFile);
            Assert.Contains(
                workspace.HostFacts,
                fact => fact.Value == $"USDCHF's chart's file {csv} could not be read, so it charts the bundled history; the file is remembered and tried again at the next start.");
            Assert.Contains("the bundled history, as " + csv + " could not be read.", Tip(workspace.ChartTabs.Tab(1)));
            stage.ChooseFromMenu("View", "Scheme", "Light");
        });

        Assert.Contains(Path.GetFileName(csv), File.ReadAllText(SettingsPath));
        File.Move(away, csv);
        WindowStage.RunTrader("returns-away-back", _folder, stage =>
        {
            Assert.Equal(csv, stage.Workspace.Editor.Session!.FeedFile);
            Assert.Equal(150, stage.Workspace.Editor.Session!.Bars.Count);
        });
    }

    [Fact]
    public void Open_CSV_for_a_symbol_whose_replay_has_orders_is_refused_with_the_reason_and_the_orders_stay()
    {
        string csv = Csv("GBPUSD_H1.csv", 100);
        WindowStage.Run("returns-refused", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.Click(workspace.ReplayStepButton);
            stage.Click(workspace.BuyButton);
            AnalysisSession pound = workspace.Editor.Session!;
            Assert.Single(pound.Orders.Orders);

            OpenFileAs(stage, csv, Symbol.GBPUSD);
            Assert.Null(pound.FeedFile);
            Assert.True(pound.Replay.IsActive);
            Assert.Single(pound.Orders.Orders);
            Assert.Equal(
                "Failed file open: GBPUSD_H1.csv was not opened: GBPUSD's replay has orders, which its new bars would end. Stop the replay first; its orders stay.",
                workspace.FailureText);
            stage.Shot("refused");

            stage.Click(workspace.ReplayStopButton);
            OpenFileAs(stage, csv, Symbol.GBPUSD);
            Assert.Equal(csv, pound.FeedFile);
            Assert.Single(pound.Orders.Orders);
        });
    }

    [Fact]
    public void A_file_charts_tab_whose_replay_has_orders_is_not_closed_and_once_the_replay_stops_it_closes_and_comes_back_on_the_history_with_them()
    {
        string csv = Csv("GBPUSD_H1.csv", 300);
        WindowStage.RunTrader("returns-close-kept", _folder, stage =>
        {
            stage.ChooseFromMenu("File", "New chart", "EURUSD");
            OpenFileAs(stage, csv, Symbol.GBPUSD);
            stage.Click(stage.Workspace.ChartTabs.Tab(1));
        });

        WindowStage.RunTrader("returns-close-refused", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            ChartTabs tabs = workspace.ChartTabs;
            Assert.Equal(Symbol.EURUSD, workspace.Editor.Session!.Symbol);

            // The file a settings file kept is charted at the chart's first
            // show, before any replay can be under way on it.
            stage.Click(tabs.Tab(0));
            AnalysisSession pound = workspace.Editor.Session!;
            Assert.Equal(Symbol.GBPUSD, pound.Symbol);
            Assert.Equal(csv, pound.FeedFile);
            Assert.False(pound.Replay.IsActive);

            stage.Click(workspace.ReplayStepButton);
            stage.Click(workspace.BuyButton);
            Assert.Single(pound.Orders.Orders);

            const string refused = "Failed chart close: GBPUSD · H1 was not closed: opened again, it would chart GBPUSD's bundled history, which would end its replay's orders. Stop the replay first; its orders stay.";
            stage.Key(PhysicalKey.F4, RawInputModifiers.Control);
            Assert.Equal(refused, workspace.FailureText);
            stage.Click(tabs.CloseButton(0));
            stage.ChooseFromMenu("File", "Close chart");
            Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, workspace.Editor.Tabs);
            Assert.Same(pound, workspace.Editor.Session);
            Assert.Equal(csv, pound.FeedFile);
            Assert.True(pound.Replay.IsActive);
            Assert.Single(pound.Orders.Orders);
            Assert.Equal(refused, workspace.FailureText);
            stage.Shot("refused");

            stage.Click(workspace.ReplayStopButton);
            stage.Key(PhysicalKey.F4, RawInputModifiers.Control);
            Assert.Equal(new[] { Symbol.EURUSD }, workspace.Editor.Tabs);

            stage.DoubleClick(workspace.Watchlist.RowOf("GBPUSD")!);
            Assert.Same(pound, workspace.Editor.Session);
            Assert.Null(pound.FeedFile);
            Assert.False(pound.HistoryOwed);
            Assert.Equal(Interval.MIN60, pound.Period);
            Assert.Equal(new DateTime(2010, 12, 31), pound.Bars[^1].Time.Date);
            Assert.Single(pound.Orders.Orders);
            stage.Shot("history");
        });
    }

    [Fact]
    public void With_one_chart_open_Ctrl_F4_on_a_file_chart_whose_replay_has_orders_says_nothing_and_changes_nothing()
    {
        string csv = Csv("GBPUSD_H1.csv", 300);
        WindowStage.RunTrader("returns-close-last", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            OpenFileAs(stage, csv, Symbol.GBPUSD);
            AnalysisSession pound = workspace.Editor.Session!;
            Assert.Equal(new[] { Symbol.GBPUSD }, workspace.Editor.Tabs);
            Assert.Equal(csv, pound.FeedFile);
            stage.Click(workspace.ReplayStepButton);
            stage.Click(workspace.BuyButton);
            Assert.Single(pound.Orders.Orders);

            stage.Key(PhysicalKey.F4, RawInputModifiers.Control);
            Assert.Equal(string.Empty, workspace.FailureText);
            Assert.Equal(new[] { Symbol.GBPUSD }, workspace.Editor.Tabs);
            Assert.Same(pound, workspace.Editor.Session);
            Assert.Equal(csv, pound.FeedFile);
            Assert.True(pound.Replay.IsActive);
            Assert.Single(pound.Orders.Orders);
        });
    }

    [Fact]
    public void The_tab_shown_at_the_start_is_in_view_however_many_tabs_there_are()
    {
        Symbol[] symbols = SessionCatalogue.DataBearingSymbols.Take(16).ToArray();
        var settings = new WorkspaceSettings
        {
            Window = new WindowPlacement(false, 820, 600, null, null),
            Charts = symbols.Select(symbol => new ChartSettings(symbol, Interval.MIN5)).ToArray(),
            ActiveChart = symbols.Length - 2,
        };
        File.WriteAllText(SettingsPath, SettingsFile.Write(settings));

        WindowStage.RunTrader("returns-tab-in-view", _folder, stage =>
        {
            ChartTabs tabs = stage.Workspace.ChartTabs;
            Assert.Equal(symbols.Length - 2, tabs.Active);
            Control shown = tabs.Tab(tabs.Active);
            Point left = shown.TranslatePoint(new Point(0, 0), tabs)!.Value;
            Assert.True(left.X >= -0.5 && left.X + shown.Bounds.Width <= tabs.Bounds.Width + 0.5, $"the tab shown runs {left.X:0.0} to {left.X + shown.Bounds.Width:0.0} in a strip {tabs.Bounds.Width:0.0} wide");
            Control first = tabs.Tab(0);
            Assert.True(first.TranslatePoint(new Point(0, 0), tabs)!.Value.X < 0, "the strip holds every tab, so the fact proves nothing");
            stage.Shot("in-view");
        });
    }
}
