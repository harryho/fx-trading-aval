using Xunit;

namespace fxpa.tests;

public class TempFolderTests
{
    private static string TestSources()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Fxpa.sln")))
        {
            dir = dir.Parent!;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "tests", "fxpa.tests");
    }

    [Fact]
    public void No_fact_makes_its_files_outside_the_runs_folder()
    {
        string[] outside = Directory.GetFiles(TestSources(), "*.cs")
            .Where(file => Path.GetFileName(file) is not ("TempFolder.cs" or "TempFolderTests.cs"))
            .Where(file =>
            {
                string text = File.ReadAllText(file);
                return text.Contains("GetTempPath(", StringComparison.Ordinal)
                       || text.Contains("CreateTempSubdirectory(", StringComparison.Ordinal)
                       || text.Contains("GetTempFileName(", StringComparison.Ordinal);
            })
            .Select(Path.GetFileName)
            .ToArray()!;
        Assert.Empty(outside);
    }

    [Fact]
    public void The_runs_folder_is_its_own_and_goes_with_all_it_holds()
    {
        Assert.Equal(Path.GetFullPath(TempFolder.Machine), Path.GetFullPath(Path.GetDirectoryName(TempFolder.Root)!) + Path.DirectorySeparatorChar);
        Assert.EndsWith(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), TempFolder.Root);

        DirectoryInfo made = TempFolder.Create("fxpa-remove-");
        Assert.StartsWith(TempFolder.Root + Path.DirectorySeparatorChar, made.FullName);
        Directory.CreateDirectory(Path.Combine(made.FullName, "inner"));
        File.WriteAllText(Path.Combine(made.FullName, "inner", "file.txt"), "x");

        Assert.True(TempFolder.Remove(made.FullName));
        Assert.False(Directory.Exists(made.FullName));
        Assert.True(TempFolder.Remove(made.FullName));
    }

    [Fact]
    public void A_run_removes_what_a_finished_run_left_and_keeps_its_own()
    {
        // No process has so high an id, and no other run names the same one.
        string finished = Path.Combine(TempFolder.Machine, "fxpa-run-" + (int.MaxValue - Environment.ProcessId));
        Directory.CreateDirectory(Path.Combine(finished, "fxpa-settings-late"));
        File.WriteAllText(Path.Combine(finished, "fxpa-settings-late", "settings.json"), "{}");

        TempFolder.RemoveFinished();

        Assert.False(Directory.Exists(finished));
        Assert.True(Directory.Exists(TempFolder.Root));
    }

    [Fact]
    public void A_folder_that_will_not_go_at_the_first_try_is_tried_again_and_goes_whole()
    {
        DirectoryInfo made = TempFolder.Create("fxpa-late-");
        string late = Path.Combine(made.FullName, "late.txt");
        File.WriteAllText(late, "x");
        int tries = 0;

        bool gone = TempFolder.Remove(made.FullName, folder =>
        {
            if (++tries == 1)
            {
                File.Delete(late);
                throw new IOException("Directory not empty");
            }

            Directory.Delete(folder, recursive: true);
        });

        Assert.True(gone);
        Assert.False(Directory.Exists(made.FullName));
        Assert.Equal(2, tries);
    }

    [Fact]
    public void Whatever_a_fact_or_the_app_makes_in_the_temp_folder_lands_in_the_runs_folder()
    {
        Assert.Equal(TempFolder.Root + Path.DirectorySeparatorChar, Path.GetTempPath());

        string file = Path.GetTempFileName();
        DirectoryInfo folder = Directory.CreateTempSubdirectory("fxpa-guard-");
        try
        {
            Assert.StartsWith(TempFolder.Root + Path.DirectorySeparatorChar, file);
            Assert.StartsWith(TempFolder.Root + Path.DirectorySeparatorChar, folder.FullName);
        }
        finally
        {
            File.Delete(file);
            folder.Delete();
        }
    }

    [Fact]
    public void The_folders_a_fact_made_go_when_it_is_done()
    {
        string first;
        string second;
        using (var made = new FactFolders())
        {
            first = made.Create("fxpa-made-");
            second = made.Create("fxpa-made-");
            File.WriteAllText(Path.Combine(second, "file.txt"), "x");
            Assert.True(Directory.Exists(first));
        }

        Assert.False(Directory.Exists(first));
        Assert.False(Directory.Exists(second));
    }
}
