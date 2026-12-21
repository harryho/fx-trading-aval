using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The chart state has exactly one home. The session owns it - the source
/// gives each session its own chart - and the chart host reads and writes
/// the bound session's state instead of holding a copy of its own.
/// </summary>
public class SessionStateOwnershipTests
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

    private static string[] AuthoredFiles(string projectDirectory)
    {
        string root = Path.Combine(RepoRoot(), projectDirectory);
        Assert.True(Directory.Exists(root), $"missing {root}");

        return Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        .Contains("obj"))
            .ToArray();
    }

    [Fact]
    public void The_core_builds_the_chart_state_in_exactly_one_place()
    {
        string[] files = AuthoredFiles("src/Fxpa.Core");
        string[] builders = files
            .Where(f => BuildsAChartViewState(File.ReadAllText(f)))
            .ToArray();

        Assert.True(builders.Length >= 1, "no core file builds a chart state at all");
        Assert.Single(builders);
        Assert.Equal("AnalysisSession.cs", Path.GetFileName(builders[0]));
    }

    [Fact]
    public void The_app_builds_no_chart_state_of_its_own()
    {
        string[] files = AuthoredFiles("src/Fxpa.App");
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            Assert.False(BuildsAChartViewState(text),
                $"{file} builds a chart state - the session owns the one home");
        }
    }

    /// <summary>
    /// The file builds a chart state when it declares one and constructs it.
    /// The guard reads the **type**, not a spelling: the core writes a
    /// target-typed `new()`, which a search for one fixed spelling misses.
    /// </summary>
    private static bool BuildsAChartViewState(string text)
        => Regex.IsMatch(
            text,
            @"ChartViewState\s+\w+\s*\{[^}]*\}\s*=\s*new\s*\(\s*\)",
            RegexOptions.CultureInvariant);

    [Fact]
    public void The_session_hands_out_the_same_chart_state_every_time()
    {
        var session = new AnalysisSession(Fxpa.Core.Symbol.GBPUSD);

        Assert.Same(session.View, session.View);
        Assert.Equal(AppearanceScheme.DarkNatural, session.View.Scheme);
        Assert.Equal(1f, session.View.ViewZoom);
    }
}
