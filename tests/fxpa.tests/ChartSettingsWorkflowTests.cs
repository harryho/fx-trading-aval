using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The workspace closed and opened again, worked through the window:
/// the charts come back in their tabs with what the trader put on them;
/// a file an older FXPA wrote opens its one chart and is copied beside
/// it before it is written over; choices are saved as they change, not
/// only at close; and a file left alone or a save that fails is told in
/// the status bar.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class ChartSettingsWorkflowTests : IDisposable
{
    private readonly string _folder = TempFolder.Create("fxpa-settings-").FullName;

    private readonly FactFolders _made = new();

    public void Dispose()
    {
        _made.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string SettingsPath => Path.Combine(_folder, "settings.json");

    [Fact]
    public void The_charts_come_back_in_their_tabs_with_their_period_indicators_and_drawings()
    {
        double level = 0;
        WindowStage.RunTrader("charts-left", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            stage.ChooseFromMenu("Chart", "Period", "M5");
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            stage.Click(workspace.ToolButton(DrawingKind.HorizontalLine));
            Point plot = stage.PanePlot(0).Center;
            stage.Click(plot);
            level = Assert.Single(stage.Session.Drawings.Items).Anchors[0].Price;

            stage.DoubleClick(workspace.Watchlist.RowOf("EURUSD")!);
            Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, workspace.Editor.Tabs);
            stage.Shot("left");
        });

        WindowStage.RunTrader("charts-reopened", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, workspace.Editor.Tabs);
            Assert.Equal(Symbol.EURUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(1, workspace.ChartTabs.Active);
            Assert.StartsWith("Failed data load: ", workspace.FailureText);

            // The pound's chart is held until it is shown.
            Assert.NotNull(workspace.Editor.Held(Symbol.GBPUSD));
            stage.Click(workspace.ChartTabs.Tab(0));
            AnalysisSession pound = workspace.Editor.Session!;
            Assert.Equal(Symbol.GBPUSD, pound.Symbol);
            Assert.Null(workspace.Editor.Held(Symbol.GBPUSD));
            Assert.Equal(Interval.MIN5, pound.Period);
            Assert.Equal("GBPUSD · M5", workspace.ChartTabs.Title(0));
            Assert.Equal("RSI (14)", Assert.Single(pound.Indicators).Title);
            Assert.Single(pound.Panes);
            Assert.Equal(level, Assert.Single(pound.Drawings.Items).Anchors[0].Price);
            Assert.Equal(string.Empty, workspace.FailureText);
            stage.Shot("reopened");
        });
    }

    [Fact]
    public void A_file_an_older_FXPA_wrote_opens_its_chart_and_is_copied_beside_it_before_it_is_written_over()
    {
        const string Older = """
            {
              "version": 1,
              "window": {
                "maximised": false,
                "width": 1100,
                "height": 700
              },
              "symbol": "GBPUSD",
              "period": "MIN60",
              "scheme": "Light",
              "crosshair": false,
              "chartShift": true,
              "limitView": true,
              "orderRows": 3,
              "sideWidth": 250,
              "shut": [],
              "replaySpeed": 1,
              "lots": "0.10"
            }

            """;
        File.WriteAllText(SettingsPath, Older);
        TraderWindow? closed = null;
        WindowStage.RunTrader("settings-older", _folder, stage =>
        {
            closed = (TraderWindow)stage.Window;
            Assert.Equal(new[] { Symbol.GBPUSD }, stage.Workspace.Editor.Tabs);
            Assert.Equal(Interval.MIN60, stage.Workspace.Editor.Period);
            Assert.Equal(AppearanceScheme.Light, stage.Session.View.Scheme);
            Assert.Equal(Older, File.ReadAllText(SettingsPath));
        });

        string copy = Path.Combine(_folder, "settings.v1.json");
        Assert.Equal(Older, File.ReadAllText(copy));
        Assert.Contains($"The settings file an older FXPA wrote was copied to {copy} before it was written over.", closed!.SaveNotes);
        WorkspaceSettings now = new SettingsStore(_folder).Load();
        Assert.Equal(new[] { new ChartSettings(Symbol.GBPUSD, Interval.MIN60) }, now.Charts);
        Assert.Contains("\"version\": 2", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void A_chart_kept_with_a_file_is_charted_from_it_again_and_one_whose_file_is_gone_from_its_history()
    {
        string kept = CsvFeedTests.Written(_made, "USDCHF_H1.csv", CsvFeedTests.Hourly(60));
        string gone = Path.Combine(_folder, "gone.csv");
        var left = new WorkspaceSettings
        {
            Charts = new[]
            {
                new ChartSettings(Symbol.USDCHF, Interval.MIN60) { File = kept, FilePeriod = Interval.MIN60 },
                new ChartSettings(Symbol.GBPUSD, Interval.MIN60) { File = gone, FilePeriod = Interval.MIN60 },
            },
        };
        Assert.Null(new SettingsStore(_folder).Save(left));

        WindowStage.RunTrader("charts-files", _folder, stage =>
        {
            AnalysisSession swiss = stage.Workspace.Editor.Session!;
            Assert.Equal(Symbol.USDCHF, swiss.Symbol);
            Assert.Equal(kept, swiss.FeedFile);
            Assert.Equal(60, swiss.Bars.Count);
            Assert.Equal(Interval.MIN60, swiss.Period);
            Assert.Equal(string.Empty, stage.Workspace.FailureText);

            stage.Click(stage.Workspace.ChartTabs.Tab(1));
            AnalysisSession pound = stage.Workspace.Editor.Session!;
            Assert.Equal(Symbol.GBPUSD, pound.Symbol);
            Assert.Null(pound.FeedFile);
            Assert.Equal(Interval.MIN60, pound.Period);
            Assert.True(pound.Bars.Count > 60, "the chart was not given the symbol's history");
            Assert.StartsWith("Failed file open: ", stage.Workspace.FailureText);
            Assert.Contains("gone.csv", stage.Workspace.DiagnosticsText);
            Assert.Contains("GBPUSD's own history is charted", stage.Workspace.DiagnosticsText);
        });
    }

    [Fact]
    public void A_chart_kept_opens_at_its_own_period_whatever_period_the_file_keeps_for_older_builds()
    {
        var left = new WorkspaceSettings
        {
            Period = Interval.MIN60,
            Charts = new[] { new ChartSettings(Symbol.GBPUSD, Interval.MIN5) },
        };
        Assert.Null(new SettingsStore(_folder).Save(left));
        Assert.Contains("\"period\": \"MIN60\"", File.ReadAllText(SettingsPath));

        WindowStage.RunTrader("charts-own-period", _folder, stage =>
        {
            Assert.Equal(Interval.MIN5, stage.Session.Period);
            Assert.StartsWith("GBPUSD · M5", stage.Workspace.SummaryText);
        });
    }

    [Fact]
    public void A_file_an_older_FXPA_wrote_is_copied_at_the_first_choice_saved_and_the_diagnostics_say_where()
    {
        const string Older = """
            {
              "version": 1,
              "symbol": "GBPUSD",
              "period": "MIN1",
              "scheme": "Dark"
            }

            """;
        File.WriteAllText(SettingsPath, Older);
        string copy = Path.Combine(_folder, "settings.v1.json");
        WindowStage.RunTrader("settings-older-saved", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;
            stage.ChooseFromMenu("View", "Scheme", "Light");
            Assert.True(window.SaveIfChanged());
            Assert.Equal(Older, File.ReadAllText(copy));

            stage.ChooseFromMenu("View", "Diagnostics…");
            DiagnosticsDialog shown = stage.Workspace.DiagnosticsBox!;
            Assert.Contains($"The settings file an older FXPA wrote was copied to {copy} before it was written over.", shown.Lines);
            shown.Close();
        });
    }

    [Fact]
    public void A_choice_is_saved_as_it_is_made_and_not_only_when_the_window_closes()
    {
        WindowStage.RunTrader("settings-as-you-go", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;
            Assert.False(window.SaveIfChanged());
            Assert.False(File.Exists(SettingsPath), "the file was written with nothing changed");

            stage.ChooseFromMenu("View", "Scheme", "Light");
            Assert.True(window.SaveIfChanged());
            Assert.Equal(AppearanceScheme.Light, new SettingsStore(_folder).Load().Scheme);
            Assert.False(window.SaveIfChanged());

            // The window's own clock saves the next one, within its delay,
            // while the window waits for the trader.
            stage.ChooseFromMenu("Chart", "Period", "H1");
            Assert.Equal(TimeSpan.FromSeconds(2), TraderWindow.SaveDelay);
            var clock = Stopwatch.StartNew();
            while (new SettingsStore(_folder).Load().Period != Interval.MIN60 && clock.Elapsed < TimeSpan.FromSeconds(30))
            {
                var waiting = new DispatcherFrame();
                DispatcherTimer.RunOnce(() => waiting.Continue = false, TimeSpan.FromMilliseconds(250));
                Dispatcher.UIThread.PushFrame(waiting);
            }

            Assert.Equal(Interval.MIN60, new SettingsStore(_folder).Load().Period);
        });
    }

    [Fact]
    public void A_file_a_newer_FXPA_wrote_is_told_in_the_status_bar_and_a_click_opens_the_diagnostics()
    {
        const string Newer = """{ "version": 3, "period": "MIN60" }""";
        File.WriteAllText(SettingsPath, Newer);
        WindowStage.RunTrader("settings-newer-told", _folder, stage =>
        {
            Assert.Equal(TraderWindow.NewerNotice, stage.Workspace.FailureText);
            stage.ChooseFromMenu("View", "Scheme", "Light");
            Assert.False(((TraderWindow)stage.Window).SaveIfChanged());
            Assert.Equal(TraderWindow.NewerNotice, stage.Workspace.FailureText);
            stage.Shot("told");

            stage.Click(stage.Workspace.FailureLine);
            Assert.NotNull(stage.Workspace.DiagnosticsBox);
            stage.Workspace.DiagnosticsBox!.Close();
            Assert.Equal(TraderWindow.NewerNotice, stage.Workspace.FailureText);
        });

        Assert.Equal(Newer, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void A_save_that_fails_is_told_in_the_status_bar_while_it_fails()
    {
        Directory.CreateDirectory(SettingsPath);
        WindowStage.RunTrader("settings-save-fails", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;
            Assert.Equal(string.Empty, stage.Workspace.FailureText);
            stage.ChooseFromMenu("View", "Scheme", "Light");
            Assert.False(window.SaveIfChanged());
            Assert.StartsWith($"The settings could not be saved to {SettingsPath}: ", stage.Workspace.FailureText);
            Assert.Contains(stage.Workspace.HostFacts, fact => fact.Value.StartsWith("The settings could not be saved", StringComparison.Ordinal));
        });
    }
}
