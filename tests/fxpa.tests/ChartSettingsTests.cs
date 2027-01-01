using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The charts in the settings, with no window: each tab's symbol and
/// period, the file its bars came from, its indicators with their
/// settings, colours and pane heights, and its drawings, written and read
/// back the same; an entry that cannot be read left out with a sentence
/// and the rest kept; a chart put back as it was left; and a file an
/// older version wrote kept beside it before it is first written over.
/// </summary>
public class ChartSettingsTests
{
    private static readonly DateTime At = new(2010, 12, 27, 14, 45, 0);

    internal static readonly ChartSettings Pound = new(Symbol.GBPUSD, Interval.MIN5)
    {
        Indicators = new[]
        {
            new IndicatorSettings("Rsi")
            {
                Settings = new KeyValuePair<string, IndicatorSetting>[] { new("optInTimePeriod", IndicatorSetting.Of(21)) },
                Colours = new KeyValuePair<string, string>[] { new("outReal", "#12AB34") },
                PaneShare = 0.3125,
            },
            new IndicatorSettings("MovingAverage")
            {
                Settings = new KeyValuePair<string, IndicatorSetting>[]
                {
                    new("optInTimePeriod", IndicatorSetting.Of(50)),
                    new("optInMAType", IndicatorSetting.Named("Ema")),
                },
            },
        },
        Drawings = new[]
        {
            new DrawingSettings(DrawingKind.HorizontalLine, "#E9967A", string.Empty, new[] { new DrawingAnchor(At, 1.1234) }),
            new DrawingSettings(DrawingKind.Segment, "#FFFFFF", string.Empty, new[] { new DrawingAnchor(At, 1.1), new DrawingAnchor(At.AddMinutes(30), 1.2) }),
            new DrawingSettings(DrawingKind.Text, "#00FF00", "breakout", new[] { new DrawingAnchor(At.AddMinutes(5), 1.15) }),
        },
    };

    internal static readonly ChartSettings Euro = new(Symbol.EURUSD, Interval.MIN60)
    {
        File = Path.Combine("C:", "bars", "EURUSD_H1.csv"),
        FilePeriod = Interval.MIN60,
    };

    private static readonly WorkspaceSettings Two = new()
    {
        Symbol = Symbol.EURUSD,
        Period = Interval.MIN60,
        Charts = new[] { Pound, Euro },
        ActiveChart = 1,
    };

    [Fact]
    public void Charts_written_are_read_back_the_same()
    {
        WorkspaceSettings read = SettingsFile.Read(SettingsFile.Write(Two), out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Equal(Two, read);
        Assert.NotEqual(Two, read with { Charts = new[] { Pound with { Period = Interval.MIN15 }, Euro } });
        Assert.NotEqual(Two, read with { ActiveChart = 0 });
    }

    [Fact]
    public void A_chart_is_written_as_a_person_can_read_it()
    {
        var one = new WorkspaceSettings
        {
            Charts = new[]
            {
                new ChartSettings(Symbol.GBPUSD, Interval.MIN1)
                {
                    Indicators = new[] { Pound.Indicators[0] },
                    Drawings = new[] { Pound.Drawings[2] },
                },
            },
        };
        string text = SettingsFile.Write(one).ReplaceLineEndings("\n");
        Assert.EndsWith(
            """
              "activeChart": 0,
              "charts": [
                {
                  "symbol": "GBPUSD",
                  "period": "MIN1",
                  "indicators": [
                    {
                      "name": "Rsi",
                      "settings": {
                        "optInTimePeriod": 21
                      },
                      "colours": {
                        "outReal": "#12AB34"
                      },
                      "paneShare": 0.3125
                    }
                  ],
                  "drawings": [
                    {
                      "kind": "Text",
                      "colour": "#00FF00",
                      "text": "breakout",
                      "points": [
                        {
                          "time": "2010-12-27T14:50:00",
                          "price": 1.15
                        }
                      ]
                    }
                  ]
                }
              ]
            }

            """.ReplaceLineEndings("\n"),
            text);
    }

    [Fact]
    public void A_file_an_older_version_wrote_has_no_charts_and_its_symbol_and_period_are_the_one_chart()
    {
        const string Older = """{ "version": 1, "symbol": "EURUSD", "period": "MIN15", "scheme": "Light" }""";
        WorkspaceSettings read = SettingsFile.Read(Older, out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Empty(read.Charts);

        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        Assert.Null(editor.Reopen(read));
        editor.Bind(read.Symbol);
        editor.Take(read);
        WorkspaceSettings remembered = editor.Remembered(read);
        Assert.Equal(new[] { new ChartSettings(Symbol.EURUSD, Interval.MIN15) }, remembered.Charts);
        Assert.Equal(0, remembered.ActiveChart);
        Assert.Equal(Symbol.EURUSD, remembered.Symbol);
        Assert.Equal(Interval.MIN15, remembered.Period);
    }

    [Theory]
    [InlineData("\"charts\": 5", "charts", "it was left out")]
    [InlineData("\"charts\": [ 5 ]", "charts[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"period\": \"MIN5\" } ]", "charts[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"symbol\": \"XXXYYY\" } ]", "charts[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"symbol\": \"UNKNOWN\" } ]", "charts[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"period\": \"MIN7\" } ]", "charts[0].period", "MIN1 was taken")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"file\": 3 } ]", "charts[0].file", "the bundled history was taken")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Nothing\" } ] } ]", "charts[0].indicators[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Rsi\", \"settings\": { \"optInTimePeriod\": true } } ] } ]", "charts[0].indicators[0].settings.optInTimePeriod", "its first value was taken")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Rsi\", \"colours\": { \"outReal\": \"red\" } } ] } ]", "charts[0].indicators[0].colours.outReal", "its first colour was taken")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Rsi\", \"paneShare\": 1.5 } ] } ]", "charts[0].indicators[0].paneShare", "its first height was taken")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"drawings\": [ { \"kind\": \"Segment\", \"colour\": \"#FFFFFF\", \"points\": [ { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.1 } ] } ] } ]", "charts[0].drawings[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"drawings\": [ { \"kind\": \"Text\", \"colour\": \"#FFFFFF\", \"points\": [ { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.1 } ] } ] } ]", "charts[0].drawings[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"drawings\": [ { \"kind\": \"Line\", \"colour\": \"#FFFFFF\", \"points\": [ { \"time\": \"27.12.2010\", \"price\": 1.1 }, { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.2 } ] } ] } ]", "charts[0].drawings[0]", "it was left out")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\" } ], \"activeChart\": 1", "activeChart", "the first chart was taken")]
    public void An_entry_that_cannot_be_read_is_said_and_the_rest_are_kept(string entry, string name, string instead)
    {
        string text = "{ \"version\": 2, \"lots\": \"0.30\", " + entry + ", \"period\": \"MIN5\" }";
        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Equal(new[] { $"The settings file's \"{name}\" could not be read, so {instead}." }, notes);
        Assert.Equal("0.30", read.Lots);
        Assert.Equal(Interval.MIN5, read.Period);
        Assert.Equal(0, read.ActiveChart);
    }

    [Fact]
    public void A_second_chart_of_a_symbol_is_left_out_and_the_first_kept()
    {
        string text = "{ \"charts\": [ { \"symbol\": \"GBPUSD\", \"period\": \"MIN5\" }, { \"symbol\": \"GBPUSD\" }, { \"symbol\": \"EURUSD\" } ] }";
        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Equal(new[] { "The settings file's \"charts[1]\" could not be read, so it was left out." }, notes);
        Assert.Equal(new[] { new ChartSettings(Symbol.GBPUSD, Interval.MIN5), new ChartSettings(Symbol.EURUSD, Interval.MIN1) }, read.Charts);
    }

    [Fact]
    public void A_chart_is_put_back_as_it_was_left_and_remembered_the_same_again()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession pound = editor.Reopen(new WorkspaceSettings { Charts = new[] { Pound, Euro }, ActiveChart = 0 })!;
        Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, editor.Tabs);
        Assert.Same(pound, editor.Session);
        Assert.Equal(Pound, editor.Held(Symbol.GBPUSD));
        Assert.Empty(pound.Indicators);

        pound.LoadBars(DrawingFixture.BundledBars());
        Assert.Empty(editor.Unpack(pound));
        Assert.Null(editor.Held(Symbol.GBPUSD));
        Assert.Empty(editor.Unpack(pound));

        Assert.Equal(Interval.MIN5, pound.Period);
        Assert.Equal(new[] { "RSI (21)", "MA (50, Ema)" }, pound.Indicators.Select(indicator => indicator.Title));
        Assert.Equal("#12AB34", pound.Indicators[0].Outputs[0].Colour);
        Assert.Equal(0.3125, pound.PaneShareOf(pound.Indicators[0]));
        Assert.Null(pound.PaneShareOf(pound.Indicators[1]));
        Assert.Equal(
            Pound.Drawings,
            pound.Drawings.Items.Select(drawing => new DrawingSettings(drawing.Kind, drawing.Colour, drawing.Text, drawing.Anchors.ToArray())));

        // The chart shown is remembered as it now is, with the first
        // colour the moving average took; the one never shown as it was read.
        WorkspaceSettings remembered = editor.Remembered(new WorkspaceSettings());
        ChartSettings shown = remembered.Charts[0];
        Assert.Equal(Pound with { Indicators = shown.Indicators }, shown);
        Assert.Equal(Pound.Indicators[0], shown.Indicators[0]);
        Assert.Equal(Pound.Indicators[1] with { Colours = shown.Indicators[1].Colours }, shown.Indicators[1]);
        Assert.Equal(new[] { new KeyValuePair<string, string>("outReal", pound.Indicators[1].Outputs[0].Colour) }, shown.Indicators[1].Colours);
        Assert.Equal(Euro, remembered.Charts[1]);
        Assert.Equal(0, remembered.ActiveChart);
        Assert.Equal(Symbol.GBPUSD, remembered.Symbol);
        Assert.Equal(Interval.MIN5, remembered.Period);

        // Put back again, the chart is remembered the same.
        var again = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession back = again.Reopen(SettingsFile.Read(SettingsFile.Write(remembered), out _))!;
        back.LoadBars(DrawingFixture.BundledBars());
        Assert.Empty(again.Unpack(back));
        Assert.Equal(remembered.Charts, again.Remembered(new WorkspaceSettings()).Charts);
    }

    [Fact]
    public void What_cannot_be_put_back_on_a_chart_is_said_and_left_out()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        var odd = new ChartSettings(Symbol.GBPUSD, Interval.MIN1)
        {
            Indicators = new[]
            {
                new IndicatorSettings("Rsi")
                {
                    Settings = new KeyValuePair<string, IndicatorSetting>[]
                    {
                        new("optInFastPeriod", IndicatorSetting.Of(3)),
                        new("optInTimePeriod", IndicatorSetting.Named("Ema")),
                        new("optInTimePeriod", IndicatorSetting.Of(1e12)),
                    },
                    Colours = new KeyValuePair<string, string>[] { new("outSignal", "#FFFFFF") },
                },
            },
            Drawings = new[] { new DrawingSettings(DrawingKind.Line, "#FFFFFF", string.Empty, new[] { new DrawingAnchor(At, 1.1) }) },
        };
        AnalysisSession pound = editor.Reopen(new WorkspaceSettings { Charts = new[] { odd } })!;
        pound.LoadBars(DrawingFixture.MinuteBars(120));

        Assert.Equal(
            new[]
            {
                "RSI on GBPUSD's chart has no setting \"optInFastPeriod\" that takes the value saved, so it keeps its first one.",
                "RSI on GBPUSD's chart has no setting \"optInTimePeriod\" that takes the value saved, so it keeps its first one.",
                "RSI on GBPUSD's chart has no setting \"optInTimePeriod\" that takes the value saved, so it keeps its first one.",
                "RSI on GBPUSD's chart has no line \"outSignal\", so its colour was left out.",
                "A line on GBPUSD's chart could not be put back, so it was left out.",
            },
            editor.Unpack(pound));
        Assert.Equal("RSI (14)", Assert.Single(pound.Indicators).Title);
        Assert.Equal(0, pound.Drawings.Count);
    }

    [Fact]
    public void A_chart_at_a_period_shorter_than_its_files_shows_the_files()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession euro = editor.Reopen(new WorkspaceSettings { Charts = new[] { Euro with { Period = Interval.MIN5 } } })!;
        euro.LoadFile(CsvFeedTests.Hourly(100), Euro.File!, Interval.MIN60);
        Assert.Equal(new[] { "EURUSD's chart was at M5, shorter than its bars', so it shows H1." }, editor.Unpack(euro));
        Assert.Equal(Interval.MIN60, euro.Period);
        Assert.Equal(Euro, editor.Remembered(new WorkspaceSettings()).Charts[0]);
    }

    private static string Folder() => Directory.CreateTempSubdirectory("fxpa-settings-").FullName;

    [Fact]
    public void A_file_an_older_version_wrote_is_copied_beside_it_before_it_is_first_written_over()
    {
        const string Older = """{ "version": 1, "symbol": "EURUSD", "period": "MIN15" }""";
        string folder = Folder();
        var store = new SettingsStore(folder);
        File.WriteAllText(store.FilePath, Older);

        Assert.Null(store.Save(Two));
        string copy = Path.Combine(folder, "settings.v1.json");
        Assert.Equal(copy, store.KeptCopy);
        Assert.Equal(Older, File.ReadAllText(copy));
        Assert.Equal(Two, store.Load());

        // A file of this version is written over with no copy.
        Assert.Null(store.Save(new WorkspaceSettings()));
        Assert.Equal(new[] { "settings.json", "settings.v1.json" }, Directory.GetFiles(folder).Select(Path.GetFileName).Order());

        // An older file again: a copy there already is never written over.
        File.WriteAllText(store.FilePath, Older.Replace("MIN15", "MIN30", StringComparison.Ordinal));
        Assert.Null(store.Save(Two));
        Assert.Equal(Older, File.ReadAllText(copy));
        Assert.Equal(Older.Replace("MIN15", "MIN30", StringComparison.Ordinal), File.ReadAllText(Path.Combine(folder, "settings.v1 (2).json")));
    }

    [Fact]
    public void A_save_tried_again_over_the_same_older_file_makes_no_second_copy()
    {
        const string Older = """{ "version": 1, "symbol": "EURUSD" }""";
        string folder = Folder();
        var store = new SettingsStore(folder);
        File.WriteAllText(store.FilePath, Older);
        File.WriteAllText(Path.Combine(folder, "settings.v1.json"), Older);

        Assert.Null(store.Save(Two));
        Assert.Equal(new[] { "settings.json", "settings.v1.json" }, Directory.GetFiles(folder).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("""{ "symbol": "EURUSD" }""")]
    [InlineData("""{ "version": "1" }""")]
    public void A_file_that_is_no_settings_file_or_has_no_version_is_kept_as_the_old_one(string text)
    {
        string folder = Folder();
        var store = new SettingsStore(folder);
        File.WriteAllText(store.FilePath, text);
        Assert.Null(store.Save(Two));
        Assert.Equal(text, File.ReadAllText(Path.Combine(folder, "settings.old.json")));
    }

    [Fact]
    public void An_older_file_that_cannot_be_copied_is_not_written_over_and_the_reason_is_said()
    {
        const string Older = """{ "version": 1, "symbol": "EURUSD" }""";
        string folder = Folder();
        var store = new SettingsStore(folder);
        File.WriteAllText(store.FilePath, Older);
        string copy = Path.Combine(folder, "settings.v1.json");
        Directory.CreateDirectory(copy);

        string? failure = store.Save(Two);
        Assert.NotNull(failure);
        Assert.StartsWith($"The settings were not saved: {store.FilePath} could not be copied to {copy} first (", failure);
        Assert.EndsWith("), so it is left as it is.", failure);
        Assert.Equal(Older, File.ReadAllText(store.FilePath));
        Assert.Null(store.KeptCopy);
    }

    [Fact]
    public void A_file_a_newer_version_wrote_is_known_from_its_load()
    {
        string folder = Folder();
        var store = new SettingsStore(folder);
        File.WriteAllText(store.FilePath, """{ "version": 3 }""");
        store.Load();
        Assert.True(store.LeftANewerFile);
        File.WriteAllText(store.FilePath, SettingsFile.Write(Two));
        store.Load();
        Assert.False(store.LeftANewerFile);
    }
}
