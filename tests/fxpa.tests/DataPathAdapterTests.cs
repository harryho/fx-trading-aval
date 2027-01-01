using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The data path through the workspace's own controls: the bundled history
/// reaches the session on open; a symbol with no history file leaves the
/// session with no bars and a recorded "failed data load" - on that session
/// alone - stated in the trader's language, with no stale bars left behind.
/// Every fact runs on the headless platform's own thread: Avalonia's
/// controls are thread-affine once the platform is up, so the facts hand
/// their work to it and the dispatcher serialises them.
/// </summary>
public class DataPathAdapterTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Fxpa.sln")))
        {
            dir = dir.Parent!;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static WorkspaceControl Workspace(string dataRoot)
        => new(dataRoot);

    [Fact]
    public void The_workspace_loads_the_bundled_history_on_open()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            WorkspaceControl workspace = Workspace(Path.Combine(RepoRoot(), "src", "Fxpa.App"));

            AnalysisSession session = workspace.Open(Symbol.GBPUSD);

            // The discriminators are the bar count and the last bar's time -
            // never the first, which the old synthetic builder shared.
            Assert.Equal(3300, session.Bars.Count);
            Assert.Equal(new DateTime(2010, 12, 31, 20, 59, 0), session.Bars[session.Bars.Count - 1].Time);
            Assert.Equal("none", new WorkspaceDiagnostics(session).Publish().LastFailureText);
        });
    }

    [Fact]
    public void The_workspace_records_a_failed_data_load_for_a_symbol_with_no_bundled_file()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            WorkspaceControl workspace = Workspace(Path.Combine(RepoRoot(), "src", "Fxpa.App"));

            AnalysisSession session = workspace.Open(Symbol.USDJPY);
            WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(session).Publish();

            Assert.Empty(session.Bars);
            Assert.NotNull(snapshot.LastFailure);
            Assert.Equal("failed data load", snapshot.LastFailure!.Kind);
            Assert.False(string.IsNullOrEmpty(snapshot.LastFailure.Detail));
        });
    }

    [Fact]
    public void The_failure_is_the_sessions_own_never_another_sessions()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            WorkspaceControl workspace = Workspace(Path.Combine(RepoRoot(), "src", "Fxpa.App"));

            AnalysisSession bundled = workspace.Open(Symbol.GBPUSD);
            workspace.Open(Symbol.USDJPY);
            AnalysisSession reloaded = workspace.Open(Symbol.GBPUSD);

            Assert.Same(bundled, reloaded);
            Assert.Equal(3300, reloaded.Bars.Count);
            Assert.Equal("none", new WorkspaceDiagnostics(reloaded).Publish().LastFailureText);
        });
    }

    [Fact]
    public void The_workspace_states_the_failure_in_the_traders_language()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            WorkspaceControl workspace = Workspace(Path.Combine(RepoRoot(), "src", "Fxpa.App"));

            workspace.Open(Symbol.USDJPY);

            Assert.StartsWith("Failed data load: ", workspace.FailureText);
            Assert.Contains("last failure: failed data load", workspace.DiagnosticsText);
        });
    }

    [Fact]
    public void The_workspace_leaves_no_stale_bars_when_a_load_fails()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            // The clear-on-failure is enforced, not incidental: a session
            // that holds bars is emptied by a failed reopen, so the chart
            // can never show stale data after a load failure.
            AppConst.InitAppSettings();
            string emptyRoot = Path.Combine(Path.GetTempPath(), "fxpa-tests-empty-" + Guid.NewGuid().ToString("N"));
            WorkspaceControl workspace = Workspace(emptyRoot);
            try
            {
                AnalysisSession session = workspace.Open(Symbol.GBPUSD);
                Assert.Empty(session.Bars);
                Assert.NotNull(new WorkspaceDiagnostics(session).Publish().LastFailure);

                session.LoadBars(new List<Bar> { new(new DateTime(2010, 12, 27, 14, 40, 0), 1.1, 1.2, 1.0, 1.15, 0d) });
                Assert.Single(session.Bars);

                AnalysisSession reopened = workspace.Open(Symbol.GBPUSD);

                Assert.Same(session, reopened);
                Assert.Empty(reopened.Bars);
            }
            finally
            {
                if (Directory.Exists(emptyRoot))
                {
                    Directory.Delete(emptyRoot, true);
                }
            }
        });
    }

    [Fact]
    public void The_period_change_rebuckets_the_loaded_bars_and_records_no_failure()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            WorkspaceControl workspace = Workspace(Path.Combine(RepoRoot(), "src", "Fxpa.App"));
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);
            Assert.Equal(3300, session.Bars.Count);

            int announced = 0;
            workspace.Editor.Changed += _ => announced++;
            workspace.Editor.ChoosePeriod(Interval.MIN5);

            Assert.Equal(Interval.MIN5, session.Period);
            Assert.Equal(1, announced);
            Assert.True(session.Bars.Count > 0, "the re-bucketed bars are empty");
            Assert.True(session.Bars.Count < 3300, "the bars did not re-bucket");
            Assert.Equal("none", new WorkspaceDiagnostics(session).Publish().LastFailureText);
        });
    }

    [Fact]
    public void The_load_key_is_the_files_own_interval_and_the_period_never_reloads_at_another_path()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            // The load happens once, on open, keyed by the file's own interval.
            // A period change re-buckets the loaded bars; it never re-invokes
            // the chain at a different interval - which, on the bundled tree,
            // would be a missing path and a spurious failure on every change.
            AppConst.InitAppSettings();
            Assert.Equal(Interval.MIN1, OfflineDataProvider.LoadKey);

            WorkspaceControl workspace = Workspace(Path.Combine(RepoRoot(), "src", "Fxpa.App"));
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);
            Assert.Equal(3300, session.Bars.Count);

            workspace.Editor.ChoosePeriod(Interval.MIN15);
            workspace.Editor.ChoosePeriod(Interval.DAY1);

            Assert.Equal("none", new WorkspaceDiagnostics(session).Publish().LastFailureText);
            Assert.True(session.Bars.Count > 0, "the re-bucketed bars are empty");
        });
    }

    [Fact]
    public void The_app_carries_no_synthetic_bar_builder()
    {
        // The app draws the bundled history and nothing made up: the
        // builder the first workspace was demonstrated with is gone, and
        // its name must not come back.
        const BindingFlags Every = BindingFlags.Public | BindingFlags.NonPublic
                                   | BindingFlags.Static | BindingFlags.Instance;
        string[] builders = typeof(WorkspaceControl).Assembly
            .GetTypes()
            .SelectMany(type => type.GetMethods(Every))
            .Where(method => method.Name == "SmokeBars")
            .Select(method => method.DeclaringType + "." + method.Name)
            .ToArray();

        Assert.Empty(builders);
    }

    [Fact]
    public void A_history_is_not_loaded_over_a_replay_with_orders_and_the_reason_is_told()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            WorkspaceControl workspace = Workspace(Path.Combine(RepoRoot(), "src", "Fxpa.App"));
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);
            Assert.True(session.Replay.StepBar());
            Assert.NotNull(session.PlaceOrder(Fxpa.Core.Trading.OrderSide.Buy, 0.10));
            int shown = session.Bars.Count;

            Assert.Same(session, workspace.Open(Symbol.GBPUSD));
            Assert.True(session.Replay.IsActive);
            Assert.Single(session.Orders.Orders);
            Assert.Equal(shown, session.Bars.Count);
            Assert.Equal(
                "Failed history load: GBPUSD's replay has orders, which its bundled history would end. Stop the replay first; its orders stay.",
                session.Snapshot().LastFailure!.Sentence);

            session.Replay.Stop();
            workspace.Open(Symbol.GBPUSD);
            Assert.Equal(3300, session.Bars.Count);
            Assert.Single(session.Orders.Orders);
        });
    }
}
