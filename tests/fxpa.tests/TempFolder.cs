using System.Runtime.CompilerServices;

namespace fxpa.tests;

/// <summary>
/// The one place facts make files of their own: a folder for this run,
/// under the machine's temp folder, which the run takes as its temp
/// folder, so whatever a fact or the app makes there lands in it. Each
/// fact removes what it made. The exit handler may not run to its end, so
/// each run removes what finished runs left.
/// </summary>
public static class TempFolder
{
    private const string RunPrefix = "fxpa-run-";

    public static readonly string Machine = Path.GetTempPath();

    public static readonly string Root = Path.Combine(Machine, RunPrefix + Environment.ProcessId);

    [ModuleInitializer]
    internal static void Start()
    {
        RemoveFinished();
        Directory.CreateDirectory(Root);
        foreach (string name in new[] { "TMPDIR", "TMP", "TEMP" })
        {
            Environment.SetEnvironmentVariable(name, Root);
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => Remove(Root);
    }

    public static void RemoveFinished()
    {
        foreach (string folder in Directory.EnumerateDirectories(Machine, RunPrefix + "*").ToList())
        {
            if (int.TryParse(Path.GetFileName(folder).AsSpan(RunPrefix.Length), out int id) && !Running(id))
            {
                Remove(folder);
            }
        }
    }

    private static bool Running(int id)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static DirectoryInfo Create(string prefix)
        => Directory.CreateDirectory(Path.Combine(Root, prefix + Guid.NewGuid().ToString("N")));

    public static bool Remove(string folder) => Remove(folder, path => Directory.Delete(path, recursive: true));

    // A folder can refuse to go while something still writes in it as the
    // run ends, after what it held is gone; it is tried again, briefly, so
    // no empty folder is left behind.
    public static bool Remove(string folder, Action<string> delete)
    {
        for (int tries = 0; tries < 20 && Directory.Exists(folder); tries++)
        {
            try
            {
                delete(folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }

        return !Directory.Exists(folder);
    }
}

public sealed class FactFolders : IDisposable
{
    private readonly List<string> _made = [];

    public string Create(string prefix)
    {
        string folder = TempFolder.Create(prefix).FullName;
        lock (_made)
        {
            _made.Add(folder);
        }

        return folder;
    }

    public void Dispose()
    {
        lock (_made)
        {
            foreach (string folder in _made)
            {
                TempFolder.Remove(folder);
            }
        }
    }
}
