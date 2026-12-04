using System;
using System.IO;
using System.Security.Cryptography;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The bundled GBPUSD fixture and what the loader produces from it. Rows
/// whose time field is not exactly six digits are skipped silently — the
/// loader's parse throws on those (Substring overrun / int parse), and that
/// skip behaviour is part of the ported contract: 5,320 rows in, 3,300
/// bars out.
/// </summary>
public class CdlFixtureTests
{
    private const string FixtureSha256 =
        "73b6a63262d2b31a3fd7901d89fddfb476ca21596078594ecb45510eed685201";
    private const int FixtureLineCount = 5320;
    private const int LoadedBarCount = 3300;

    private static string CdlPath()
        => Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl");

    [Fact]
    public void Bundled_fixture_is_unmodified()
    {
        byte[] bytes = File.ReadAllBytes(CdlPath());
        string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        Assert.Equal(FixtureSha256, sha);
    }

    [Fact]
    public void Loader_reads_exactly_the_valid_rows()
    {
        Assert.Equal(FixtureLineCount, File.ReadAllLines(CdlPath()).Length);

        bool ok = CdlLoader.Load(CdlPath(), out var bars);
        Assert.True(ok, "CdlLoader.Load reported failure");
        Assert.Equal(LoadedBarCount, bars.Count);

        Assert.Equal(new DateTime(2010, 12, 27, 14, 40, 0), bars[0].Time);
        Assert.Equal(1.5412, bars[0].Close, 6);
        Assert.Equal(0.0, bars[0].Volume, 6);
        Assert.Equal(new DateTime(2010, 12, 31, 20, 59, 0), bars[^1].Time);
        Assert.Equal(1.5592, bars[^1].Close, 6);
    }
}
