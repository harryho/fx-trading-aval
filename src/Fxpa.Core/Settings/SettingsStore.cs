using System;
using System.Collections.Generic;
using System.IO;

namespace Fxpa.Core.Settings;

/// <summary>
/// The settings file in its folder. A file that is not there is a
/// first run and no fault. A save writes beside the file and then
/// takes its place, so a run that is cut short leaves the old file
/// whole. A file a newer version wrote is never written over: it may
/// hold what this version would lose. A file an older version wrote,
/// or one that cannot be read, is copied beside it before it is first
/// written over, and is not written over where it cannot be copied.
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
        string text;
        try
        {
            if (!File.Exists(FilePath))
            {
                return new WorkspaceSettings();
            }

            text = File.ReadAllText(FilePath);
            LeftANewerFile = SettingsFile.IsNewer(text);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Notes = new[] { $"The settings file could not be opened ({failure.Message}), so the workspace opened as on a first run." };
            return new WorkspaceSettings();
        }

        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Notes = notes;
        return read;
    }

    /// <summary>Whether the file there was written by a newer version, and so is left as it is.</summary>
    public bool LeftANewerFile { get; private set; }

    /// <summary>Where the file an older version wrote was copied before it was written over; none until it was.</summary>
    public string? KeptCopy { get; private set; }

    /// <summary>Writes the settings. The answer is what went wrong, in the trader's words, or nothing.</summary>
    public string? Save(WorkspaceSettings settings)
    {
        string beside = FilePath + ".new";
        try
        {
            string? there = File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;
            LeftANewerFile = there is not null && SettingsFile.IsNewer(there);
            if (LeftANewerFile)
            {
                return null;
            }

            if (there is not null && SettingsFile.CopyName(there) is { } name)
            {
                KeptCopy = Keep(there, name);
            }

            Directory.CreateDirectory(Folder);
            File.WriteAllText(beside, SettingsFile.Write(settings));
            File.Move(beside, FilePath, overwrite: true);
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

    /// <summary>
    /// Copies the file's text beside it under the first name no other
    /// file has, unless a copy of the same text is there already: a
    /// copy is never written over, and a save tried again makes no
    /// second one.
    /// </summary>
    private string Keep(string text, string name)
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
                    if (File.ReadAllText(copy) == text)
                    {
                        return copy;
                    }

                    continue;
                }

                using (var stream = new FileStream(copy, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream))
                {
                    writer.Write(text);
                }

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
