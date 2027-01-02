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
public class ChartSettingsTests : IDisposable
{
    private readonly FactFolders _made = new();

    public void Dispose() => _made.Dispose();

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
              ],
              "keptCharts": []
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
    [InlineData("\"charts\": 5", "The settings file's charts could not be read, so they were left out.")]
    [InlineData("\"charts\": [ 5 ]", "The settings file's 1st chart names no symbol, so it was left out.")]
    [InlineData("\"charts\": [ { \"period\": \"MIN5\" } ]", "The settings file's 1st chart names no symbol, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"XXXYYY\" } ]", "The settings file's 1st chart is of \"XXXYYY\", a symbol FXPA does not chart, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"UNKNOWN\" } ]", "The settings file's 1st chart is of \"UNKNOWN\", a symbol FXPA does not chart, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"period\": \"MIN7\" } ]", "GBPUSD's chart's period could not be read, so M1 was taken.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"file\": 3 } ]", "GBPUSD's chart's file could not be read, so it charts the bundled history.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": 7 } ] } ]", "GBPUSD's 1st indicator could not be read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Nothing\" } ] } ]", "GBPUSD's 1st indicator, \"Nothing\", is not one FXPA offers, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Rsi\", \"settings\": { \"optInTimePeriod\": true } } ] } ]", "GBPUSD's 1st indicator, RSI, has a setting \"optInTimePeriod\" that could not be read, so it keeps its first value.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Rsi\", \"colours\": { \"outReal\": \"red\" } } ] } ]", "GBPUSD's 1st indicator, RSI, has a colour for \"outReal\" that could not be read, so it keeps its first colour.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"indicators\": [ { \"name\": \"Rsi\", \"paneShare\": 1.5 } ] } ]", "GBPUSD's 1st indicator, RSI, has a pane height that could not be read, so it keeps its first height.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"drawings\": [ { \"kind\": \"Segment\", \"colour\": \"#FFFFFF\", \"points\": [ { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.1 } ] } ] } ]", "GBPUSD's 1st drawing could not be read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"drawings\": [ { \"kind\": \"Text\", \"colour\": \"#FFFFFF\", \"points\": [ { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.1 } ] } ] } ]", "GBPUSD's 1st drawing could not be read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"drawings\": [ { \"kind\": \"Line\", \"colour\": \"#FFFFFF\", \"points\": [ { \"time\": \"27.12.2010\", \"price\": 1.1 }, { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.2 } ] } ] } ]", "GBPUSD's 1st drawing could not be read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\", \"drawings\": [ { \"kind\": \"Teapot\", \"colour\": \"#FFFFFF\", \"points\": [] } ] } ]", "GBPUSD's 1st drawing is a \"Teapot\", which FXPA does not draw, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"GBPUSD\" } ], \"activeChart\": 1", "The settings file's \"activeChart\" could not be read, so the first chart, GBPUSD's, is shown.")]
    public void An_entry_that_cannot_be_read_is_said_by_its_chart_and_the_rest_are_kept(string entry, string said)
    {
        string text = "{ \"version\": 2, \"lots\": \"0.30\", " + entry + ", \"period\": \"MIN5\" }";
        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Equal(new[] { said }, notes);
        Assert.Equal("0.30", read.Lots);
        Assert.Equal(Interval.MIN5, read.Period);
        Assert.Equal(0, read.ActiveChart);
    }

    [Fact]
    public void A_second_chart_of_a_symbol_is_left_out_and_the_first_kept()
    {
        string text = "{ \"charts\": [ { \"symbol\": \"GBPUSD\", \"period\": \"MIN5\" }, { \"symbol\": \"GBPUSD\" }, { \"symbol\": \"EURUSD\" } ] }";
        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Equal(new[] { "The settings file's 2nd chart is a second chart of GBPUSD, so it was left out and the first kept." }, notes);
        Assert.Equal(new[] { new ChartSettings(Symbol.GBPUSD, Interval.MIN5), new ChartSettings(Symbol.EURUSD, Interval.MIN1) }, read.Charts);
    }

    [Theory]
    [InlineData(2, 1, null)]
    [InlineData(0, 0, null)]
    [InlineData(1, 0, "The chart that was shown was left out, so the first chart, GBPUSD's, is shown.")]
    [InlineData(3, 0, "The settings file's \"activeChart\" could not be read, so the first chart, GBPUSD's, is shown.")]
    public void The_chart_shown_is_the_one_the_file_names_whatever_charts_before_it_were_left_out(int active, int shown, string? said)
    {
        string text = "{ \"activeChart\": " + active + ", \"charts\": [ { \"symbol\": \"GBPUSD\" }, { \"symbol\": \"XAUUSD\" }, { \"symbol\": \"EURUSD\" } ] }";
        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, read.Charts.Select(chart => chart.Symbol));
        Assert.Equal(shown, read.ActiveChart);
        Assert.Equal(said is null ? 1 : 2, notes.Count);
        if (said is not null)
        {
            Assert.Equal(said, notes[1]);
        }
    }

    [Fact]
    public void Each_thing_left_out_is_said_once_and_by_its_chart()
    {
        string text = """
            {
              "version": 2,
              "activeChart": 0,
              "charts": [
                {
                  "symbol": "GBPUSD",
                  "indicators": [ { "name": "Rsi" }, { "name": "Rsi", "settings": { "optInTimePeriod": true } }, { "name": "Rsi", "settings": { "optInTimePeriod": false } } ],
                  "drawings": [ { "kind": "Teapot" }, { "kind": "Teapot" } ]
                },
                { "symbol": "EURUSD", "drawings": [ { "kind": "Teapot" } ] }
              ]
            }
            """;
        SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Equal(notes.Count, notes.Distinct().Count());
        Assert.Equal(5, notes.Count);
        Assert.All(notes, note => Assert.True(note.StartsWith("GBPUSD's ", StringComparison.Ordinal) || note.StartsWith("EURUSD's ", StringComparison.Ordinal), note));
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

    [Fact]
    public void A_chart_in_no_tab_that_holds_work_is_kept_and_put_back_when_its_symbol_is_shown_again()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession pound = editor.Bind(Symbol.GBPUSD);
        pound.LoadBars(DrawingFixture.BundledBars());
        pound.AddIndicator(IndicatorPicker.Create("Rsi"));
        pound.Drawings.Restore(DrawingKind.HorizontalLine, "#E9967A", string.Empty, new[] { new DrawingAnchor(At, 1.1234) });

        // The symbol box puts another symbol in the tab.
        editor.Bind(Symbol.EURUSD);
        Assert.Equal(new[] { Symbol.EURUSD }, editor.Tabs);
        WorkspaceSettings remembered = editor.Remembered(new WorkspaceSettings());
        Assert.Equal(new[] { Symbol.EURUSD }, remembered.Charts.Select(chart => chart.Symbol));
        ChartSettings kept = Assert.Single(remembered.KeptCharts);
        Assert.Equal(Symbol.GBPUSD, kept.Symbol);
        Assert.Single(kept.Indicators);
        Assert.Single(kept.Drawings);

        WorkspaceSettings read = SettingsFile.Read(SettingsFile.Write(remembered), out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Equal(remembered, read);

        // Held, it is remembered as it was read until its symbol is shown.
        var again = new WorkspaceEditor(SessionCatalogue.Default());
        Assert.NotNull(again.Reopen(read));
        Assert.Equal(new[] { Symbol.EURUSD }, again.Tabs);
        Assert.Equal(kept, again.Held(Symbol.GBPUSD));
        Assert.Equal(remembered.KeptCharts, again.Remembered(new WorkspaceSettings()).KeptCharts);
        AnalysisSession back = again.Bind(Symbol.GBPUSD);
        back.LoadBars(DrawingFixture.BundledBars());
        Assert.Empty(again.Unpack(back));
        Assert.Equal("RSI (14)", Assert.Single(back.Indicators).Title);
        Assert.Equal(1, back.Drawings.Count);

        // The euro's chart, with nothing on it, is not kept.
        Assert.Empty(again.Remembered(new WorkspaceSettings()).KeptCharts);
    }

    [Fact]
    public void A_chart_closed_with_work_on_it_is_kept_and_one_with_none_is_not()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        editor.Bind(Symbol.GBPUSD);
        editor.OpenTab(Symbol.EURUSD).SetPeriod(Interval.MIN15);
        editor.OpenTab(Symbol.USDJPY);
        Assert.True(editor.CloseTab(2));
        Assert.True(editor.CloseTab(1));
        Assert.Equal(new[] { new ChartSettings(Symbol.EURUSD, Interval.MIN15) }, editor.Remembered(new WorkspaceSettings()).KeptCharts);
    }

    [Fact]
    public void A_tab_not_yet_shown_is_titled_by_its_held_chart_and_closed_lets_its_file_go()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        editor.Reopen(new WorkspaceSettings { Charts = new[] { Pound, Euro }, ActiveChart = 0 });
        Assert.Equal("GBPUSD · M5", editor.TabTitle(0));
        Assert.Equal("EURUSD · H1", editor.TabTitle(1));
        Assert.Equal(Euro.File, editor.TabFile(1));
        Assert.Null(editor.TabFile(0));

        Assert.True(editor.CloseTab(1));
        Assert.Equal(new[] { Euro with { File = null, FilePeriod = Interval.MIN1 } }, editor.Remembered(new WorkspaceSettings()).KeptCharts);
        editor.OpenTab(Symbol.EURUSD);
        Assert.Null(editor.TabFile(1));
        Assert.Equal("EURUSD · H1", editor.TabTitle(1));
    }

    [Fact]
    public void A_file_that_could_not_be_read_at_the_start_is_remembered_until_another_is_opened_or_its_tab_closed()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        AnalysisSession euro = editor.Reopen(new WorkspaceSettings { Charts = new[] { Pound, Euro }, ActiveChart = 1 })!;

        // The host could not read the file, and charted the history.
        euro.LoadBars(DrawingFixture.BundledBars());
        editor.KeepFileAway(Symbol.EURUSD, Euro.File!, Interval.MIN60);
        Assert.Empty(editor.Unpack(euro));
        Assert.Equal(Euro.File, editor.FileAway(Symbol.EURUSD));
        Assert.Null(editor.TabFile(1));
        Assert.Equal(Euro, editor.Remembered(new WorkspaceSettings()).Charts[1]);

        editor.OpenFile(Symbol.EURUSD, CsvFeedTests.Hourly(50), "other.csv", Interval.MIN60);
        Assert.Null(editor.FileAway(Symbol.EURUSD));
        Assert.Equal("other.csv", editor.Remembered(new WorkspaceSettings()).Charts[1].File);

        editor.KeepFileAway(Symbol.EURUSD, Euro.File!, Interval.MIN60);
        Assert.True(editor.CloseTab(1));
        Assert.Null(editor.FileAway(Symbol.EURUSD));
        Assert.Null(Assert.Single(editor.Remembered(new WorkspaceSettings()).KeptCharts).File);
    }

    private string Folder() => _made.Create("fxpa-settings-");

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
