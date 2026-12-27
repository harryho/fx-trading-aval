using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The offline provider chain: the file is located in the source's own tree
/// layout, read through the ported .cdl reader and handed to the session.
/// The load is keyed by the file's own interval - a different interval is a
/// different path, never a silent fallback - and every failure is a false
/// with a detail, never a throw and never a silent empty success.
/// </summary>
public class OfflineDataProviderTests
{
    private static string TempRoot(string name)
        => Path.Combine(Path.GetTempPath(), "fxpa-tests-" + name + "-" + Guid.NewGuid().ToString("N"));

    private static string WriteHistory(string root, Symbol symbol, Interval interval, string content)
    {
        string dir = Path.Combine(root, "fxd", symbol.ToString(), interval.ToString(), "local");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, symbol.ToString() + ".cdl");
        File.WriteAllText(path, content);
        return path;
    }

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

    [Fact]
    public void The_chain_locates_the_file_in_the_sources_tree_layout()
    {
        string root = TempRoot("layout");
        try
        {
            WriteHistory(root, Symbol.GBPUSD, Interval.MIN1,
                "20101227,144000,1.5412,1.5412,1.5411,1.5412\n"
                + "20101227,144100,1.5413,1.5413,1.5413,1.5413\n");

            bool ok = OfflineDataProvider.TryLoad(root, Symbol.GBPUSD, Interval.MIN1,
                out List<Bar> bars, out string detail);

            Assert.True(ok, detail);
            Assert.Equal(2, bars.Count);
            Assert.Equal(string.Empty, detail);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void The_chain_keys_the_load_by_the_files_own_interval()
    {
        string root = TempRoot("keying");
        try
        {
            WriteHistory(root, Symbol.GBPUSD, Interval.MIN1,
                "20101227,144000,1.5412,1.5412,1.5411,1.5412\n");

            bool ok = OfflineDataProvider.TryLoad(root, Symbol.GBPUSD, Interval.MIN15,
                out List<Bar> bars, out string detail);

            Assert.False(ok);
            Assert.Empty(bars);
            Assert.Contains("MIN15", detail);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void A_missing_file_is_a_failure_with_a_detail_never_a_throw()
    {
        string root = TempRoot("missing");
        try
        {
            bool ok = OfflineDataProvider.TryLoad(root, Symbol.USDJPY, Interval.MIN1,
                out List<Bar> bars, out string detail);

            Assert.False(ok);
            Assert.Empty(bars);
            Assert.Contains("USDJPY", detail);
            Assert.Contains("is missing", detail);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Fact]
    public void A_corrupt_file_is_a_failure_with_a_detail_never_a_silent_empty_success()
    {
        // The .cdl reader's own semantics skip every malformed row and
        // report success with an empty list. The chain must not pass that
        // off as a good load: a file that yields no bars is a failed load.
        string root = TempRoot("corrupt");
        try
        {
            WriteHistory(root, Symbol.GBPUSD, Interval.MIN1, "not a history file\n");

            bool ok = OfflineDataProvider.TryLoad(root, Symbol.GBPUSD, Interval.MIN1,
                out List<Bar> bars, out string detail);

            Assert.False(ok);
            Assert.Empty(bars);
            Assert.Contains("could not be read", detail);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void The_chain_hands_the_bars_to_the_session_and_the_session_holds_them()
    {
        string root = TempRoot("handoff");
        try
        {
            WriteHistory(root, Symbol.GBPUSD, Interval.MIN1,
                "20101227,144000,1.5412,1.5412,1.5411,1.5412\n"
                + "20101227,144100,1.5413,1.5413,1.5413,1.5413\n");

            Assert.True(OfflineDataProvider.TryLoad(root, Symbol.GBPUSD, Interval.MIN1,
                out List<Bar> bars, out _));

            AppConst.InitAppSettings();
            var session = new AnalysisSession(Symbol.GBPUSD);
            session.LoadBars(bars);

            Assert.Equal(2, session.Bars.Count);
            Assert.Equal(bars[0], session.Bars[0]);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void The_bundled_tree_ships_gbp_usd_min1()
    {
        // The app's own copy of the bundled history, in the source's tree
        // layout, byte-identical to the pinned fixture.
        string path = Path.Combine(RepoRoot(), "src", "Fxpa.App", "fxd", "GBPUSD", "MIN1", "local", "GBPUSD.cdl");

        Assert.True(File.Exists(path), $"the app's bundled history is missing at {path}");
        string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        Assert.Equal("73b6a63262d2b31a3fd7901d89fddfb476ca21596078594ecb45510eed685201", sha);
    }
}
