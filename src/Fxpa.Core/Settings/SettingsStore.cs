using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Fxpa.Core.Settings;

/// <summary>
/// The settings file in its folder. A file that is not there is a
/// first run and no fault. A save writes beside the file and then
/// takes its place, so a run that is cut short leaves the old file
/// whole. A file a newer version wrote is never written over: it may
/// hold what this version would lose. A file an older version wrote,
/// one that cannot be read, and one this version read only in part are
/// copied beside it, byte for byte, before they are first written
/// over, and are not written over where they cannot be copied.
/// </summary>
public sealed class SettingsStore
{
    public SettingsStore(string folder)
    {
        Folder = folder;
    }

    public string Folder { get; }

    public string FilePath => Path.Combine(Folder, SettingsFile.Name);

    /// <summary>What the last load could not read, in the trader's words; empty after a clean one.</summary>
    public IReadOnlyList<string> Notes { get; private set; } = Array.Empty<string>();

    public WorkspaceSettings Load()
    {
        Notes = Array.Empty<string>();
        _readWhole = true;
        string text;
        try
        {
            if (!File.Exists(FilePath))
            {
                return new WorkspaceSettings();
            }

            text = Decode(File.ReadAllBytes(FilePath));
            LeftANewerFile = SettingsFile.IsNewer(text);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            _readWhole = false;
            Notes = new[] { $"The settings file could not be opened ({failure.Message}), so the workspace opened as on a first run." };
            return new WorkspaceSettings();
        }

        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Notes = notes;
        _readWhole = notes.Count == 0;
        return read;
    }

    /// <summary>
    /// Says that what was read could not all be put back, so the file
    /// holds what the next save would lose: it is copied first.
    /// </summary>
    public void OweACopy() => _readWhole = false;

    private bool _readWhole = true;

    /// <summary>Whether the file there was written by a newer version, and so is left as it is.</summary>
    public bool LeftANewerFile { get; private set; }

    /// <summary>Where the file was copied before it was written over; none until it was.</summary>
    public string? KeptCopy { get; private set; }

    /// <summary>Where the file was copied and why, in the trader's words; none until it was.</summary>
    public string? KeptNote { get; private set; }

    /// <summary>Writes the settings. The answer is what went wrong, in the trader's words, or nothing.</summary>
    public string? Save(WorkspaceSettings settings)
    {
        string beside = FilePath + ".new";
        try
        {
            byte[]? there = File.Exists(FilePath) ? File.ReadAllBytes(FilePath) : null;
            string? text = there is null ? null : Decode(there);
            LeftANewerFile = text is not null && SettingsFile.IsNewer(text);
            if (LeftANewerFile)
            {
                return null;
            }

            if (there is not null && SettingsFile.CopyName(text!, _readWhole) is { } name)
            {
                KeptCopy = Keep(there, name);
                string which = name is SettingsFile.UnreadCopyName or SettingsFile.OwnCopyName
                    ? "The settings file, which this FXPA could not read whole,"
                    : "The settings file an older FXPA wrote";
                KeptNote = $"{which} was copied to {KeptCopy} before it was written over.";
            }

            Directory.CreateDirectory(Folder);
            File.WriteAllText(beside, SettingsFile.Write(settings));
            File.Move(beside, FilePath, overwrite: true);
            _readWhole = true;
            return null;
        }
        catch (KeepFailed failure)
        {
            return $"The settings were not saved: {FilePath} could not be copied to {failure.Copy} first ({failure.InnerException!.Message}), so it is left as it is.";
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return $"The settings could not be saved to {FilePath}: {failure.Message}";
        }
    }

    private static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Copies the file beside it under the first name no other file has,
    /// unless a copy of the same bytes is there already: a copy is never
    /// written over, and a save tried again makes no second one.
    /// </summary>
    private string Keep(byte[] bytes, string name)
    {
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        for (int n = 1; ; n++)
        {
            string copy = Path.Combine(Folder, n == 1 ? name : $"{stem} ({n}){extension}");
            try
            {
                if (File.Exists(copy))
                {
                    if (File.ReadAllBytes(copy).AsSpan().SequenceEqual(bytes))
                    {
                        return copy;
                    }

                    continue;
                }

                File.Copy(FilePath, copy, overwrite: false);
                return copy;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                throw new KeepFailed(copy, failure);
            }
        }
    }

    private sealed class KeepFailed(string copy, Exception inner) : Exception(inner.Message, inner)
    {
        public string Copy { get; } = copy;
    }
}

/// <summary>
/// Where the app keeps what it writes for one user. FXPA_HOME names
/// one folder for everything; without it the settings go where the
/// platform keeps a user's settings, and the logs where it keeps files
/// that stay on this machine.
/// </summary>
public static class AppFolders
{
    public const string HomeVariable = "FXPA_HOME";

    public const string AppName = "FXPA";

    public static string Settings() => Settings(Environment.GetEnvironmentVariable(HomeVariable));

    public static string Logs() => Logs(Environment.GetEnvironmentVariable(HomeVariable));

    public static string Settings(string? home)
        => string.IsNullOrWhiteSpace(home)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName)
            : home;

    public static string Logs(string? home)
        => string.IsNullOrWhiteSpace(home)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName, "logs")
            : Path.Combine(home, "logs");
}
