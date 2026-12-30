using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Settings;
using Xunit;

namespace fxpa.tests;

public class SettingsFileTests
{
    private static readonly WorkspaceSettings Changed = new()
    {
        Window = new WindowPlacement(false, 1100, 700, 40, 60),
        Symbol = Symbol.EURUSD,
        Period = Interval.MIN60,
        Scheme = AppearanceScheme.Light,
        Crosshair = true,
        ChartShift = false,
        LimitView = false,
        OrderRows = 6,
        SideWidth = 340,
        Shut = new[] { "Watchlist", "Properties" },
        ReplaySpeed = 10,
        Lots = "0.25",
    };

    [Fact]
    public void A_first_run_is_maximised_on_the_pound_by_the_minute_with_the_shift_and_the_limit_on()
    {
        var first = new WorkspaceSettings();
        Assert.Equal(new WindowPlacement(true, 1024, 640, null, null), first.Window);
        Assert.Equal(Symbol.GBPUSD, first.Symbol);
        Assert.Equal(Interval.MIN1, first.Period);
        Assert.Equal(AppearanceScheme.DarkNatural, first.Scheme);
        Assert.False(first.Crosshair);
        Assert.True(first.ChartShift);
        Assert.True(first.LimitView);
        Assert.Equal(3, first.OrderRows);
        Assert.Equal(250, first.SideWidth);
        Assert.Empty(first.Shut);
        Assert.Equal(1, first.ReplaySpeed);
        Assert.Equal("0.10", first.Lots);
    }

    [Fact]
    public void What_is_written_is_read_back_the_same()
    {
        string text = SettingsFile.Write(Changed);
        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Equal(Changed, read);

        WorkspaceSettings first = SettingsFile.Read(SettingsFile.Write(new WorkspaceSettings()), out notes);
        Assert.Empty(notes);
        Assert.Equal(new WorkspaceSettings(), first);
    }

    [Fact]
    public void The_file_is_one_object_a_person_can_read_with_a_name_for_each_value()
    {
        Assert.Equal(
            """
            {
              "version": 1,
              "window": {
                "maximised": false,
                "width": 1100,
                "height": 700,
                "x": 40,
                "y": 60
              },
              "symbol": "EURUSD",
              "period": "MIN60",
              "scheme": "Light",
              "crosshair": true,
              "chartShift": false,
              "limitView": false,
              "orderRows": 6,
              "sideWidth": 340,
              "shut": [
                "Watchlist",
                "Properties"
              ],
              "replaySpeed": 10,
              "lots": "0.25"
            }

            """.ReplaceLineEndings("\n"),
            SettingsFile.Write(Changed).ReplaceLineEndings("\n"));

        // A window never moved has no place to write.
        Assert.DoesNotContain("\"x\"", SettingsFile.Write(new WorkspaceSettings()));
    }

    [Fact]
    public void A_value_that_is_missing_takes_its_first_run_value_and_is_no_fault()
    {
        WorkspaceSettings read = SettingsFile.Read("""{ "scheme": "Light" }""", out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Equal(new WorkspaceSettings { Scheme = AppearanceScheme.Light }, read);

        // A name this version does not know is passed over.
        read = SettingsFile.Read("""{ "version": 7, "sound": true, "period": "DAY1" }""", out notes);
        Assert.Empty(notes);
        Assert.Equal(new WorkspaceSettings { Period = Interval.DAY1 }, read);
    }

    [Theory]
    [InlineData("\"symbol\": \"XXXYYY\"", "symbol", "GBPUSD")]
    [InlineData("\"symbol\": 3", "symbol", "GBPUSD")]
    [InlineData("\"period\": \"MIN7\"", "period", "MIN1")]
    [InlineData("\"scheme\": \"Custom\"", "scheme", "DarkNatural")]
    [InlineData("\"scheme\": \"light\"", "scheme", "DarkNatural")]
    [InlineData("\"crosshair\": \"yes\"", "crosshair", "off")]
    [InlineData("\"chartShift\": 0", "chartShift", "on")]
    [InlineData("\"limitView\": null", "limitView", "on")]
    [InlineData("\"orderRows\": 2", "orderRows", "3")]
    [InlineData("\"orderRows\": 201", "orderRows", "3")]
    [InlineData("\"orderRows\": 4.5", "orderRows", "3")]
    [InlineData("\"sideWidth\": 249", "sideWidth", "250")]
    [InlineData("\"sideWidth\": \"wide\"", "sideWidth", "250")]
    [InlineData("\"shut\": \"Watchlist\"", "shut", "every section open")]
    [InlineData("\"shut\": [\"Watchlist\", \"Orders\"]", "shut", "every section open")]
    [InlineData("\"shut\": [\"Watchlist\", \"Watchlist\"]", "shut", "every section open")]
    [InlineData("\"shut\": [1]", "shut", "every section open")]
    [InlineData("\"replaySpeed\": 3", "replaySpeed", "1 bar/s")]
    [InlineData("\"lots\": 0.1", "lots", "0.10")]
    [InlineData("\"lots\": \"\"", "lots", "0.10")]
    [InlineData("\"window\": 5", "window", "the first run's")]
    [InlineData("\"window\": { \"width\": 20 }", "window.width", "1024")]
    [InlineData("\"window\": { \"height\": \"tall\" }", "window.height", "640")]
    [InlineData("\"window\": { \"maximised\": 1 }", "window.maximised", "on")]
    [InlineData("\"window\": { \"x\": 1.5, \"y\": 2 }", "window.x and window.y", "the middle of the screen")]
    public void A_value_that_cannot_be_read_takes_its_first_run_value_and_the_rest_are_kept(string entry, string name, string instead)
    {
        string text = "{ \"lots\": \"0.30\", " + entry + ", \"period\": \"MIN5\" }";
        if (name is "lots" or "period")
        {
            text = "{ " + entry + ", \"orderRows\": 5 }";
        }

        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);

        Assert.Equal(new[] { $"The settings file's \"{name}\" could not be read, so {instead} was taken." }, notes);
        if (name is "lots" or "period")
        {
            Assert.Equal(new WorkspaceSettings { OrderRows = 5 }, read);
        }
        else
        {
            Assert.Equal(new WorkspaceSettings { Lots = "0.30", Period = Interval.MIN5 }, read);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"scheme\": ")]
    public void A_text_that_is_no_settings_file_opens_a_first_run_and_says_so(string text)
    {
        WorkspaceSettings read = SettingsFile.Read(text, out IReadOnlyList<string> notes);
        Assert.Equal(new WorkspaceSettings(), read);
        Assert.Equal(new[] { "The settings file could not be read, so the workspace opened as on a first run." }, notes);
    }

    [Fact]
    public void A_place_is_written_and_read_only_whole()
    {
        WorkspaceSettings read = SettingsFile.Read("""{ "window": { "x": 40 } }""", out IReadOnlyList<string> notes);
        Assert.Empty(notes);
        Assert.Null(read.Window.X);
        Assert.Null(read.Window.Y);
    }

    [Fact]
    public void A_window_is_put_back_only_where_its_title_bar_can_be_reached()
    {
        var one = new[] { new ScreenArea(0, 0, 1920, 1040) };
        var saved = new WindowPlacement(false, 1100, 700, 300, 200);

        // On the screen: as it was.
        Assert.Equal(saved, saved.OnScreens(one));

        // The middle of its top edge off the screen: centred, at its size.
        Assert.Equal(saved with { X = null, Y = null }, (saved with { X = 1500 }).OnScreens(one));
        Assert.Equal(saved with { X = null, Y = null }, (saved with { Y = -30 }).OnScreens(one));
        Assert.Equal(saved with { X = null, Y = null }, (saved with { X = 2400, Y = 100 }).OnScreens(one));

        // On a second screen that is still there: as it was.
        var two = new[] { new ScreenArea(0, 0, 1920, 1040), new ScreenArea(1920, 0, 1280, 984) };
        Assert.Equal(saved with { X = 2000, Y = 100 }, (saved with { X = 2000, Y = 100 }).OnScreens(two));

        // Larger than the screen it stands on: the screen's size.
        Assert.Equal(
            new WindowPlacement(false, 1280, 984, 1920, 0),
            new WindowPlacement(false, 1400, 2000, 1920, 0).OnScreens(two));

        // A screen that gives two pixels to a unit holds half as many units.
        var dense = new[] { new ScreenArea(0, 0, 2880, 1800, 2.0) };
        Assert.Equal(
            new WindowPlacement(false, 1440, 900, 100, 100),
            new WindowPlacement(false, 2000, 1200, 100, 100).OnScreens(dense));

        // Never smaller than the window can be, and a state is kept as it is.
        Assert.Equal(
            new WindowPlacement(true, 800, 600, null, null),
            new WindowPlacement(true, 640, 480, null, null).OnScreens(new[] { new ScreenArea(0, 0, 640, 480) }));
        Assert.Equal(
            new WindowPlacement(false, 800, 600, null, null),
            new WindowPlacement(false, 10, 10, null, null).OnScreens(Array.Empty<ScreenArea>()));
    }

    [Fact]
    public void One_folder_named_by_the_environment_holds_everything_and_the_platforms_folders_do_otherwise()
    {
        Assert.Equal("/somewhere/fxpa", AppFolders.Settings("/somewhere/fxpa"));
        Assert.Equal(Path.Combine("/somewhere/fxpa", "logs"), AppFolders.Logs("/somewhere/fxpa"));

        string settings = AppFolders.Settings(null);
        string logs = AppFolders.Logs("  ");
        Assert.Equal("FXPA", Path.GetFileName(settings));
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Path.GetDirectoryName(settings));
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FXPA", "logs"), logs);
    }

    [Fact]
    public void A_folder_with_no_file_is_a_first_run_and_a_save_is_loaded_again()
    {
        string folder = Path.Combine(Path.GetTempPath(), "fxpa-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(folder, "deeper"));
            Assert.Equal(new WorkspaceSettings(), store.Load());
            Assert.Empty(store.Notes);
            Assert.False(Directory.Exists(folder), "a load made the folder");

            Assert.Null(store.Save(Changed));
            Assert.Equal(new[] { "settings.json" }, Directory.GetFiles(store.Folder).Select(Path.GetFileName));
            Assert.Equal(Changed, new SettingsStore(store.Folder).Load());

            // A second save takes the first one's place.
            Assert.Null(store.Save(Changed with { Lots = "1.00" }));
            Assert.Equal(new[] { "settings.json" }, Directory.GetFiles(store.Folder).Select(Path.GetFileName));
            Assert.Equal("1.00", store.Load().Lots);

            // A file spoiled since: a first run, and the store says why.
            File.WriteAllText(store.FilePath, "{ \"orderRows\": \"many\" }");
            Assert.Equal(new WorkspaceSettings(), store.Load());
            Assert.Equal(new[] { "The settings file's \"orderRows\" could not be read, so 3 was taken." }, store.Notes);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void A_save_is_written_beside_the_file_first_so_one_that_fails_leaves_the_old_file_whole()
    {
        string folder = Path.Combine(Path.GetTempPath(), "fxpa-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(folder);
            Assert.Null(store.Save(Changed));
            string before = File.ReadAllText(store.FilePath);

            // A folder stands where the save writes first, so nothing
            // can be written there. The file itself is never opened.
            Directory.CreateDirectory(store.FilePath + ".new");
            string? failure = store.Save(Changed with { Lots = "1.00" });
            Assert.StartsWith("The settings could not be saved to " + store.FilePath + ": ", failure);
            Assert.Equal(before, File.ReadAllText(store.FilePath));

            // With the way clear the new text takes the old one's
            // place, and nothing is left beside it.
            Directory.Delete(store.FilePath + ".new");
            Assert.Null(store.Save(Changed with { Lots = "1.00" }));
            Assert.Equal("1.00", store.Load().Lots);
            Assert.Equal(new[] { "settings.json" }, Directory.GetFileSystemEntries(store.Folder).Select(Path.GetFileName));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void A_save_that_cannot_be_written_says_so_and_throws_nothing()
    {
        string file = Path.Combine(Path.GetTempPath(), "fxpa-settings-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(file, "in the way");
        try
        {
            var store = new SettingsStore(Path.Combine(file, "under-a-file"));
            string? failure = store.Save(Changed);
            Assert.NotNull(failure);
            Assert.StartsWith("The settings could not be saved to " + store.FilePath + ": ", failure);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
