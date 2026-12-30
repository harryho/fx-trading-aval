using System;
using System.Collections.Generic;
using System.IO;

namespace Fxpa.Core.Settings;

/// <summary>
/// The settings file in its folder. A file that is not there is a
/// first run and no fault. A save writes beside the file and then
/// takes its place, so a run that is cut short leaves the old file
/// whole. A file a newer version wrote is never written over: it may
/// hold what this version would lose.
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

    public bool LeftANewerFile { get; private set; }

    /// <summary>Writes the settings. The answer is what went wrong, in the trader's words, or nothing.</summary>
    public string? Save(WorkspaceSettings settings)
    {
        string beside = FilePath + ".new";
        try
        {
            LeftANewerFile = File.Exists(FilePath) && SettingsFile.IsNewer(File.ReadAllText(FilePath));
            if (LeftANewerFile)
            {
                return null;
            }

            Directory.CreateDirectory(Folder);
            File.WriteAllText(beside, SettingsFile.Write(settings));
            File.Move(beside, FilePath, overwrite: true);
            return null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return $"The settings could not be saved to {FilePath}: {failure.Message}";
        }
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
