using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The workspace's self-description: what it holds and what failed. It is
/// a snapshot of state, it is structured, and nothing it publishes leaves
/// the machine.
/// </summary>
public class WorkspaceDiagnosticsTests
{
    private static List<Bar> MinuteBars(int count)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + i * 0.0010d;
            bars.Add(new Bar(start.AddMinutes(i), open, open + 0.0005d, open - 0.0005d, open + 0.0002d, 0d));
        }

        return bars;
    }

    private static AnalysisSession Session()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(120));
        return session;
    }

    [Fact]
    public void The_snapshot_names_the_symbol_the_period_and_the_indicator_set()
    {
        AnalysisSession session = Session();
        session.AddIndicator(EnhancedIndicators.Create("EMA"));

        WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(session).Publish();

        Assert.Equal(Symbol.GBPUSD, snapshot.Symbol);
        Assert.Equal(Interval.MIN1, snapshot.Period);
        Assert.Equal(new[] { "Exponential Moving Average" }, snapshot.Indicators);
    }

    [Fact]
    public void The_snapshot_names_the_scheme_in_force()
    {
        AnalysisSession session = Session();

        Assert.Equal(AppearanceScheme.DarkNatural, new WorkspaceDiagnostics(session).Publish().Scheme);

        session.View.SetAppearanceScheme(AppearanceScheme.Trade);

        Assert.Equal(AppearanceScheme.Trade, new WorkspaceDiagnostics(session).Publish().Scheme);
    }

    [Fact]
    public void The_last_failure_is_explicitly_empty_when_there_is_none()
    {
        AnalysisSession session = Session();

        WorkspaceSnapshot clean = new WorkspaceDiagnostics(session).Publish();

        Assert.Null(clean.LastFailure);
        Assert.Equal("none", clean.LastFailureText);

        session.RecordFailure("indicator computation", "the computation failed");

        WorkspaceSnapshot failed = new WorkspaceDiagnostics(session).Publish();

        Assert.NotNull(failed.LastFailure);
        Assert.Equal("indicator computation", failed.LastFailure!.Kind);
        Assert.Equal("the computation failed", failed.LastFailure.Detail);
        Assert.Contains("the computation failed", failed.LastFailureText);
    }

    [Fact]
    public void A_fault_the_trader_has_read_is_told_no_longer_and_the_diagnostics_keep_it()
    {
        AnalysisSession session = Session();
        Assert.False(session.AcknowledgeFailure());

        session.RecordFailure(Fxpa.Core.Logging.FaultReport.Kind, "the table is empty.");
        WorkspaceSnapshot told = session.Snapshot();
        Assert.False(told.FailureRead);
        Assert.Same(told.LastFailure, told.ToldFailure);

        Assert.True(session.AcknowledgeFailure());
        Assert.False(session.AcknowledgeFailure());
        WorkspaceSnapshot read = session.Snapshot();
        Assert.True(read.FailureRead);
        Assert.Null(read.ToldFailure);
        Assert.Equal("unexpected error", read.LastFailure!.Kind);
        Assert.Equal("unexpected error: the table is empty.", read.LastFailureText);

        // The next fault is a new thing to tell.
        session.RecordFailure(Fxpa.Core.Logging.FaultReport.Kind, "the table is empty again.");
        Assert.Equal("the table is empty again.", session.Snapshot().ToldFailure!.Detail);
    }

    [Theory]
    [InlineData("indicator computation")]
    [InlineData(WorkspaceFailure.FileOpen)]
    [InlineData(WorkspaceFailure.FileWrite)]
    [InlineData(WorkspaceFailure.ChartClose)]
    [InlineData(WorkspaceFailure.HistoryLoad)]
    public void A_failure_that_happened_is_told_no_longer_once_it_is_read(string kind)
    {
        AnalysisSession session = Session();
        session.RecordFailure(kind, "no file");

        Assert.True(session.AcknowledgeFailure());
        Assert.False(session.AcknowledgeFailure());

        WorkspaceSnapshot snapshot = session.Snapshot();
        Assert.True(snapshot.FailureRead);
        Assert.Null(snapshot.ToldFailure);
        Assert.Equal(kind, snapshot.LastFailure!.Kind);
    }

    [Theory]
    [InlineData(WorkspaceFailure.DataLoad)]
    public void A_failure_that_is_the_sessions_state_stays_told_after_it_is_read(string kind)
    {
        AnalysisSession session = Session();
        session.RecordFailure(kind, "no file");

        Assert.False(session.AcknowledgeFailure());

        WorkspaceSnapshot snapshot = session.Snapshot();
        Assert.False(snapshot.FailureRead);
        Assert.Same(snapshot.LastFailure, snapshot.ToldFailure);
    }

    [Fact]
    public void A_failed_load_after_a_fault_that_was_read_is_told()
    {
        AnalysisSession session = Session();
        session.RecordFailure(Fxpa.Core.Logging.FaultReport.Kind, "the table is empty.");
        Assert.True(session.AcknowledgeFailure());

        session.RecordFailure("failed data load", "no file");

        Assert.Equal("failed data load", session.Snapshot().ToldFailure!.Kind);
    }

    [Fact]
    public void The_surface_is_a_snapshot_and_nothing_leaves_the_machine()
    {
        Type surface = typeof(WorkspaceDiagnostics);
        Type snapshot = typeof(WorkspaceSnapshot);

        // No sink, no stream, no client: the surface publishes a snapshot
        // and holds nothing that could carry one away.
        foreach (PropertyInfo property in surface.GetProperties())
        {
            Assert.False(typeof(Stream).IsAssignableFrom(property.PropertyType));
            Assert.False(typeof(HttpClient).IsAssignableFrom(property.PropertyType));
        }

        foreach (PropertyInfo property in snapshot.GetProperties())
        {
            Assert.False(typeof(Stream).IsAssignableFrom(property.PropertyType));
            Assert.False(typeof(HttpClient).IsAssignableFrom(property.PropertyType));
        }

        // The snapshot carries plain values, not a formatted line.
        Assert.Equal(typeof(Symbol), snapshot.GetProperty("Symbol")!.PropertyType);
        Assert.Equal(typeof(Interval), snapshot.GetProperty("Period")!.PropertyType);
        Assert.Equal(typeof(AppearanceScheme), snapshot.GetProperty("Scheme")!.PropertyType);
        Assert.Equal(typeof(WorkspaceFailure), snapshot.GetProperty("LastFailure")!.PropertyType);
    }
}
