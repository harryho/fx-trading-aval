using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Core.Trading;

namespace Fxpa.Core.Settings;

/// <summary>
/// The settings as they are written: one JSON object, a name for each
/// value. Each value is read by itself. One that is missing, of the
/// wrong kind or out of its range takes its first-run value and is
/// named in a note, and the rest are kept: a file from an older or a
/// newer version, or one edited by hand, still opens the workspace. A
/// file a newer version wrote may hold what this one cannot read, so
/// it is said to be newer and is not for this version to write over.
/// </summary>
public static class SettingsFile
{
    public const string Name = "settings.json";

    public const int Version = 2;

    public const string OwnCopyName = "settings.v2.json";

    public const string UnreadCopyName = "settings.old.json";

    public static string Write(WorkspaceSettings settings)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("version", Version);
            json.WriteStartObject("window");
            json.WriteBoolean("maximised", settings.Window.Maximised);
            json.WriteNumber("width", settings.Window.Width);
            json.WriteNumber("height", settings.Window.Height);
            if (settings.Window.X is { } x && settings.Window.Y is { } y)
            {
                json.WriteNumber("x", x);
                json.WriteNumber("y", y);
            }

            json.WriteEndObject();
            json.WriteString("symbol", settings.Symbol.ToString());
            json.WriteString("period", settings.Period.ToString());
            json.WriteString("scheme", settings.Scheme.ToString());
            json.WriteBoolean("crosshair", settings.Crosshair);
            json.WriteBoolean("dataBox", settings.DataBox);
            json.WriteBoolean("chartShift", settings.ChartShift);
            json.WriteBoolean("limitView", settings.LimitView);
            json.WriteNumber("orderRows", settings.OrderRows);
            json.WriteNumber("sideWidth", settings.SideWidth);
            json.WriteStartArray("shut");
            foreach (string section in settings.Shut)
            {
                json.WriteStringValue(section);
            }

            json.WriteEndArray();
            json.WriteNumber("replaySpeed", settings.ReplaySpeed);
            json.WriteString("lots", settings.Lots);
            json.WriteNumber("activeChart", settings.ActiveChart);
            json.WriteStartArray("charts");
            foreach (ChartSettings chart in settings.Charts)
            {
                WriteChart(json, chart);
            }

            json.WriteEndArray();
            json.WriteStartArray("keptCharts");
            foreach (ChartSettings chart in settings.KeptCharts)
            {
                WriteChart(json, chart);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>
    /// Reads the settings a text holds. The notes say, in the trader's
    /// words, each value that could not be read and what was taken in
    /// its place, and each name this version does not read; a text that
    /// is not a settings file at all leaves every value at its first-run
    /// one. A file with no note was read whole: written back, it loses
    /// nothing. A newer file's names this version does not know are its
    /// own, and are not noted one by one.
    /// </summary>
    public static WorkspaceSettings Read(string text, out IReadOnlyList<string> notes)
    {
        var found = new List<string>();
        notes = found;
        WorkspaceSettings first = new();

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException)
        {
            found.Add("The settings file could not be read, so the workspace opened as on a first run.");
            return first;
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                found.Add("The settings file could not be read, so the workspace opened as on a first run.");
                return first;
            }

            bool newer = VersionOf(root) is { } version && version > Version;
            if (newer)
            {
                found.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The settings file was written by a newer FXPA (version {VersionOf(root)}; this one writes version {Version}): what this one knows was read, and the file is left as it is."));
            }

            Strays(root, TopNames, newer, found, name => $"The settings file holds \"{name}\", which this FXPA does not read, so it was left out.");
            var charts = new List<ChartSettings>();
            List<int> places = Charts(root, "charts", "chart", charts, newer, found);
            var kept = new List<ChartSettings>(charts);
            Charts(root, "keptCharts", "kept chart", kept, newer, found);
            return new WorkspaceSettings
            {
                Charts = charts,
                ActiveChart = ActiveChart(root, charts, places, found),
                KeptCharts = kept.GetRange(charts.Count, kept.Count - charts.Count),
                Window = Window(root, newer, found),
                Symbol = Named(root, "symbol", first.Symbol, found),
                Period = Named(root, "period", first.Period, found),
                Scheme = Named(root, "scheme", first.Scheme, found, scheme => scheme != AppearanceScheme.Custom),
                Crosshair = Switch(root, "crosshair", first.Crosshair, found),
                DataBox = Switch(root, "dataBox", first.DataBox, found),
                ChartShift = Switch(root, "chartShift", first.ChartShift, found),
                LimitView = Switch(root, "limitView", first.LimitView, found),
                OrderRows = Whole(root, "orderRows", first.OrderRows, OrderRowsSplit.LeastRows, MostOrderRows, found),
                SideWidth = Whole(root, "sideWidth", first.SideWidth, SideColumnSplit.OwnWidth, MostWindowPixels, found),
                Shut = Shut(root, found),
                ReplaySpeed = Speed(root, first.ReplaySpeed, found),
                Lots = Lots(root, first.Lots, found),
            };
        }
    }

    public static bool IsNewer(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(
                text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && VersionOf(document.RootElement) is { } version && version > Version;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// The name a file is copied to before this version first writes
    /// over it: "settings.v1.json" for a file an older version wrote,
    /// "settings.old.json" for one whose version cannot be read or that
    /// is no settings file at all, and "settings.v2.json" for one of
    /// this version that was not read whole; none for one of this
    /// version read whole, or a newer one.
    /// </summary>
    public static string? CopyName(string text, bool readWhole = true)
    {
        int? version = null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(
                text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                version = VersionOf(document.RootElement);
            }
        }
        catch (JsonException)
        {
        }

        return version switch
        {
            > Version => null,
            Version => readWhole ? null : OwnCopyName,
            >= 1 => string.Create(CultureInfo.InvariantCulture, $"settings.v{version}.json"),
            _ => UnreadCopyName,
        };
    }

    private static int? VersionOf(JsonElement root)
        => Has(root, "version", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int version)
            ? version
            : null;

    /// <summary>
    /// The lots the settings keep from a ticket's box: what is typed
    /// there, where a new order would be placed with it, and otherwise
    /// the lots kept before, with a note that says why.
    /// </summary>
    public static string LotsToKeep(string? typed, string kept, out string? note)
    {
        note = null;
        if (string.IsNullOrWhiteSpace(typed))
        {
            return kept;
        }

        string lots = typed.Trim();
        string? refusal = lots.Length > MostLotsLetters ? "too long to be a volume" : null;
        if (refusal is null && OrderTicket.PlacesVolume(lots, out refusal))
        {
            return lots;
        }

        note = $"The ticket's lots \"{lots}\" were not kept in the settings ({refusal}), so {kept} was.";
        return kept;
    }

    public const int MostLotsLetters = 16;

    /// <summary>More rows than any screen has room for are a mistake in the file.</summary>
    public const int MostOrderRows = 200;

    private static WindowPlacement Window(JsonElement root, bool newer, List<string> notes)
    {
        WindowPlacement first = WindowPlacement.FirstRun;
        if (!Has(root, "window", out JsonElement window))
        {
            return first;
        }

        if (window.ValueKind != JsonValueKind.Object)
        {
            notes.Add(Taken("window", "the first run's"));
            return first;
        }

        Strays(window, WindowNames, newer, notes, name => $"The settings file's window holds \"{name}\", which this FXPA does not read, so it was left out.");
        int? x = null;
        int? y = null;
        if (Has(window, "x", out JsonElement left) && Has(window, "y", out JsonElement top))
        {
            if (left.ValueKind == JsonValueKind.Number && left.TryGetInt32(out int atX)
                && top.ValueKind == JsonValueKind.Number && top.TryGetInt32(out int atY))
            {
                x = atX;
                y = atY;
            }
            else
            {
                notes.Add(Taken("window.x and window.y", "the middle of the screen"));
            }
        }

        return new WindowPlacement(
            Switch(window, "maximised", first.Maximised, notes, "window."),
            Whole(window, "width", first.Width, WindowPlacement.SmallestWidth, MostWindowPixels, notes, "window."),
            Whole(window, "height", first.Height, WindowPlacement.SmallestHeight, MostWindowPixels, notes, "window."),
            x,
            y);
    }

    public const int MostWindowPixels = 32767;

    private static bool Switch(JsonElement owner, string name, bool first, List<string> notes, string prefix = "")
    {
        if (!Has(owner, name, out JsonElement value))
        {
            return first;
        }

        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        notes.Add(Taken(prefix + name, first ? "on" : "off"));
        return first;
    }

    private static int Whole(JsonElement owner, string name, int first, int least, int most, List<string> notes, string prefix = "")
    {
        if (!Has(owner, name, out JsonElement value))
        {
            return first;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int read) && read >= least && read <= most)
        {
            return read;
        }

        notes.Add(Taken(prefix + name, first.ToString(CultureInfo.InvariantCulture)));
        return first;
    }

    private static T Named<T>(JsonElement owner, string name, T first, List<string> notes, Func<T, bool>? offered = null, string? said = null)
        where T : struct, Enum
    {
        if (!Has(owner, name, out JsonElement value))
        {
            return first;
        }

        if (IsName(value, out T read) && (offered is null || offered(read)))
        {
            return read;
        }

        notes.Add(said ?? Taken(name, first.ToString()));
        return first;
    }

    private static IReadOnlyList<string> Shut(JsonElement root, List<string> notes)
    {
        if (!Has(root, "shut", out JsonElement value))
        {
            return Array.Empty<string>();
        }

        var shut = new List<string>();
        bool readable = value.ValueKind == JsonValueKind.Array;
        if (readable)
        {
            foreach (JsonElement entry in value.EnumerateArray())
            {
                string? name = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
                if (name is null || !Known(name) || shut.Contains(name))
                {
                    readable = false;
                    break;
                }

                shut.Add(name);
            }
        }

        if (readable)
        {
            return shut;
        }

        notes.Add(Taken("shut", "every section open"));
        return Array.Empty<string>();
    }

    private static bool Known(string section)
    {
        foreach (string name in SideColumnSplit.Sections)
        {
            if (name == section)
            {
                return true;
            }
        }

        return false;
    }

    private static int Speed(JsonElement root, int first, List<string> notes)
    {
        if (!Has(root, "replaySpeed", out JsonElement value))
        {
            return first;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int read))
        {
            foreach (int speed in SessionReplay.Speeds)
            {
                if (speed == read)
                {
                    return read;
                }
            }
        }

        notes.Add(Taken("replaySpeed", SessionReplay.SpeedLabel(first)));
        return first;
    }

    private static string Lots(JsonElement root, string first, List<string> notes)
    {
        if (!Has(root, "lots", out JsonElement value))
        {
            return first;
        }

        if (value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: > 0 and <= MostLotsLetters } read
            && OrderTicket.PlacesVolume(read, out _))
        {
            return read;
        }

        notes.Add(Taken("lots", first));
        return first;
    }

    /// <summary>The value an object holds under a name; the last, where a name is written twice.</summary>
    private static bool Has(JsonElement owner, string name, out JsonElement value)
    {
        value = default;
        bool found = false;
        foreach (JsonProperty entry in owner.EnumerateObject())
        {
            if (entry.NameEquals(name))
            {
                value = entry.Value;
                found = true;
            }
        }

        return found;
    }

    private static string Taken(string name, string instead)
        => $"The settings file's \"{name}\" could not be read, so {instead} was taken.";

    private static readonly string[] TopNames =
    {
        "version", "window", "symbol", "period", "scheme", "crosshair", "dataBox", "chartShift", "limitView",
        "orderRows", "sideWidth", "shut", "replaySpeed", "lots", "activeChart", "charts", "keptCharts",
    };

    private static readonly string[] WindowNames = { "maximised", "width", "height", "x", "y" };

    private static readonly string[] ChartNames = { "symbol", "period", "file", "filePeriod", "indicators", "drawings" };

    private static readonly string[] IndicatorNames = { "name", "settings", "colours", "paneShare" };

    private static readonly string[] DrawingNames = { "kind", "colour", "text", "points" };

    private static readonly string[] PointNames = { "time", "price" };

    /// <summary>
    /// Notes each name an object holds that this version does not read:
    /// written back, it would be lost. A newer file's are its own.
    /// </summary>
    private static void Strays(JsonElement owner, string[] known, bool newer, List<string> notes, Func<string, string> said)
    {
        if (newer)
        {
            return;
        }

        var noted = new List<string>();
        foreach (JsonProperty entry in owner.EnumerateObject())
        {
            if (Array.IndexOf(known, entry.Name) < 0 && !noted.Contains(entry.Name))
            {
                noted.Add(entry.Name);
                notes.Add(said(entry.Name));
            }
        }
    }

    private static string Ordinal(int place)
    {
        int n = place + 1;
        string suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n.ToString(CultureInfo.InvariantCulture) + suffix;
    }

    private static void WriteChart(Utf8JsonWriter json, ChartSettings chart)
    {
        json.WriteStartObject();
        json.WriteString("symbol", chart.Symbol.ToString());
        json.WriteString("period", chart.Period.ToString());
        if (chart.File is { } file)
        {
            json.WriteString("file", file);
            json.WriteString("filePeriod", chart.FilePeriod.ToString());
        }

        json.WriteStartArray("indicators");
        foreach (IndicatorSettings indicator in chart.Indicators)
        {
            json.WriteStartObject();
            json.WriteString("name", indicator.Name);
            json.WriteStartObject("settings");
            foreach (KeyValuePair<string, IndicatorSetting> setting in indicator.Settings)
            {
                if (setting.Value.Number is { } number)
                {
                    json.WriteNumber(setting.Key, number);
                }
                else
                {
                    json.WriteString(setting.Key, setting.Value.Choice);
                }
            }

            json.WriteEndObject();
            json.WriteStartObject("colours");
            foreach (KeyValuePair<string, string> colour in indicator.Colours)
            {
                json.WriteString(colour.Key, colour.Value);
            }

            json.WriteEndObject();
            if (indicator.PaneShare is { } share)
            {
                json.WriteNumber("paneShare", share);
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteStartArray("drawings");
        foreach (DrawingSettings drawing in chart.Drawings)
        {
            json.WriteStartObject();
            json.WriteString("kind", drawing.Kind.ToString());
            json.WriteString("colour", drawing.Colour);
            if (drawing.Text.Length > 0)
            {
                json.WriteString("text", drawing.Text);
            }

            json.WriteStartArray("points");
            foreach (DrawingAnchor point in drawing.Points)
            {
                json.WriteStartObject();
                json.WriteString("time", point.Time.ToString(TimeFormat, CultureInfo.InvariantCulture));
                json.WriteNumber("price", point.Price);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss.FFFFFFF";

    /// <summary>
    /// Reads the charts a list holds onto the end of the charts read
    /// before it; the answer is the place in the list of each chart
    /// read. A chart whose symbol cannot be read, or that charts a
    /// symbol a chart before it charts, is left out; in a chart, an
    /// indicator, a setting, a colour or a drawing that cannot be read
    /// is left out and the rest are kept. Each is said by the chart's
    /// symbol and the thing.
    /// </summary>
    private static List<int> Charts(JsonElement root, string key, string called, List<ChartSettings> charts, bool newer, List<string> notes)
    {
        var places = new List<int>();
        if (!Has(root, key, out JsonElement value))
        {
            return places;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            notes.Add($"The settings file's {called}s could not be read, so they were left out.");
            return places;
        }

        int index = -1;
        foreach (JsonElement entry in value.EnumerateArray())
        {
            index++;
            string place = $"The settings file's {Ordinal(index)} {called}";
            if (entry.ValueKind != JsonValueKind.Object
                || !Has(entry, "symbol", out JsonElement symbolValue)
                || symbolValue.ValueKind != JsonValueKind.String)
            {
                notes.Add(place + " names no symbol, so it was left out.");
                continue;
            }

            if (!IsName(symbolValue, out Symbol symbol) || symbol == Symbol.UNKNOWN)
            {
                notes.Add($"{place} is of \"{symbolValue.GetString()}\", a symbol FXPA does not chart, so it was left out.");
                continue;
            }

            if (charts.Exists(chart => chart.Symbol == symbol))
            {
                notes.Add($"{place} is a second chart of {symbol}, so it was left out and the first kept.");
                continue;
            }

            string chartOf = symbol + "'s chart";
            Strays(entry, ChartNames, newer, notes, name => $"{chartOf} holds \"{name}\", which this FXPA does not read, so it was left out.");
            Interval period = Named(entry, "period", Interval.MIN1, notes, said: $"{chartOf}'s period could not be read, so {Intervals.Label(Interval.MIN1)} was taken.");
            string? file = null;
            Interval filePeriod = Interval.MIN1;
            if (Has(entry, "file", out JsonElement fileValue))
            {
                if (fileValue.ValueKind == JsonValueKind.String && fileValue.GetString() is { Length: > 0 } path)
                {
                    file = path;
                    filePeriod = Named(entry, "filePeriod", Interval.MIN1, notes, said: $"{chartOf}'s file period could not be read, so {Intervals.Label(Interval.MIN1)} was taken.");
                }
                else
                {
                    notes.Add($"{chartOf}'s file could not be read, so it charts the bundled history.");
                }
            }

            charts.Add(new ChartSettings(symbol, period)
            {
                File = file,
                FilePeriod = filePeriod,
                Indicators = Indicators(entry, symbol, newer, notes),
                Drawings = Drawings(entry, symbol, newer, notes),
            });
            places.Add(index);
        }

        return places;
    }

    /// <summary>
    /// The chart shown, among the charts read: the one the file names,
    /// wherever charts before it were left out.
    /// </summary>
    private static int ActiveChart(JsonElement root, List<ChartSettings> charts, List<int> places, List<string> notes)
    {
        if (!Has(root, "activeChart", out JsonElement value) || charts.Count == 0)
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int read) && read >= 0 && read < Count(root))
        {
            int at = places.IndexOf(read);
            if (at < 0)
            {
                notes.Add($"The chart that was shown was left out, so the first chart, {charts[0].Symbol}'s, is shown.");
            }

            return Math.Max(at, 0);
        }

        notes.Add($"The settings file's \"activeChart\" could not be read, so the first chart, {charts[0].Symbol}'s, is shown.");
        return 0;
    }

    private static int Count(JsonElement root)
        => Has(root, "charts", out JsonElement value) && value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() : 0;

    private static IReadOnlyList<IndicatorSettings> Indicators(JsonElement chart, Symbol symbol, bool newer, List<string> notes)
    {
        var indicators = new List<IndicatorSettings>();
        if (!Has(chart, "indicators", out JsonElement value))
        {
            return indicators;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            notes.Add($"{symbol}'s chart's indicators could not be read, so they were left out.");
            return indicators;
        }

        int index = -1;
        foreach (JsonElement entry in value.EnumerateArray())
        {
            index++;
            string place = $"{symbol}'s {Ordinal(index)} indicator";
            if (entry.ValueKind != JsonValueKind.Object
                || !Has(entry, "name", out JsonElement nameValue)
                || nameValue.ValueKind != JsonValueKind.String)
            {
                notes.Add(place + " could not be read, so it was left out.");
                continue;
            }

            if (!IndicatorPicker.Offers(nameValue.GetString()))
            {
                notes.Add($"{place}, \"{nameValue.GetString()}\", is not one FXPA offers, so it was left out.");
                continue;
            }

            string named = $"{place}, {IndicatorPicker.ShortNameFor(nameValue.GetString()!)},";
            Strays(entry, IndicatorNames, newer, notes, name => $"{named} holds \"{name}\", which this FXPA does not read, so it was left out.");
            var settings = new List<KeyValuePair<string, IndicatorSetting>>();
            if (Has(entry, "settings", out JsonElement settingsValue))
            {
                if (settingsValue.ValueKind != JsonValueKind.Object)
                {
                    notes.Add($"{named} has settings that could not be read, so it keeps its first ones.");
                }
                else
                {
                    foreach (JsonProperty setting in settingsValue.EnumerateObject())
                    {
                        if (setting.Value.ValueKind == JsonValueKind.Number && setting.Value.TryGetDouble(out double number) && double.IsFinite(number))
                        {
                            settings.Add(new(setting.Name, IndicatorSetting.Of(number)));
                        }
                        else if (setting.Value.ValueKind == JsonValueKind.String && setting.Value.GetString() is { Length: > 0 } choice)
                        {
                            settings.Add(new(setting.Name, IndicatorSetting.Named(choice)));
                        }
                        else
                        {
                            notes.Add($"{named} has a setting \"{setting.Name}\" that could not be read, so it keeps its first value.");
                        }
                    }
                }
            }

            var colours = new List<KeyValuePair<string, string>>();
            if (Has(entry, "colours", out JsonElement coloursValue))
            {
                if (coloursValue.ValueKind != JsonValueKind.Object)
                {
                    notes.Add($"{named} has colours that could not be read, so it keeps its first ones.");
                }
                else
                {
                    foreach (JsonProperty colour in coloursValue.EnumerateObject())
                    {
                        if (colour.Value.ValueKind == JsonValueKind.String && ColourCode.Read(colour.Value.GetString()) is { } code)
                        {
                            colours.Add(new(colour.Name, code));
                        }
                        else
                        {
                            notes.Add($"{named} has a colour for \"{colour.Name}\" that could not be read, so it keeps its first colour.");
                        }
                    }
                }
            }

            double? share = null;
            if (Has(entry, "paneShare", out JsonElement shareValue))
            {
                if (shareValue.ValueKind == JsonValueKind.Number && shareValue.TryGetDouble(out double read) && read > 0 && read < 1)
                {
                    share = read;
                }
                else
                {
                    notes.Add($"{named} has a pane height that could not be read, so it keeps its first height.");
                }
            }

            indicators.Add(new IndicatorSettings(nameValue.GetString()!) { Settings = settings, Colours = colours, PaneShare = share });
        }

        return indicators;
    }

    private static IReadOnlyList<DrawingSettings> Drawings(JsonElement chart, Symbol symbol, bool newer, List<string> notes)
    {
        var drawings = new List<DrawingSettings>();
        if (!Has(chart, "drawings", out JsonElement value))
        {
            return drawings;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            notes.Add($"{symbol}'s chart's drawings could not be read, so they were left out.");
            return drawings;
        }

        int index = -1;
        foreach (JsonElement entry in value.EnumerateArray())
        {
            index++;
            string place = $"{symbol}'s {Ordinal(index)} drawing";
            if (entry.ValueKind == JsonValueKind.Object
                && Has(entry, "kind", out JsonElement kindValue)
                && kindValue.ValueKind == JsonValueKind.String
                && !IsName(kindValue, out DrawingKind _))
            {
                notes.Add($"{place} is a \"{kindValue.GetString()}\", which FXPA does not draw, so it was left out.");
                continue;
            }

            if (Drawing(entry) is not { } drawing)
            {
                notes.Add(place + " could not be read, so it was left out.");
                continue;
            }

            string named = $"{place} ({DrawingKinds.Name(drawing.Kind).ToLowerInvariant()})";
            Strays(entry, DrawingNames, newer, notes, name => $"{named} holds \"{name}\", which this FXPA does not read, so it was left out.");
            Has(entry, "points", out JsonElement points);
            foreach (JsonElement point in points.EnumerateArray())
            {
                Strays(point, PointNames, newer, notes, name => $"{named} has a point that holds \"{name}\", which this FXPA does not read, so it was left out.");
            }

            drawings.Add(drawing);
        }

        return drawings;
    }

    /// <summary>A drawing read whole, or none: a drawing missing a point or its colour is not the trader's.</summary>
    private static DrawingSettings? Drawing(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object
            || !Has(entry, "kind", out JsonElement kindValue)
            || !IsName(kindValue, out DrawingKind kind)
            || !Has(entry, "colour", out JsonElement colourValue)
            || colourValue.ValueKind != JsonValueKind.String
            || ColourCode.Read(colourValue.GetString()) is not { } colour
            || !Has(entry, "points", out JsonElement pointsValue)
            || pointsValue.ValueKind != JsonValueKind.Array
            || pointsValue.GetArrayLength() != DrawingKinds.PointsNeeded(kind))
        {
            return null;
        }

        string text = string.Empty;
        if (Has(entry, "text", out JsonElement textValue))
        {
            if (textValue.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            text = textValue.GetString()!;
        }

        if ((kind == DrawingKind.Text) == string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var points = new List<DrawingAnchor>();
        foreach (JsonElement point in pointsValue.EnumerateArray())
        {
            if (point.ValueKind != JsonValueKind.Object
                || !Has(point, "time", out JsonElement timeValue)
                || timeValue.ValueKind != JsonValueKind.String
                || !DateTime.TryParseExact(timeValue.GetString(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time)
                || !Has(point, "price", out JsonElement priceValue)
                || priceValue.ValueKind != JsonValueKind.Number
                || !priceValue.TryGetDouble(out double price)
                || !double.IsFinite(price))
            {
                return null;
            }

            points.Add(new DrawingAnchor(time, price));
        }

        return new DrawingSettings(kind, colour, text, points);
    }

    /// <summary>An enum's name and nothing else: the parser would also take a number, and a list of names.</summary>
    private static bool IsName<T>(JsonElement value, out T read)
        where T : struct, Enum
    {
        read = default;
        return value.ValueKind == JsonValueKind.String
               && value.GetString() is { } written
               && Array.IndexOf(Enum.GetNames<T>(), written) >= 0
               && Enum.TryParse(written, ignoreCase: false, out read);
    }
}
