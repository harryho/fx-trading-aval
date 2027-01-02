using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Fxpa.Core.Logging;

/// <summary>
/// The log of one run: a text file of its own in the logs folder, named
/// by the moment the run started, one line to an entry - the time, the
/// level and what happened - with a fault's own lines indented under
/// its entry. The newest few files are kept and older ones removed. The
/// log never stops the program: a folder that cannot be written leaves
/// a log that takes entries and writes none, and says why. Nothing in
/// it leaves the machine.
/// </summary>
public sealed class RunLog : IDisposable
{
    /// <summary>How many runs' files the folder keeps, this run's among them.</summary>
    public const int FilesKept = 10;

    public const string Prefix = "fxpa-";

    public const string Extension = ".log";

    private readonly object _gate = new();
    private readonly Func<DateTime> _clock;
    private TextWriter? _writer;

    private RunLog(string? filePath, TextWriter? writer, Func<DateTime> clock, string? failure)
    {
        FilePath = filePath;
        _writer = writer;
        _clock = clock;
        Failure = failure;
    }

    /// <summary>A log that writes nowhere, for a program that keeps none.</summary>
    public static RunLog None { get; } = new(null, null, () => DateTime.MinValue, null);

    /// <summary>The file this run writes, or nothing where there is none.</summary>
    public string? FilePath { get; }

    /// <summary>Why this run has no file, in the trader's words; nothing where it has one.</summary>
    public string? Failure { get; private set; }

    /// <summary>Where the log is, or why there is none: the line a fault report quotes.</summary>
    public string Whereabouts => FilePath ?? Failure ?? "no log is kept";

    /// <summary>Whether an entry made now reaches a file.</summary>
    public bool Writes
    {
        get
        {
            lock (_gate)
            {
                return _writer is not null;
            }
        }
    }

    public static RunLog Open(string folder, Func<DateTime> clock, Func<string, string, string[]>? listing = null)
    {
        string path;
        StreamWriter writer;
        try
        {
            Directory.CreateDirectory(folder);
            path = Path.Combine(folder, FileName(clock()));
            writer = new StreamWriter(path, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = true,
            };
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new RunLog(null, null, clock, $"No log is kept: {folder} could not be written ({fault.Message})");
        }

        var log = new RunLog(path, writer, clock, null);
        try
        {
            Prune(folder, path, listing ?? Directory.GetFiles);
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException)
        {
            // The run has its log all the same; the older files wait for the next run.
            log.Error($"The older logs in {folder} could not be removed ({fault.Message})");
        }

        return log;
    }

    /// <summary>The name of the file of a run that started at a moment. Names sort by time.</summary>
    public static string FileName(DateTime started)
        => Prefix + started.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture) + Extension;

    public static string Entry(DateTime at, string level, string message)
    {
        string[] lines = message.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var entry = new StringBuilder();
        entry.Append(at.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(": ").Append(level).Append(", ").Append(lines[0]);
        for (int i = 1; i < lines.Length; i++)
        {
            entry.Append('\n').Append("    ").Append(lines[i].TrimStart());
        }

        return entry.ToString();
    }

    public void Info(string message) => Write("INFO", message);

    public void Error(string message) => Write("ERROR", message);

    /// <summary>A fault with what was being done: its kind, its message and where it was raised.</summary>
    public void Error(string message, Exception fault) => Write("ERROR", message + ": " + fault);

    private void Write(string level, string message)
    {
        lock (_gate)
        {
            if (_writer is null)
            {
                return;
            }

            try
            {
                _writer.WriteLine(Entry(_clock(), level, message));
            }
            catch (Exception fault)
            {
                // Whatever stopped the writer, the log must not be the next fault.
                Failure = $"The log stopped: {FilePath} could not be written ({fault.Message})";
                _writer = null;
            }
        }
    }

    // This run's own file is never one of those removed, whatever its name sorts as:
    // a clock put back names it before the files already there.
    private static void Prune(string folder, string own, Func<string, string, string[]> listing)
    {
        var others = new List<string>();
        foreach (string file in listing(folder, Prefix + "*" + Extension))
        {
            if (!string.Equals(Path.GetFileName(file), Path.GetFileName(own), StringComparison.Ordinal))
            {
                others.Add(file);
            }
        }

        others.Sort(StringComparer.Ordinal);
        for (int i = 0; i < others.Count - (FilesKept - 1); i++)
        {
            try
            {
                File.Delete(others[i]);
            }
            catch (Exception fault) when (fault is IOException or UnauthorizedAccessException)
            {
                // A file another program holds open stays; the next run tries again.
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}

/// <summary>
/// How a fault nobody caught is told to the trader. The status bar says
/// first that the program goes on; what the fault said and where its
/// details are go in the line's tip and in the diagnostics.
/// </summary>
public static class FaultReport
{
    public const string Kind = "unexpected error";

    public const string Logged = "FXPA is still running — an error was logged";

    public const string NotLogged = "FXPA is still running — an error happened and no log is kept";

    /// <summary>The status bar's line: true of the log as it stands.</summary>
    public static string Line(RunLog log) => log.Writes ? Logged : NotLogged;

    public static string Said(Exception fault)
    {
        string said = fault.Message.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Trim();
        if (said.Length == 0)
        {
            said = "A fault with no message";
        }

        if (!said.EndsWith('.'))
        {
            said += ".";
        }

        return said;
    }

    /// <summary>The line's tip: the line, what the fault said, and where the details are.</summary>
    public static string Tip(string said, RunLog log)
        => Line(log) + ": " + said + " "
           + (log.Writes ? "The details are in the log: " + log.FilePath : log.Failure ?? "No log is kept.");
}
