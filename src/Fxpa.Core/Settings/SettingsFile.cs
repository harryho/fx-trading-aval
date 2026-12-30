using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Fxpa.Core.Charting;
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

    public const int Version = 1;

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
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>
    /// Reads the settings a text holds. The notes say, in the trader's
    /// words, each value that could not be read and what was taken in
    /// its place; a text that is not a settings file at all leaves every
    /// value at its first-run one.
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

            if (VersionOf(root) is { } version && version > Version)
            {
                found.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The settings file was written by a newer FXPA (version {version}; this one writes version {Version}): what this one knows was read, and the file is left as it is."));
            }

            return new WorkspaceSettings
            {
                Window = Window(root, found),
                Symbol = Named(root, "symbol", first.Symbol, found),
                Period = Named(root, "period", first.Period, found),
                Scheme = Named(root, "scheme", first.Scheme, found, scheme => scheme != AppearanceScheme.Custom),
                Crosshair = Switch(root, "crosshair", first.Crosshair, found),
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

    private static WindowPlacement Window(JsonElement root, List<string> notes)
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

    private static T Named<T>(JsonElement owner, string name, T first, List<string> notes, Func<T, bool>? offered = null)
        where T : struct, Enum
    {
        if (!Has(owner, name, out JsonElement value))
        {
            return first;
        }

        // A name and nothing else: the parser would also take a number, and a list of names.
        if (value.ValueKind == JsonValueKind.String
            && value.GetString() is { } written
            && Array.IndexOf(Enum.GetNames<T>(), written) >= 0
            && Enum.TryParse(written, ignoreCase: false, out T read)
            && (offered is null || offered(read)))
        {
            return read;
        }

        notes.Add(Taken(name, first.ToString()));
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
}
