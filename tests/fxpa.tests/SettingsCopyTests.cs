using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Fxpa.Core;
using Fxpa.Core.Settings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The copy of the settings file kept before it is first written over:
/// byte for byte, whatever its encoding, and made whenever the read left
/// something out - an older file, one that cannot be read, one that
/// cannot be opened, and one of this version read only in part.
/// </summary>
public class SettingsCopyTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fxpa-copy-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string SettingsPath => Path.Combine(_folder, SettingsFile.Name);

    private string In(string name) => Path.Combine(_folder, name);

    private const string Version1 = """
        {
          "version": 1,
          "symbol": "GBPUSD",
          "period": "MIN5",
          "scheme": "Light",
          "lots": "0.25"
        }

        """;

    private static byte[] Bom(Encoding encoding, string text) => encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();

    private string? SaveOver(byte[] bytes)
    {
        File.WriteAllBytes(SettingsPath, bytes);
        var store = new SettingsStore(_folder);
        WorkspaceSettings read = store.Load();
        string? failure = store.Save(read);
        Assert.Null(failure);
        return store.KeptCopy;
    }

    [Fact]
    public void An_older_file_written_with_a_byte_order_mark_is_read_and_copied_byte_for_byte()
    {
        byte[] original = Bom(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), Version1);
        File.WriteAllBytes(SettingsPath, original);
        var store = new SettingsStore(_folder);
        Assert.Equal(Interval.MIN5, store.Load().Period);
        Assert.Empty(store.Notes);

        Assert.Equal(In("settings.v1.json"), SaveOver(original));
        Assert.Equal(original, File.ReadAllBytes(In("settings.v1.json")));
    }

    [Theory]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    public void An_older_file_in_UTF_16_is_read_and_copied_byte_for_byte(string encodingName)
    {
        byte[] original = Bom(Encoding.GetEncoding(encodingName), Version1);
        File.WriteAllBytes(SettingsPath, original);
        var store = new SettingsStore(_folder);
        Assert.Equal(Interval.MIN5, store.Load().Period);

        Assert.Equal(In("settings.v1.json"), SaveOver(original));
        Assert.Equal(original, File.ReadAllBytes(In("settings.v1.json")));
        Assert.Contains("\"version\": 2,", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void A_hand_edit_saved_in_Windows_1252_is_kept_byte_for_byte_as_the_unread_copy()
    {
        byte[] latin = Encoding.ASCII.GetBytes("{ \"version\": 1, \"lots\": \"0.10\", \"note\": \"caf")
            .Concat(new byte[] { 0xE9 })
            .Concat(Encoding.ASCII.GetBytes("\" ")).ToArray();
        Assert.Equal(In(SettingsFile.UnreadCopyName), SaveOver(latin));
        Assert.Equal(latin, File.ReadAllBytes(In(SettingsFile.UnreadCopyName)));
    }

    [Fact]
    public void A_binary_file_in_the_settings_place_is_kept_byte_for_byte()
    {
        byte[] binary = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        Assert.Equal(In(SettingsFile.UnreadCopyName), SaveOver(binary));
        Assert.Equal(binary, File.ReadAllBytes(In(SettingsFile.UnreadCopyName)));
    }

    [Fact]
    public void A_copy_with_the_same_text_in_other_bytes_is_not_taken_for_the_file()
    {
        byte[] original = Encoding.UTF8.GetBytes(Version1);
        File.WriteAllBytes(In("settings.v1.json"), Bom(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), Version1));
        Assert.Equal(In("settings.v1 (2).json"), SaveOver(original));
        Assert.Equal(original, File.ReadAllBytes(In("settings.v1 (2).json")));

        // The same bytes there already are the copy: a save tried again makes no other.
        File.WriteAllBytes(SettingsPath, original);
        var again = new SettingsStore(_folder);
        again.Load();
        Assert.Null(again.Save(new WorkspaceSettings()));
        Assert.Equal(In("settings.v1 (2).json"), again.KeptCopy);
        Assert.Equal(3, Directory.GetFiles(_folder).Length);
    }

    [Theory]
    [InlineData("\"sound\": true", "The settings file holds \"sound\", which this FXPA does not read, so it was left out.")]
    [InlineData("\"window\": { \"width\": 1200, \"dpi\": 2 }", "The settings file's window holds \"dpi\", which this FXPA does not read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"EURUSD\", \"locked\": true } ]", "EURUSD's chart holds \"locked\", which this FXPA does not read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"EURUSD\", \"indicators\": [ { \"name\": \"Rsi\", \"hidden\": true } ] } ]", "EURUSD's 1st indicator, RSI, holds \"hidden\", which this FXPA does not read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"EURUSD\", \"indicators\": [ { \"name\": \"NOSUCH\" } ] } ]", "EURUSD's 1st indicator, \"NOSUCH\", is not one FXPA offers, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"XAUUSD\" } ]", "The settings file's 1st chart is of \"XAUUSD\", a symbol FXPA does not chart, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"EURUSD\", \"drawings\": [ { \"kind\": \"HorizontalLine\", \"colour\": \"#FFFFFF\", \"width\": 3, \"points\": [ { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.1 } ] } ] } ]", "EURUSD's 1st drawing (horizontal line) holds \"width\", which this FXPA does not read, so it was left out.")]
    [InlineData("\"charts\": [ { \"symbol\": \"EURUSD\", \"drawings\": [ { \"kind\": \"HorizontalLine\", \"colour\": \"#FFFFFF\", \"points\": [ { \"time\": \"2010-12-27T14:50:00\", \"price\": 1.1, \"style\": 2 } ] } ] } ]", "EURUSD's 1st drawing (horizontal line) has a point that holds \"style\", which this FXPA does not read, so it was left out.")]
    public void A_file_of_this_version_read_only_in_part_is_said_and_copied_before_it_is_written_over(string entry, string said)
    {
        string text = "{ \"version\": 2, " + entry + " }";
        byte[] original = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(SettingsPath, original);
        var store = new SettingsStore(_folder);
        store.Load();
        Assert.Equal(new[] { said }, store.Notes);

        Assert.Null(store.Save(new WorkspaceSettings()));
        Assert.Equal(In(SettingsFile.OwnCopyName), store.KeptCopy);
        Assert.Equal(original, File.ReadAllBytes(In(SettingsFile.OwnCopyName)));
        Assert.Equal($"The settings file, which this FXPA could not read whole, was copied to {In(SettingsFile.OwnCopyName)} before it was written over.", store.KeptNote);

        // Written whole by this version, the file is not copied again.
        Assert.Null(store.Save(new WorkspaceSettings { Lots = "0.30" }));
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void A_file_of_this_version_read_whole_is_written_over_with_no_copy()
    {
        File.WriteAllText(SettingsPath, SettingsFile.Write(new WorkspaceSettings { Lots = "0.20" }));
        var store = new SettingsStore(_folder);
        store.Load();
        Assert.Empty(store.Notes);
        Assert.Null(store.Save(new WorkspaceSettings()));
        Assert.Null(store.KeptCopy);
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void What_could_not_be_put_back_on_a_chart_owes_a_copy_of_the_file_that_held_it()
    {
        File.WriteAllText(SettingsPath, SettingsFile.Write(new WorkspaceSettings { Lots = "0.20" }));
        byte[] original = File.ReadAllBytes(SettingsPath);
        var store = new SettingsStore(_folder);
        store.Load();
        store.OweACopy();
        Assert.Null(store.Save(new WorkspaceSettings()));
        Assert.Equal(original, File.ReadAllBytes(In(SettingsFile.OwnCopyName)));
    }

    [Fact]
    public void A_file_that_could_not_be_opened_at_the_start_is_copied_before_it_is_first_written_over()
    {
        File.WriteAllText(SettingsPath, SettingsFile.Write(new WorkspaceSettings { Lots = "0.20" }));
        byte[] original = File.ReadAllBytes(SettingsPath);
        var store = new SettingsStore(_folder);
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(new WorkspaceSettings(), store.Load());
        }

        Assert.StartsWith("The settings file could not be opened (", Assert.Single(store.Notes));
        Assert.Null(store.Save(new WorkspaceSettings()));
        Assert.Equal(original, File.ReadAllBytes(In(SettingsFile.OwnCopyName)));
    }

    [Fact]
    public void A_newer_files_names_are_its_own_and_are_not_said_one_by_one()
    {
        string text = "{ \"version\": 3, \"layouts\": [], \"charts\": [ { \"symbol\": \"EURUSD\", \"locked\": true } ] }";
        SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Single(notes);
        Assert.StartsWith("The settings file was written by a newer FXPA", notes[0]);
    }

    [Fact]
    public void The_copy_of_a_file_of_this_version_is_named_by_the_version_written()
        => Assert.Equal(SettingsFile.OwnCopyName, $"settings.v{SettingsFile.Version}.json");
}
