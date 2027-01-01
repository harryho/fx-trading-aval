using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The trader's window closed and opened again: what they chose with
/// the mouse and the keys is there the next time, from the file the
/// window wrote as it closed.
/// </summary>
public class SettingsWorkflowTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "fxpa-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private void Given(WorkspaceSettings settings) => Assert.Null(new SettingsStore(_folder).Save(settings));

    private static readonly WorkspaceSettings Restored = new() { Window = new WindowPlacement(false, 1100, 700, null, null) };

    [Fact]
    public void A_first_run_opens_maximised_on_the_pound_and_writes_its_file_when_it_closes()
    {
        WindowStage.RunTrader("settings-first-run", _folder, stage =>
        {
            Assert.Equal(WindowState.Maximized, stage.Window.WindowState);
            Assert.Equal(Symbol.GBPUSD, stage.Workspace.Editor.Session!.Symbol);
            Assert.Equal(Interval.MIN1, stage.Workspace.Editor.Period);
            Assert.False(File.Exists(Path.Combine(_folder, "settings.json")), "the file was written before the window closed");
        });

        Assert.True(File.Exists(Path.Combine(_folder, "settings.json")));
        var store = new SettingsStore(_folder);
        Assert.Equal(new WorkspaceSettings { Charts = new[] { new ChartSettings(Symbol.GBPUSD, Interval.MIN1) } }, store.Load());
        Assert.Empty(store.Notes);
    }

    [Fact]
    public void What_the_trader_chose_is_there_when_the_window_opens_again()
    {
        Given(Restored);
        WindowStage.RunTrader("settings-chosen", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(WindowState.Normal, stage.Window.WindowState);
            Assert.Equal(1100, stage.Window.Width);
            Assert.Equal(700, stage.Window.Height);

            // By the hour, on the light scheme with the crosshair.
            stage.ChooseFromMenu("Chart", "Period", Intervals.Label(Interval.MIN60));
            stage.ChooseFromMenu("View", "Scheme", "Light");
            stage.ChooseFromMenu("View", "Crosshair");

            // No room right of the newest bar, and a drag free of the bars.
            stage.ChooseFromMenu("Chart", "Chart shift");
            stage.ChooseFromMenu("Chart", "Limit view");

            // Five bars a second, a quarter of a lot, and two more orders in the tabs.
            stage.ChooseFromMenu("Chart", "Replay", SessionReplay.SpeedLabel(5));
            stage.Type(workspace.TicketLots, "0.25");
            Point handle = stage.Centre(workspace.TabsHandle);
            stage.Drag(handle, new Point(handle.X, handle.Y - (2 * ReadingPanel.RowStep)));
            Assert.Equal(5, workspace.OrderRowsShown);

            // The side column ninety wider, and its properties shut.
            Point side = stage.Centre(workspace.SideHandle);
            stage.Drag(side, new Point(side.X + 90, side.Y));
            stage.Click(workspace.Sections[2].Heading);
            stage.Shot("chosen");
        });

        WorkspaceSettings written = new SettingsStore(_folder).Load();

        // The window was centred, and where that put it is its place now.
        Assert.NotNull(written.Window.X);
        Assert.NotNull(written.Window.Y);
        Assert.Equal(
            new WorkspaceSettings
            {
                Window = Restored.Window with { X = written.Window.X, Y = written.Window.Y },
                Symbol = Symbol.GBPUSD,
                Period = Interval.MIN60,
                Scheme = AppearanceScheme.Light,
                Crosshair = true,
                ChartShift = false,
                LimitView = false,
                OrderRows = 5,
                SideWidth = 340,
                Shut = new[] { "Properties" },
                ReplaySpeed = 5,
                Lots = "0.25",
                Charts = new[] { new ChartSettings(Symbol.GBPUSD, Interval.MIN60) },
            },
            written);

        WindowStage.RunTrader("settings-opened-again", _folder, stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            AnalysisSession session = workspace.Editor.Session!;

            Assert.Equal(Symbol.GBPUSD, session.Symbol);
            Assert.Equal(Interval.MIN60, session.Period);
            Assert.Equal(Interval.MIN60, workspace.PeriodChooser.SelectedItem);
            Assert.Equal(67, session.Bars.Count);
            Assert.Equal(AppearanceScheme.Light, session.View.Scheme);
            Assert.True(session.View.CrosshairVisible);
            Assert.False(workspace.Editor.ChartShift);
            Assert.False(workspace.Editor.LimitView);
            Assert.Equal(5, session.Replay.Speed);
            Assert.Equal(5, workspace.ReplaySpeedChooser.SelectedItem);
            Assert.Equal("0.25", workspace.TicketLots.Text);
            Assert.Equal(5, workspace.OrderRowsShown);
            Assert.Equal(340, workspace.SideWidthShown);
            Assert.Equal(345, stage.Left(stage.Chart));
            Assert.Equal(new[] { true, true, false }, workspace.Sections.Select(section => section.IsOpen));
            Assert.Equal(1100, stage.Window.Width);
            Assert.Equal(700, stage.Window.Height);
            Assert.Equal(new PixelPoint(written.Window.X!.Value, written.Window.Y!.Value), stage.Window.Position);

            // The window shows them: a light plot whose newest bar is at
            // its edge, and the menus ticked as the trader left them.
            Assert.True(ColourCode.IsLight(session.View.Appearance.Palette.BackgroundFill));
            Rect plot = stage.Plot;
            Assert.True(
                stage.Pixels(new Rect(plot.X + 10, plot.Y + 10, 40, 40), session.View.Appearance.Palette.BackgroundFill) > 1000,
                "the plot is not painted in the light scheme's colour");
            Assert.Equal(0f, session.View.EndRoom);
            Assert.True(stage.ChooseFromMenu("View", "Scheme").Items.OfType<MenuItem>().Single(item => item.IsChecked).Header is "Light");
            stage.Key(PhysicalKey.Escape);
            stage.Key(PhysicalKey.Escape);
            stage.Shot("as-left");
        });
    }

    [Fact]
    public void The_scheme_the_crosshair_and_the_speed_go_with_the_trader_to_another_symbol()
    {
        Given(Restored);
        WindowStage.RunTrader("settings-carried", _folder, stage =>
        {
            stage.ChooseFromMenu("View", "Scheme", "Trade white");
            stage.ChooseFromMenu("View", "Crosshair");
            stage.ChooseFromMenu("Chart", "Replay", SessionReplay.SpeedLabel(10));

            stage.ChooseSymbol(Symbol.EURUSD);
            AnalysisSession euro = stage.Workspace.Editor.Session!;
            Assert.Equal(Symbol.EURUSD, euro.Symbol);
            Assert.Equal(AppearanceScheme.TradeWhite, euro.View.Scheme);
            Assert.True(euro.View.CrosshairVisible);
            Assert.Equal(10, euro.Replay.Speed);
            stage.Shot("the-euro");
        });

        // The symbol is remembered as the rest is, with what its chart
        // had to say: the bundle holds no history for the euro.
        WindowStage.RunTrader("settings-carried-again", _folder, stage =>
        {
            AnalysisSession euro = stage.Workspace.Editor.Session!;
            Assert.Equal(Symbol.EURUSD, euro.Symbol);
            Assert.Equal(Symbol.EURUSD, stage.Workspace.SessionChooser.SelectedItem);
            Assert.Equal(AppearanceScheme.TradeWhite, euro.View.Scheme);
            Assert.Empty(euro.Bars);
            Assert.StartsWith("Failed data load: the history file for EURUSD is missing", stage.Workspace.FailureText);
        });
    }

    [Fact]
    public void A_spoiled_file_opens_a_first_run_and_the_diagnostics_say_which_value_was_not_read()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(
            Path.Combine(_folder, "settings.json"),
            """{ "window": { "maximised": false, "width": 1100, "height": 700 }, "scheme": "Purple", "period": "MIN15" }""");

        WindowStage.RunTrader("settings-spoiled", _folder, stage =>
        {
            AnalysisSession session = stage.Workspace.Editor.Session!;
            Assert.Equal(AppearanceScheme.DarkNatural, session.View.Scheme);
            Assert.Equal(Interval.MIN15, session.Period);

            stage.ChooseFromMenu("View", "Diagnostics…");
            DiagnosticsDialog dialog = stage.Workspace.DiagnosticsBox!;
            Assert.Contains("settings file: " + Path.Combine(_folder, "settings.json"), dialog.Lines);
            Assert.Contains("settings: The settings file's \"scheme\" could not be read, so DarkNatural was taken.", dialog.Lines);
            dialog.Close();
        });
    }

    [Fact]
    public void A_window_closed_maximised_keeps_the_size_it_goes_back_to()
    {
        Given(Restored);
        WindowStage.RunTrader("settings-maximised", _folder, stage =>
        {
            stage.Window.WindowState = WindowState.Maximized;
            stage.Settle();
        });

        WindowPlacement written = new SettingsStore(_folder).Load().Window;
        Assert.True(written.Maximised);
        Assert.Equal(1100, written.Width);
        Assert.Equal(700, written.Height);
    }

    /// <summary>
    /// Hands the window one of its backend's reports, as the backend
    /// itself does: the headless window has no trader to maximise it,
    /// and no order of its own to report in.
    /// </summary>
    private static void Report(Window window, string what, params object[] with)
    {
        object backend = window.PlatformImpl!;
        var report = (Delegate)backend.GetType()
            .GetProperty(what, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(backend)!;
        report.DynamicInvoke(with);
    }

    private static readonly WorkspaceSettings Placed = new() { Window = new WindowPlacement(false, 1100, 700, 40, 60) };

    [Fact]
    public void A_maximise_reported_in_the_windows_backends_order_keeps_the_size_and_the_place_to_go_back_to()
    {
        Given(Placed);
        WindowStage.RunTrader("settings-maximise-order", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;
            Assert.Equal(Placed.Window, window.Placement);

            // Windows reports the screen's corner and size first, and the new state last.
            Report(window, "PositionChanged", new PixelPoint(-8, -8));
            Report(window, "Resized", new Size(1920, 1017), WindowResizeReason.User);
            Report(window, "WindowStateChanged", WindowState.Maximized);
            stage.Settle();

            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.Equal(new WindowPlacement(true, 1100, 700, 40, 60), window.Placement);
        });

        Assert.Equal(new WindowPlacement(true, 1100, 700, 40, 60), new SettingsStore(_folder).Load().Window);
    }

    [Fact]
    public void A_window_closed_in_the_turn_it_was_maximised_in_keeps_the_size_and_the_place_to_go_back_to()
    {
        Given(Placed);
        WindowStage.RunTrader("settings-maximise-close", _folder, stage =>
        {
            Report(stage.Window, "PositionChanged", new PixelPoint(-8, -8));
            Report(stage.Window, "Resized", new Size(1920, 1017), WindowResizeReason.User);
            Report(stage.Window, "WindowStateChanged", WindowState.Maximized);
        });

        Assert.Equal(new WindowPlacement(true, 1100, 700, 40, 60), new SettingsStore(_folder).Load().Window);
    }

    [Fact]
    public void A_minimise_and_back_never_writes_the_place_a_minimised_window_is_given()
    {
        Given(Placed);
        WindowStage.RunTrader("settings-minimise-order", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;

            // Windows moves a minimised window far off every screen, and says so before the state.
            Report(window, "PositionChanged", new PixelPoint(-32000, -32000));
            Report(window, "WindowStateChanged", WindowState.Minimized);
            stage.Settle();
            Assert.Equal(new WindowPlacement(false, 1100, 700, 40, 60), window.Placement);

            Report(window, "PositionChanged", new PixelPoint(40, 60));
            Report(window, "Resized", new Size(1100, 700), WindowResizeReason.User);
            Report(window, "WindowStateChanged", WindowState.Normal);
            stage.Settle();
            Assert.Equal(new WindowPlacement(false, 1100, 700, 40, 60), window.Placement);
        });

        Assert.Equal(Placed.Window, new SettingsStore(_folder).Load().Window);
    }

    [Fact]
    public void A_window_closed_while_minimised_keeps_the_place_it_goes_back_to()
    {
        Given(Placed);
        WindowStage.RunTrader("settings-minimised-close", _folder, stage =>
        {
            Report(stage.Window, "PositionChanged", new PixelPoint(-32000, -32000));
            Report(stage.Window, "WindowStateChanged", WindowState.Minimized);
            stage.Settle();
        });

        WindowPlacement written = new SettingsStore(_folder).Load().Window;
        Assert.Equal(Placed.Window, written);
        Assert.Equal(written, written.OnScreens(new[] { new ScreenArea(0, 0, 1920, 1040) }));
    }

    [Fact]
    public void A_window_moved_and_sized_while_restored_keeps_the_new_size_and_place()
    {
        Given(Placed);
        WindowStage.RunTrader("settings-moved", _folder, stage =>
        {
            var window = (TraderWindow)stage.Window;
            Report(window, "PositionChanged", new PixelPoint(300, 200));
            Report(window, "Resized", new Size(1200, 720), WindowResizeReason.User);
            stage.Settle();
            Assert.Equal(new WindowPlacement(false, 1200, 720, 300, 200), window.Placement);

            // Then maximised and restored: the last restored size and place, not the screen's.
            Report(window, "PositionChanged", new PixelPoint(-8, -8));
            Report(window, "Resized", new Size(1920, 1017), WindowResizeReason.User);
            Report(window, "WindowStateChanged", WindowState.Maximized);
            stage.Settle();
            Report(window, "PositionChanged", new PixelPoint(300, 200));
            Report(window, "Resized", new Size(1200, 720), WindowResizeReason.User);
            Report(window, "WindowStateChanged", WindowState.Normal);
            stage.Settle();
            Assert.Equal(new WindowPlacement(false, 1200, 720, 300, 200), window.Placement);

            // Moved again and closed before the move has had its turn: it is the window's own all the same.
            Report(window, "PositionChanged", new PixelPoint(320, 210));
        });

        Assert.Equal(new WindowPlacement(false, 1200, 720, 320, 210), new SettingsStore(_folder).Load().Window);
    }

    [Fact]
    public void Lots_left_in_the_ticket_that_no_order_could_be_placed_with_are_not_written_and_the_window_says_why()
    {
        Given(Restored with { Lots = "0.25" });
        TraderWindow? closed = null;
        WindowStage.RunTrader("settings-lots-refused", _folder, stage =>
        {
            closed = (TraderWindow)stage.Window;
            Assert.Equal("0.25", stage.Workspace.TicketLots.Text);
            stage.Type(stage.Workspace.TicketLots, "abc");
            Assert.Equal("abc", stage.Workspace.TicketLots.Text);
            Assert.Equal("0.25", closed.Remembered.Lots);
        });

        Assert.Equal("0.25", new SettingsStore(_folder).Load().Lots);
        Assert.Null(closed!.SaveFailure);
        Assert.Equal(
            new[] { "The ticket's lots \"abc\" were not kept in the settings (the volume is not a number: abc), so 0.25 was." },
            closed.SaveNotes);

        // Lots an order could be placed with are written, as typed, and nothing is said.
        WindowStage.RunTrader("settings-lots-kept", _folder, stage =>
        {
            closed = (TraderWindow)stage.Window;
            stage.Type(stage.Workspace.TicketLots, "1.5");
        });

        Assert.Equal("1.5", new SettingsStore(_folder).Load().Lots);
        Assert.Empty(closed.SaveNotes);

        // Out of the book's range: refused the same way.
        WindowStage.RunTrader("settings-lots-range", _folder, stage =>
        {
            closed = (TraderWindow)stage.Window;
            stage.Type(stage.Workspace.TicketLots, "-5");
        });

        Assert.Equal("1.5", new SettingsStore(_folder).Load().Lots);
        Assert.Equal(
            new[] { "The ticket's lots \"-5\" were not kept in the settings (the volume must be between 0.01 and 100 lots, in steps of 0.01), so 1.5 was." },
            closed.SaveNotes);
    }

    [Fact]
    public void A_settings_file_of_a_newer_version_opens_the_workspace_is_said_in_the_diagnostics_and_is_left_as_it_is()
    {
        const string Newer = "{ \"version\": 3, \"window\": { \"maximised\": false, \"width\": 1100, \"height\": 700 }, "
                             + "\"period\": \"MIN60\", \"layouts\": [ { \"name\": \"scalp\" } ] }";
        Directory.CreateDirectory(_folder);
        string file = Path.Combine(_folder, "settings.json");
        File.WriteAllText(file, Newer);
        TraderWindow? closed = null;
        WindowStage.RunTrader("settings-newer", _folder, stage =>
        {
            closed = (TraderWindow)stage.Window;

            // What this version knows of the file is in force.
            Assert.Equal(Interval.MIN60, stage.Workspace.Editor.Period);
            Assert.Equal(1100, stage.Window.Width);

            stage.ChooseFromMenu("View", "Diagnostics…");
            DiagnosticsDialog dialog = stage.Workspace.DiagnosticsBox!;
            Assert.Contains(
                "settings: The settings file was written by a newer FXPA (version 3; this one writes version 2): what this one knows was read, and the file is left as it is.",
                dialog.Lines);
            stage.Shot("diagnostics");
            dialog.Close();

            // The trader changes a choice; it lasts the run and is not written.
            stage.ChooseFromMenu("View", "Scheme", "Light");
        });

        Assert.Equal(Newer, File.ReadAllText(file));
        Assert.Null(closed!.SaveFailure);
        Assert.Equal(new[] { $"The settings were not saved: {file} was written by a newer FXPA and is left as it is." }, closed.SaveNotes);
    }
}
