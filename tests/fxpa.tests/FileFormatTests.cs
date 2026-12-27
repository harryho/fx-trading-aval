using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Fxpa.Core.Data;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The three formats' contracts, each with the source's own semantics: the
/// .cdl load skips malformed rows and carries zero volume; the .cdl export
/// writes the source's format and cannot be read back by the loader - that
/// mismatch is the source's own characterised finding and is pinned here so
/// it cannot change silently; the CSV pair round-trips exactly, with
/// invariant culture on both sides and padded dates.
/// </summary>
public class FileFormatTests
{
    private static string TempFile(string name)
        => Path.Combine(Path.GetTempPath(), "fxpa-tests-" + name + "-" + Guid.NewGuid().ToString("N"));

    private static Bar Bar(DateTime time, double open, double high, double low, double close, double volume = 0d)
        => new(time, open, high, low, close, volume);

    [Fact]
    public void The_cdl_loader_skips_a_malformed_row_and_still_succeeds()
    {
        string path = TempFile("skip");
        try
        {
            File.WriteAllText(path,
                "20101227,144000,1.5412,1.5412,1.5411,1.5412\n"
                + "this row is not a bar\n"
                + "20101227,144100,1.5413,1.5413,1.5413,1.5413\n");

            bool ok = CdlLoader.Load(path, out List<Bar> bars);

            Assert.True(ok, "the load reported failure on a file with one malformed row");
            Assert.Equal(2, bars.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_cdl_loader_reports_failure_with_an_empty_list_on_an_unreadable_file()
    {
        string path = TempFile("missing");

        bool ok = CdlLoader.Load(path, out List<Bar> bars);

        Assert.False(ok);
        Assert.Empty(bars);
    }

    [Fact]
    public void The_cdl_loader_parses_invariant_numbers_under_a_comma_decimal_culture()
    {
        string path = TempFile("culture");
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            File.WriteAllText(path, "20101227,144000,1.5412,1.5412,1.5411,1.5412\n");

            bool ok = CdlLoader.Load(path, out List<Bar> bars);

            Assert.True(ok);
            Assert.Single(bars);
            Assert.Equal(1.5412, bars[0].Open, 6);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            File.Delete(path);
        }
    }

    [Fact]
    public void The_cdl_loader_carries_zero_volume()
    {
        string path = TempFile("volume");
        try
        {
            File.WriteAllText(path, "20101227,144000,1.5412,1.5412,1.5411,1.5412\n");

            Assert.True(CdlLoader.Load(path, out List<Bar> bars));
            Assert.Equal(0d, bars[0].Volume, 6);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_bar_model_carries_no_completed_or_ExHigh_member()
    {
        // The source's loader marks every loaded bar completed and reads
        // ExHigh through a struct getter, so ExHigh ends up reading as
        // High. The rewrite's bar model carries neither member - those are
        // the bar model's capabilities, deferred to the milestone that
        // takes the bar model - so the deferral is asserted by name here.
        string[] names = typeof(Bar).GetProperties().Select(p => p.Name).ToArray();

        Assert.DoesNotContain("IsCompleted", names);
        Assert.DoesNotContain("ExHigh", names);
        Assert.DoesNotContain("ExLow", names);
    }

    [Fact]
    public void The_cdl_exporter_writes_the_sources_format()
    {
        // The fact runs under a comma-decimal culture with non-integral
        // prices: a writer that formats numbers in the current culture -
        // the source's own behaviour - emits "99,5" here and the exact
        // line assertion goes red. Invariant numbers are the rewrite's
        // stated improvement; this pins it.
        string path = TempFile("export");
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var bars = new List<Bar>
            {
                Bar(new DateTime(2010, 12, 27, 14, 40, 0), 99.0, 99.6, 97.0, 99.5),
            };

            Assert.True(CdlExporter.Save(path, bars));
            string written = File.ReadAllText(path);

            Assert.Equal("2010-12-27 14:40,99,99.5,97,99.6", written.Trim());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            File.Delete(path);
        }
    }

    [Fact]
    public void The_cdl_exporter_skips_bars_that_carry_no_data()
    {
        string path = TempFile("export-nodata");
        try
        {
            var bars = new List<Bar>
            {
                Bar(new DateTime(2010, 12, 27, 14, 40, 0), double.NaN, 99.6, 97.0, 99.5),
                Bar(new DateTime(2010, 12, 27, 14, 41, 0), 99.5, 100.1, 97.8, 100.0),
            };

            Assert.True(CdlExporter.Save(path, bars));
            string written = File.ReadAllText(path);

            Assert.DoesNotContain("2010-12-27 14:40", written);
            Assert.Contains("2010-12-27 14:41", written);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_cdl_export_cannot_be_read_back_by_the_loader()
    {
        // The source's own characterised finding, pinned so it cannot
        // change silently: the export's format is not the loader's, so
        // every exported row is skipped and the load still reports success.
        string path = TempFile("nonroundtrip");
        try
        {
            var bars = new List<Bar>
            {
                Bar(new DateTime(2010, 12, 27, 14, 40, 0), 99.0, 99.6, 97.0, 99.5),
                Bar(new DateTime(2010, 12, 27, 14, 41, 0), 99.5, 100.1, 97.8, 100.0),
            };

            Assert.True(CdlExporter.Save(path, bars));
            string written = File.ReadAllText(path);
            Assert.Contains("2010-12-27 14:40", written);
            Assert.DoesNotContain("20101227,144000", written);

            bool ok = CdlLoader.Load(path, out List<Bar> loaded);

            Assert.True(ok, "the load must report success - every row is skipped, not fatal");
            Assert.Empty(loaded);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_csv_importer_reads_the_sources_column_order()
    {
        string path = TempFile("csv-order");
        try
        {
            File.WriteAllText(path, "27.12.2010,14:40,1.1,1.2,1.3,1.4,1500\n");

            bool ok = CsvFormat.Load(path, out List<Bar> bars);

            Assert.True(ok);
            Bar bar = Assert.Single(bars);
            Assert.Equal(new DateTime(2010, 12, 27, 14, 40, 0), bar.Time);
            Assert.Equal(1.1, bar.Open, 6);
            Assert.Equal(1.2, bar.High, 6);
            Assert.Equal(1.3, bar.Low, 6);
            Assert.Equal(1.4, bar.Close, 6);
            Assert.Equal(1500d, bar.Volume, 6);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_csv_import_fails_whole_on_a_malformed_row()
    {
        // The source's own semantics, distinct from the .cdl reader's
        // skip: one malformed row fails the whole import.
        string path = TempFile("csv-fatal");
        try
        {
            File.WriteAllText(path,
                "27.12.2010,14:40,1.1,1.2,1.3,1.4,1500\n"
                + "this row is not a bar\n");

            bool ok = CsvFormat.Load(path, out List<Bar> bars);

            Assert.False(ok);
            Assert.Empty(bars);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_csv_round_trip_preserves_the_bar_exactly_under_a_comma_decimal_culture()
    {
        string path = TempFile("csv-roundtrip");
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            // Non-terminating inputs: 1.2345678 is not exact at four or
            // five decimal places, so a writer that formats OHLC as F4 or
            // every number as F5 loses exactness - and the exact equality
            // below turns red, where a tolerance over integral inputs would
            // have stayed green.
            var original = new List<Bar>
            {
                Bar(new DateTime(2010, 12, 27, 14, 40, 0), 1.2345678d, 99.654321d, 0.0001234d, 3.14159265d, 1234.56789d),
                Bar(new DateTime(2010, 12, 27, 14, 41, 0), 2.718281828d, 31.4159265d, 0.0000001d, 2.718281828d, 5678.9d),
            };

            Assert.True(CsvFormat.Save(path, original));
            Assert.True(CsvFormat.Load(path, out List<Bar> loaded));

            Assert.Equal(original.Count, loaded.Count);
            for (int i = 0; i < original.Count; i++)
            {
                Assert.Equal(original[i].Time, loaded[i].Time);
                Assert.Equal(original[i].Open, loaded[i].Open);
                Assert.Equal(original[i].High, loaded[i].High);
                Assert.Equal(original[i].Low, loaded[i].Low);
                Assert.Equal(original[i].Close, loaded[i].Close);
                Assert.Equal(original[i].Volume, loaded[i].Volume);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            File.Delete(path);
        }
    }

    [Fact]
    public void The_csv_exporter_writes_padded_dates_and_skips_bars_with_no_data()
    {
        string path = TempFile("csv-pad");
        try
        {
            // Single-digit day and month: with 27.12 an unpadded writer
            // still emits two digits and the assertion could only fail on
            // the time. 03.02 is where the padding rule actually bites.
            var bars = new List<Bar>
            {
                Bar(new DateTime(2010, 2, 3, 9, 5, 0), 1.1d, 2.2d, 0.5d, 1.75d, 1234.5d),
                Bar(new DateTime(2010, 2, 3, 9, 6, 0), double.NaN, 2.2d, 0.5d, 1.75d, 1234.5d),
            };

            Assert.True(CsvFormat.Save(path, bars));
            string[] lines = File.ReadAllLines(path);

            // The exact line pins both halves at once: the padded date
            // (the source's own test witness's form; the source's own
            // writer emits day and month unpadded and pads the time -
            // recorded as the baseline and not reproduced) and the exact
            // number tokens (1.1, never 1.1000) - a formatting mutation in
            // either half turns this red.
            Assert.Single(lines);
            Assert.Equal("03.02.2010,09:05,1.1,2.2,0.5,1.75,1234.5", lines[0]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_bundled_fixture_still_loads_with_the_carried_pin()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl");

        Assert.Equal(5320, File.ReadAllLines(path).Length);
        Assert.True(CdlLoader.Load(path, out List<Bar> bars));
        Assert.Equal(3300, bars.Count);
        Assert.Equal(0d, bars[0].Volume, 6);
        Assert.Equal(new DateTime(2010, 12, 27, 14, 40, 0), bars[0].Time);
        Assert.Equal(new DateTime(2010, 12, 31, 20, 59, 0), bars[bars.Count - 1].Time);
    }
}
