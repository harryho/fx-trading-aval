using Fxpa.Core.Logging;
using Xunit;

namespace fxpa.tests;

public class RunLogTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "fxpa-logs-" + Guid.NewGuid().ToString("N"));

    private static readonly DateTime Started = new(2026, 12, 31, 20, 59, 7, 45);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void A_runs_file_is_named_by_the_moment_it_started_and_names_sort_by_time()
    {
        Assert.Equal("fxpa-2026-12-31_20-59-07-045.log", RunLog.FileName(Started));
        Assert.True(
            string.CompareOrdinal(RunLog.FileName(Started), RunLog.FileName(Started.AddMilliseconds(1))) < 0,
            "a later run's name does not sort after an earlier one's");
        Assert.True(
            string.CompareOrdinal(RunLog.FileName(new DateTime(2026, 9, 30)), RunLog.FileName(new DateTime(2026, 10, 1))) < 0,
            "October does not sort after September");
    }

    [Fact]
    public void An_entry_is_one_line_of_the_time_the_level_and_what_happened()
    {
        Assert.Equal(
            "2026-12-31 20:59:07.045: INFO, Opened GBPUSD with 3,300 bars.",
            RunLog.Entry(Started, "INFO", "Opened GBPUSD with 3,300 bars."));

        // A fault's own lines stand under its entry, indented.
        Assert.Equal(
            "2026-12-31 20:59:07.045: ERROR, Unexpected error: boom\n    at A.B()\n    at C.D()",
            RunLog.Entry(Started, "ERROR", "Unexpected error: boom\r\n   at A.B()\n   at C.D()"));
    }

    [Fact]
    public void Each_entry_is_in_the_file_as_soon_as_it_is_made()
    {
        DateTime now = Started;
        using RunLog log = RunLog.Open(_folder, () => now);
        Assert.Equal(Path.Combine(_folder, "fxpa-2026-12-31_20-59-07-045.log"), log.FilePath);
        Assert.Null(log.Failure);
        Assert.Equal(log.FilePath, log.Whereabouts);

        log.Info("FXPA started.");
        now = now.AddSeconds(2);
        log.Error("Failed data load for EURUSD: the history file is missing.");
        now = now.AddSeconds(1);
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException fault)
        {
            log.Error("Unexpected error", fault);
        }

        string[] lines = ReadWhileOpen(log.FilePath!);
        Assert.Equal("2026-12-31 20:59:07.045: INFO, FXPA started.", lines[0]);
        Assert.Equal("2026-12-31 20:59:09.045: ERROR, Failed data load for EURUSD: the history file is missing.", lines[1]);
        Assert.Equal("2026-12-31 20:59:10.045: ERROR, Unexpected error: System.InvalidOperationException: boom", lines[2]);
        Assert.StartsWith("    at fxpa.tests.RunLogTests.", lines[3]);
    }

    [Fact]
    public void The_folder_keeps_the_ten_newest_runs()
    {
        Directory.CreateDirectory(_folder);
        for (int day = 1; day <= 14; day++)
        {
            File.WriteAllText(Path.Combine(_folder, RunLog.FileName(new DateTime(2026, 12, day))), "an older run");
        }

        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not a log");

        using (RunLog.Open(_folder, () => Started))
        {
        }

        string[] kept = Directory.GetFiles(_folder, "fxpa-*.log").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
        Assert.Equal(RunLog.FilesKept, kept.Length);
        Assert.Equal("fxpa-2026-12-06_00-00-00-000.log", kept[0]);
        Assert.Equal("fxpa-2026-12-31_20-59-07-045.log", kept[^1]);
        Assert.True(File.Exists(Path.Combine(_folder, "notes.txt")), "a file that is no log was removed");
    }

    [Fact]
    public void A_folder_that_cannot_be_written_leaves_a_log_that_says_why_and_stops_nothing()
    {
        string file = Path.Combine(Path.GetTempPath(), "fxpa-logs-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(file, "in the way");
        try
        {
            using RunLog log = RunLog.Open(Path.Combine(file, "logs"), () => Started);
            Assert.Null(log.FilePath);
            Assert.StartsWith("No log is kept: " + Path.Combine(file, "logs") + " could not be written (", log.Failure);
            Assert.Equal(log.Failure, log.Whereabouts);
            log.Info("nobody reads this");
            log.Error("nor this", new InvalidOperationException("boom"));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void The_log_that_writes_nowhere_takes_entries_and_has_no_file()
    {
        RunLog.None.Info("nothing");
        RunLog.None.Error("nothing", new InvalidOperationException("boom"));
        Assert.Null(RunLog.None.FilePath);
        Assert.Null(RunLog.None.Failure);
        Assert.Equal("no log is kept", RunLog.None.Whereabouts);
    }

    [Fact]
    public void A_run_whose_clock_is_behind_ten_later_files_keeps_its_own_log()
    {
        // A clock put back names this run's file before the ten already there.
        Directory.CreateDirectory(_folder);
        for (int minute = 0; minute < RunLog.FilesKept; minute++)
        {
            File.WriteAllText(Path.Combine(_folder, RunLog.FileName(new DateTime(2027, 1, 1, 10, minute, 0))), "a later run");
        }

        using RunLog log = RunLog.Open(_folder, () => new DateTime(2027, 1, 1, 9, 30, 0));
        log.Info("this run");

        Assert.True(File.Exists(log.FilePath!), "the run removed its own log as it opened it");
        Assert.True(log.Writes);
        Assert.Equal("2027-01-01 09:30:00.000: INFO, this run", ReadWhileOpen(log.FilePath!)[0]);

        // The run's own and the nine newest of the others: the oldest other went.
        string[] kept = Directory.GetFiles(_folder, "fxpa-*.log").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
        Assert.Equal(RunLog.FilesKept, kept.Length);
        Assert.Equal(Path.GetFileName(log.FilePath), kept[0]);
        Assert.Equal("fxpa-2027-01-01_10-01-00-000.log", kept[1]);
    }

    [Fact]
    public void A_folder_whose_older_logs_cannot_be_listed_still_gets_this_runs_log()
    {
        // The fault is made with a folder that may be written and not
        // read, which a Unix file mode gives and Windows does not.
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        Directory.CreateDirectory(_folder);
        File.SetUnixFileMode(_folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            using RunLog log = RunLog.Open(_folder, () => Started);
            log.Info("this run");

            Assert.NotNull(log.FilePath);
            Assert.Null(log.Failure);
            Assert.True(log.Writes, "a prune that failed left the run without its log");
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            string[] lines = ReadWhileOpen(log.FilePath!);
            Assert.StartsWith("2026-12-31 20:59:07.045: ERROR, The older logs in " + _folder + " could not be removed (", lines[0]);
            Assert.Equal("2026-12-31 20:59:07.045: INFO, this run", lines[1]);
        }
        finally
        {
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void A_log_that_cannot_write_an_entry_stops_and_is_never_the_next_fault()
    {
        bool broken = false;
        using RunLog log = RunLog.Open(_folder, () => broken ? throw new InvalidOperationException("the clock stopped") : Started);
        log.Info("first");
        broken = true;

        // Not a fault of the disk, and still the log's to take.
        log.Error("second");

        Assert.False(log.Writes);
        Assert.Equal($"The log stopped: {log.FilePath} could not be written (the clock stopped)", log.Failure);
        Assert.Equal(FaultReport.NotLogged, FaultReport.Line(log));

        // Nothing more is tried.
        broken = false;
        log.Info("third");
        Assert.False(log.Writes);
        string text = File.ReadAllText(log.FilePath!);
        Assert.Contains("first", text);
        Assert.DoesNotContain("second", text);
        Assert.DoesNotContain("third", text);
    }

    [Fact]
    public void A_log_says_whether_an_entry_made_now_reaches_a_file()
    {
        RunLog log = RunLog.Open(_folder, () => Started);
        Assert.True(log.Writes);
        log.Dispose();
        Assert.False(log.Writes);
        Assert.False(RunLog.None.Writes);
    }

    [Fact]
    public void A_fault_is_told_with_the_reassurance_first_and_the_rest_in_the_tip()
    {
        using RunLog log = RunLog.Open(_folder, () => Started);
        Assert.Equal("unexpected error", FaultReport.Kind);

        // The status bar's line is the reassurance alone: it is never cut for a long message or a long path.
        Assert.Equal("FXPA is still running — an error was logged", FaultReport.Line(log));
        Assert.Equal("FXPA is still running — an error happened and no log is kept", FaultReport.Line(RunLog.None));

        // What the fault said, as one sentence.
        Assert.Equal("boom.", FaultReport.Said(new InvalidOperationException("boom")));
        Assert.Equal("The value was not a number.", FaultReport.Said(new FormatException("The value was\r\nnot a number.")));
        Assert.Equal("A fault with no message.", FaultReport.Said(new InvalidOperationException(string.Empty)));

        // The tip has all three parts: the line, what was said, where the details are.
        Assert.Equal(
            "FXPA is still running — an error was logged: boom. The details are in the log: " + log.FilePath,
            FaultReport.Tip("boom.", log));
        Assert.Equal(
            "FXPA is still running — an error happened and no log is kept: boom. No log is kept.",
            FaultReport.Tip("boom.", RunLog.None));
    }

    [Fact]
    public void A_fault_in_a_run_whose_folder_cannot_be_written_is_told_with_the_reason()
    {
        string file = Path.Combine(Path.GetTempPath(), "fxpa-logs-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(file, "in the way");
        try
        {
            using RunLog log = RunLog.Open(Path.Combine(file, "logs"), () => Started);
            Assert.False(log.Writes);
            Assert.Equal("FXPA is still running — an error happened and no log is kept", FaultReport.Line(log));
            Assert.Equal(FaultReport.NotLogged + ": boom. " + log.Failure, FaultReport.Tip("boom.", log));
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static string[] ReadWhileOpen(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
    }
}
