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

    public static RunLog Open(string folder, Func<DateTime> clock)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName(clock()));
            var writer = new StreamWriter(path, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = true,
            };
            Prune(folder);
            return new RunLog(path, writer, clock, null);
        }
        catch (Exception fault) when (fault is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new RunLog(null, null, clock, $"No log is kept: {folder} could not be written ({fault.Message})");
        }
    }

    /// <summary>The name of the file of a run that started at a moment. Names sort by time.</summary>
    public static string FileName(DateTime started)
        => Prefix + started.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture) + Extension;

    /// <summary>One entry as it is written.</summary>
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
            catch (Exception fault) when (fault is IOException or ObjectDisposedException)
            {
                Failure = $"The log stopped: {FilePath} could not be written ({fault.Message})";
                _writer = null;
            }
        }
    }

    private static void Prune(string folder)
    {
        var files = new List<string>(Directory.GetFiles(folder, Prefix + "*" + Extension));
        files.Sort(StringComparer.Ordinal);
        for (int i = 0; i < files.Count - FilesKept; i++)
        {
            try
            {
                File.Delete(files[i]);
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

/// <summary>What a fault nobody caught is called when the trader is told of it.</summary>
public static class FaultReport
{
    public const string Kind = "unexpected error";

    /// <summary>
    /// The fault in a sentence: what it said, that the program goes on,
    /// and where its details are.
    /// </summary>
    public static string Detail(Exception fault, RunLog log)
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

        return said + " FXPA is still running. The details are in the log: " + log.Whereabouts;
    }
}
