using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Fxpa.Core.Indicators;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Golden-master tests for the ported FXPA indicator wrappers. Their
/// fixtures under golden/fxpa were generated from the canonical C TA-Lib
/// using exactly the parameters and conventions the application uses, so
/// a value or convention regression fails here instead of silently on a
/// chart.
/// </summary>
public class FxpaIndicatorTests
{
    private static string GoldenDir => Path.Combine(AppContext.BaseDirectory, "golden");

    private sealed record Series(double[] Close, double[] High, double[] Low, double[] Volume);

    private static Series LoadSeries()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(GoldenDir, "inputs.json")));
        var root = doc.RootElement;
        static double[] Read(JsonElement e) => e.EnumerateArray().Select(v => v.GetDouble()).ToArray();
        return new Series(
            Close: Read(root.GetProperty("close")),
            High: Read(root.GetProperty("high")),
            Low: Read(root.GetProperty("low")),
            Volume: Read(root.GetProperty("volume")));
    }

    private static FakeDataProvider Provider()
    {
        var s = LoadSeries();
        return new FakeDataProvider(s.Close, s.High, s.Low, s.Volume, new DateTime(2010, 12, 27, 14, 40, 0));
    }

    private static double[] Run(Indicator indicator, FakeDataProvider provider)
    {
        Assert.True(indicator.Initialize(provider), "indicator failed to initialize");
        indicator.Calculate();
        var set = indicator.Results!.ResultSets[0];
        Assert.NotNull(set);
        return set.Values;
    }

    private static JsonDocument Golden(string function)
    {
        var path = Path.Combine(GoldenDir, "fxpa", function + ".json");
        Assert.True(File.Exists(path), $"missing golden fixture: {path}");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    /// <summary>
    /// Compares an indicator result set against its fixture. The wrapper
    /// reports a warm-up index; the golden holds only the settled values,
    /// so the tail of the produced series is compared.
    /// </summary>
    private static void VerifyTail(JsonDocument golden, string outputName, double[] actual)
    {
        var root = golden.RootElement;
        double tolerance = root.GetProperty("tolerance").GetDouble();
        double[] expected = root.GetProperty("outputs").GetProperty(outputName)
                                 .EnumerateArray().Select(v => v.GetDouble()).ToArray();

        Assert.True(actual.Length >= expected.Length,
            $"produced {actual.Length} values, expected at least {expected.Length}");

        int offset = actual.Length - expected.Length;
        for (int i = 0; i < expected.Length; i++)
        {
            double value = actual[offset + i];
            Assert.False(double.IsNaN(value), $"'{outputName}' is NaN at [{offset + i}]");
            Assert.True(Math.Abs(value - expected[i]) <= tolerance,
                $"'{outputName}' diverges at [{offset + i}]: expected {expected[i]}, actual {value} (tolerance {tolerance})");
        }
    }

    [Fact]
    public void Atr_indicator_matches_c_reference()
    {
        using var golden = Golden("ATR");
        var provider = Provider();
        var indicator = new ATR();
        double[] actual = Run(indicator, provider);

        VerifyTail(golden, "outReal", actual);
    }

    [Fact]
    public void Ema_indicator_matches_c_reference()
    {
        using var golden = Golden("EMA");
        var provider = Provider();
        var indicator = new EMA();
        double[] actual = Run(indicator, provider);

        VerifyTail(golden, "outReal", actual);
    }
    [Fact]
    public void Macd_indicator_matches_c_reference()
    {
        using var golden = Golden("MACD");
        var provider = Provider();
        var indicator = new MACD();

        Assert.True(indicator.Initialize(provider), "indicator failed to initialize");
        indicator.Calculate();

        var sets = indicator.Results!.ResultSets;
        Assert.Equal(3, sets.Length);

        VerifyTail(golden, "outMacd", sets[0].Values);
        VerifyTail(golden, "outHist", sets[1].Values);
        VerifyTail(golden, "outSignal", sets[2].Values);
    }

    [Fact]
    public void Mfi_indicator_matches_c_reference()
    {
        using var golden = Golden("MFI");
        var provider = Provider();
        var indicator = new MFI();
        double[] actual = Run(indicator, provider);

        VerifyTail(golden, "outReal", actual);
    }

    [Fact]
    public void Sto_indicator_matches_c_reference()
    {
        using var golden = Golden("STO");
        var provider = Provider();
        var indicator = new STO();

        Assert.True(indicator.Initialize(provider), "indicator failed to initialize");
        indicator.Calculate();

        var sets = indicator.Results!.ResultSets;
        Assert.Equal(2, sets.Length);

        VerifyTail(golden, "outSlowK", sets[0].Values);
        VerifyTail(golden, "outSlowD", sets[1].Values);
    }

    [Fact]
    public void Macd_uses_average_price_not_close()
    {
        // Guards the application's price convention: the MACD wrapper runs
        // on the (O+H+L+C)/4 average rather than on close. What this test
        // shows is that the average series and the close series are not
        // the same series; the proof that the indicator reads the average
        // is Macd_indicator_matches_c_reference, against the C reference.
        var provider = Provider();
        var indicator = new MACD();
        Assert.True(indicator.Initialize(provider), "indicator failed to initialize");
        indicator.Calculate();

        double[] macd = indicator.Results!.ResultSets[0].Values;
        double[] close = provider.GetDataValues(Fxpa.Core.Data.Bar.DataValueSourceEnum.Close);
        double[] average = provider.GetDataValues(Fxpa.Core.Data.Bar.DataValueSourceEnum.Average);

        Assert.NotEqual(close, average);

        // The two series end on different values, and the indicator
        // produced a value of its own.
        double lastMacd = macd[^1];
        double lastAverage = average[^1];
        double lastClose = close[^1];
        Assert.NotEqual(lastClose, lastAverage);
        Assert.False(double.IsNaN(lastMacd));
    }
}
