using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Bars from a CSV file, with no window: read whole or refused with the
/// reason in the trader's words, the symbol and the period guessed from
/// the file, and a chart fed from a file that shows no shorter period
/// and goes back to the symbol's history once the file is let go.
/// </summary>
public class CsvFeedTests : IDisposable
{
    private readonly FactFolders _made = new();

    public void Dispose() => _made.Dispose();

    internal static List<Bar> Hourly(int count, double from = 1.3000)
    {
        var bars = new List<Bar>();
        var at = new DateTime(2010, 12, 1, 0, 0, 0);
        for (int i = 0; bars.Count < count; i++)
        {
            DateTime time = at.AddHours(i);
            if (time.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            double open = from + (0.0010 * Math.Sin(i / 7.0));
            bars.Add(new Bar(time, open, open + 0.0012, open - 0.0011, open + 0.0003, 100 + i));
        }

        return bars;
    }

    internal static string Written(FactFolders made, string name, IReadOnlyList<Bar> bars)
    {
        string folder = made.Create("fxpa-csv-");
        string path = Path.Combine(folder, name);
        Assert.True(CsvFormat.Save(path, bars));
        return path;
    }

    [Fact]
    public void A_file_written_as_the_source_writes_bars_is_read_whole()
    {
        string path = Written(_made, "EURUSD_H1.csv", Hourly(300));
        Assert.True(CsvFeed.TryRead(path, out List<Bar> bars, out string detail));
        Assert.Equal(300, bars.Count);
        Assert.Equal(string.Empty, detail);
    }

    [Fact]
    public void A_file_missing_unreadable_empty_or_out_of_order_is_refused_whole_and_says_why()
    {
        string folder = _made.Create("fxpa-csv-");
        string missing = Path.Combine(folder, "gone.csv");
        Assert.False(CsvFeed.TryRead(missing, out List<Bar> none, out string why));
        Assert.Empty(none);
        Assert.Equal("the file " + missing + " is missing", why);

        string bad = Path.Combine(folder, "bad.csv");
        File.WriteAllLines(bad, new[] { "01.12.2010,00:00,1.3,1.31,1.29,1.305,10", "not a bar" });
        Assert.False(CsvFeed.TryRead(bad, out none, out why));
        Assert.Empty(none);
        Assert.StartsWith("bad.csv could not be read as bars: each line is a date, a time, the open,", why);

        string empty = Path.Combine(folder, "empty.csv");
        File.WriteAllText(empty, string.Empty);
        Assert.False(CsvFeed.TryRead(empty, out _, out why));
        Assert.Equal("empty.csv holds no bars", why);

        List<Bar> hourly = Hourly(10);
        hourly.Reverse();
        string backwards = Written(_made, "backwards.csv", hourly);
        Assert.False(CsvFeed.TryRead(backwards, out none, out why));
        Assert.Empty(none);
        Assert.Equal("backwards.csv's bars do not run from the oldest to the newest", why);
    }

    [Theory]
    [InlineData("NaN", 2)]
    [InlineData("Infinity", 3)]
    [InlineData("-Infinity", 4)]
    [InlineData("0", 5)]
    [InlineData("-1.3", 2)]
    public void A_file_with_a_price_that_is_not_a_number_above_nought_is_refused_whole_and_names_the_row(string price, int column)
    {
        string path = Path.Combine(_made.Create("fxpa-csv-"), "prices.csv");
        string[] bad = "01.12.2010,02:00,1.3,1.31,1.29,1.305,10".Split(',');
        bad[column] = price;
        File.WriteAllLines(path, new[] { "01.12.2010,00:00,1.3,1.31,1.29,1.305,10", "01.12.2010,01:00,1.3,1.31,1.29,1.305,10", string.Join(',', bad) });
        Assert.False(CsvFeed.TryRead(path, out List<Bar> none, out string why));
        Assert.Empty(none);
        Assert.Equal("prices.csv's row 3 has a price that is not a number above nought", why);
    }

    [Fact]
    public void Two_steps_as_common_as_each_other_give_the_shorter_period_as_the_source_does()
    {
        AppConst.InitAppSettings();
        var at = new DateTime(2010, 1, 4);
        List<Bar> bars = new[] { 0, 1, 3, 4, 6 }.Select(hours => new Bar(at.AddHours(hours), 1, 1.1, 0.9, 1.05, 0)).ToList();
        Assert.Equal(Interval.MIN60, CsvFeed.GuessPeriod(bars));
        bars.Add(new Bar(at.AddHours(8), 1, 1.1, 0.9, 1.05, 0));
        Assert.Equal(Interval.MIN120, CsvFeed.GuessPeriod(bars));
    }

    [Theory]
    [InlineData("EURUSD_H1.csv", Symbol.EURUSD)]
    [InlineData("my gbpjpy 60.csv", Symbol.GBPJPY)]
    [InlineData("EURUSD-GBPUSD.csv", Symbol.EURUSD)]
    [InlineData("bars.csv", Symbol.USDCHF)]
    public void The_symbol_is_the_first_one_the_files_name_holds(string name, Symbol symbol)
        => Assert.Equal(symbol, CsvFeed.GuessSymbol(Path.Combine("folder", name), Symbol.USDCHF));

    [Fact]
    public void The_period_is_the_commonest_step_between_bars_and_a_night_or_a_weekend_does_not_decide_it()
    {
        AppConst.InitAppSettings();
        Assert.Equal(Interval.MIN60, CsvFeed.GuessPeriod(Hourly(200)));
        Assert.Equal(Interval.MIN1, CsvFeed.GuessPeriod(DrawingFixture.MinuteBars(50)));

        var daily = new List<Bar>();
        for (int day = 0; daily.Count < 40; day++)
        {
            DateTime time = new DateTime(2010, 1, 4).AddDays(day);
            if (time.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                daily.Add(new Bar(time, 1, 1.1, 0.9, 1.05, 0));
            }
        }

        Assert.Equal(Interval.DAY1, CsvFeed.GuessPeriod(daily));

        // Four-hour bars have no period of their own: the longest one
        // no longer than their step.
        List<Bar> fourHourly = Enumerable.Range(0, 30).Select(i => new Bar(new DateTime(2010, 1, 4).AddHours(4 * i), 1, 1.1, 0.9, 1.05, 0)).ToList();
        Assert.Equal(Interval.MIN120, CsvFeed.GuessPeriod(fourHourly));

        // A stray bar half an hour after another leaves the file hourly.
        List<Bar> stray = Hourly(100);
        stray.Insert(51, new Bar(stray[50].Time.AddMinutes(30), 1, 1.1, 0.9, 1.05, 0));
        Assert.Equal(Interval.MIN60, CsvFeed.GuessPeriod(stray));
    }

    [Fact]
    public void A_chart_fed_from_a_file_shows_its_period_and_no_shorter_one()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        editor.Bind(Symbol.GBPUSD);
        AnalysisSession euro = editor.OpenFile(Symbol.EURUSD, Hourly(300), "EURUSD_H1.csv", Interval.MIN60);

        Assert.Same(euro, editor.Session);
        Assert.Equal(Interval.MIN60, euro.Period);
        Assert.Equal(Interval.MIN60, euro.FeedPeriod);
        Assert.Equal("EURUSD_H1.csv", euro.FeedFile);
        Assert.Equal(300, euro.Bars.Count);
        Assert.Equal("EURUSD · H1", editor.TabTitle(1));
        Assert.Equal(new[] { Interval.MIN60, Interval.MIN120, Interval.DAY1 }, editor.PeriodsOffered);

        editor.ChoosePeriod(Interval.MIN5);
        Assert.Equal(Interval.MIN60, euro.Period);
        editor.ChoosePeriod(Interval.DAY1);
        Assert.Equal(Interval.DAY1, euro.Period);
    }

    [Fact]
    public void A_file_charted_takes_the_place_of_a_failed_load_and_its_indicators_are_computed_on_its_bars()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession euro = editor.Bind(Symbol.EURUSD);
        euro.LoadBars(Hourly(300));
        editor.Add(IndicatorPicker.Create("Rsi"));
        euro.RecordFailure(WorkspaceFailure.DataLoad, "the history file for EURUSD is missing");

        editor.OpenFile(Symbol.EURUSD, Hourly(120, from: 1.2000), "EURUSD_H1.csv", Interval.MIN60);
        Assert.Null(euro.Snapshot().LastFailure);
        Assert.Equal(120, euro.Indicators[0].Outputs[0].Values.Length);
    }

    [Fact]
    public void A_file_charts_tab_closed_lets_the_file_go_and_the_symbol_is_owed_its_history()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        editor.Bind(Symbol.GBPUSD);
        AnalysisSession euro = editor.OpenFile(Symbol.EURUSD, Hourly(300), "EURUSD_H1.csv", Interval.MIN60);
        Assert.False(euro.HistoryOwed);

        Assert.True(editor.CloseTab(1));
        Assert.Null(euro.FeedFile);
        Assert.Equal(Interval.MIN1, euro.FeedPeriod);
        Assert.True(euro.HistoryOwed);

        euro.LoadBars(DrawingFixture.MinuteBars(30));
        Assert.False(euro.HistoryOwed);
    }

    [Fact]
    public void A_file_charts_tab_whose_replay_has_orders_stays_open_until_the_replay_stops_and_no_bars_come_over_them()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession pound = editor.Bind(Symbol.GBPUSD);
        pound.LoadBars(DrawingFixture.MinuteBars(120));
        Assert.True(pound.Replay.StepBar());
        Assert.NotNull(pound.PlaceOrder(OrderSide.Buy, 0.10));
        AnalysisSession euro = editor.OpenFile(Symbol.EURUSD, Hourly(300), "EURUSD_H1.csv", Interval.MIN60);
        Assert.True(euro.Replay.StepBar());
        Assert.NotNull(euro.PlaceOrder(OrderSide.Sell, 0.10));
        editor.OpenTab(Symbol.USDJPY);

        const string stop = " Stop the replay first; its orders stay.";
        Assert.Equal("opened again, it would chart EURUSD's bundled history, which would end its replay's orders." + stop, editor.CloseRefusal(1));
        Assert.Equal("EURUSD's replay has orders, which its bundled history would end." + stop, editor.HistoryRefusal(Symbol.EURUSD));
        Assert.Equal("EURUSD's replay has orders, which its new bars would end." + stop, editor.FileRefusal(Symbol.EURUSD));
        Assert.Null(editor.CloseRefusal(-1));
        Assert.Null(editor.CloseRefusal(3));
        Assert.Null(editor.HistoryRefusal(Symbol.USDJPY));
        Assert.False(editor.CloseTab(1));
        Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD, Symbol.USDJPY }, editor.Tabs);
        Assert.Equal("EURUSD_H1.csv", euro.FeedFile);
        Assert.False(euro.HistoryOwed);

        // A history chart opens again as it was, so its replay's orders
        // do not keep it open.
        Assert.Null(editor.CloseRefusal(0));
        Assert.True(editor.CloseTab(0));
        Assert.False(pound.HistoryOwed);
        Assert.Single(pound.Orders.Orders);

        // Stopped, the replay keeps its orders, and the history loaded
        // over the file's bars keeps them too.
        euro.Replay.Stop();
        Assert.Null(editor.CloseRefusal(0));
        Assert.Null(editor.HistoryRefusal(Symbol.EURUSD));
        Assert.Null(editor.FileRefusal(Symbol.EURUSD));
        Assert.True(editor.CloseTab(0));
        Assert.True(euro.HistoryOwed);
        euro.LoadBars(DrawingFixture.MinuteBars(30));
        Assert.Single(euro.Orders.Orders);
    }
}
