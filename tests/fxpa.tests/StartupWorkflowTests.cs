using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Logging;
using Fxpa.Core.Settings;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The program's start and its faults as the trader meets them: the
/// loading window, the trader's window in its place, the log of the
/// run, and a fault nobody caught told in the status bar while the
/// window stays up.
/// </summary>
public class StartupWorkflowTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "fxpa-home-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    private string LogText(RunLog log)
    {
        using var stream = new FileStream(log.FilePath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    private void OnThePlatform(Action<Startup, RunLog> work, Func<WorkspaceControl>? make = null)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            using RunLog log = RunLog.Open(AppFolders.Logs(_home), () => DateTime.Now);
            using var startup = new Startup(
                new SettingsStore(AppFolders.Settings(_home)),
                log,
                make ?? (() => new WorkspaceControl { ReplayPulsePeriod = TimeSpan.FromDays(1) }));
            try
            {
                work(startup, log);
            }
            finally
            {
                startup.Window?.Close();
                startup.FailureBox?.Close();
                startup.Loading?.Close();
            }
        });
    }

    private static void Shot(Window window, string name)
    {
        string? folder = Environment.GetEnvironmentVariable("FXPA_WORKFLOW_SHOTS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        window.CaptureRenderedFrame()?.Save(Path.Combine(folder, "startup-" + name + ".png"));
    }

    [Fact]
    public void The_loading_window_is_up_until_the_traders_window_is_and_the_log_says_what_was_opened()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Begin();

            // Before the workspace is opened: the source's small window, and no other.
            LoadingWindow loading = startup.Loading!;
            Assert.True(loading.IsVisible);
            Assert.Equal("Loading…", loading.Shown);
            Assert.Equal("Loading…", loading.Title);
            Assert.Equal(329, loading.Width);
            Assert.False(loading.CanResize);
            Assert.Null(startup.Window);

            // The window has its turn to be painted before the workspace is opened behind it.
            TraderWindow? announced = null;
            startup.Opened += window =>
            {
                announced = window;
                Assert.True(loading.IsVisible, "the loading window was closed before the trader's window was ready");
                Shot(loading, "loading");
            };
            Dispatcher.UIThread.RunJobs();

            // The trader's window in its place.
            Assert.Null(startup.Loading);
            Assert.False(loading.IsVisible);
            TraderWindow window = startup.Window!;
            Assert.Same(window, announced);
            Assert.True(window.IsVisible);
            Assert.Null(startup.FailureBox);
            var workspace = (WorkspaceControl)window.Content!;
            Assert.Equal(3300, workspace.Editor.Session!.Bars.Count);
            Dispatcher.UIThread.RunJobs();
            Shot(window, "opened");

            Assert.Contains(": INFO, Opened GBPUSD with 3,300 bars, the last at 2010-12-31 20:59.\n", LogText(log));

            // The diagnostics say where the settings and the log are.
            DiagnosticsDialog dialog = workspace.ShowDiagnostics()!;
            Assert.Contains("settings file: " + Path.Combine(_home, "settings.json"), dialog.Lines);
            Assert.Contains("log file: " + log.FilePath, dialog.Lines);
            dialog.Close();

            // A history that is not there is an error in the log, with the file that was looked for.
            workspace.Open(Symbol.USDJPY);
            Assert.Contains(": ERROR, Failed data load for USDJPY: the history file for USDJPY is missing: ", LogText(log));

            window.Close();
            Assert.EndsWith(": INFO, The window was closed.\n", LogText(log));
            Assert.True(File.Exists(Path.Combine(_home, "settings.json")));
            Assert.Equal(Path.Combine(_home, "logs"), Path.GetDirectoryName(log.FilePath));
        });
    }

    [Fact]
    public void A_fault_nobody_caught_is_logged_and_told_in_the_status_bar_and_the_window_goes_on()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Watch();
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            TraderWindow window = startup.Window!;
            var workspace = (WorkspaceControl)window.Content!;
            Assert.Equal(string.Empty, workspace.FailureText);

            // A handler of the window throws.
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("the indicator's table is empty"));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, startup.Faults);
            Assert.True(window.IsVisible);
            Assert.Equal(
                "Unexpected error: the indicator's table is empty. FXPA is still running. The details are in the log: " + log.FilePath,
                workspace.FailureText);
            string text = LogText(log);
            Assert.Contains(": ERROR, Unexpected error: System.InvalidOperationException: the indicator's table is empty\n    at ", text);
            Shot(window, "fault");

            // The window still answers: a click on Zoom In zooms.
            float zoom = workspace.Editor.Session!.View.ViewZoom;
            Point at = workspace.ZoomInButton.TranslatePoint(new Point(8, 8), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(zoom * 2f, workspace.Editor.Session.View.ViewZoom, 5);

            // The diagnostics carry it as the last failure.
            DiagnosticsDialog dialog = workspace.ShowDiagnostics()!;
            Assert.Contains("last failure: unexpected error: the indicator's table is empty.", dialog.Lines);
            dialog.Close();
        });
    }

    [Fact]
    public void A_storm_of_faults_is_written_fifty_times_and_then_counted()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            for (int i = 0; i < Startup.FaultsWritten + 20; i++)
            {
                startup.Report(new InvalidOperationException("again"));
            }

            Assert.Equal(Startup.FaultsWritten + 20, startup.Faults);
            string text = LogText(log);
            Assert.Equal(Startup.FaultsWritten, text.Split(": ERROR, Unexpected error: System.InvalidOperationException: again").Length - 1);
            Assert.Equal(1, text.Split(": ERROR, More than 50 unexpected errors in this run: the rest are not written.").Length - 1);
        });
    }

    [Fact]
    public void A_workspace_that_cannot_be_opened_is_told_in_a_window_of_its_own_and_in_the_log_and_the_program_ends_failed()
    {
        int? endedWith = null;
        OnThePlatform(
            (startup, log) =>
            {
                startup.GaveUp += code => endedWith = code;
                startup.Begin();
                Assert.NotNull(startup.Loading);
                Dispatcher.UIThread.RunJobs();

                Assert.Null(startup.Loading);
                Assert.Null(startup.Window);
                StartFailureDialog box = startup.FailureBox!;
                Assert.True(box.IsVisible);
                Assert.Equal("FXPA could not start", box.Title);
                Assert.Equal(
                    "FXPA could not open its workspace: the bundle is not beside the program\n\nThe details are in the log: " + log.FilePath,
                    box.Sentence);
                Assert.Contains(
                    ": ERROR, The workspace could not be opened: System.IO.DirectoryNotFoundException: the bundle is not beside the program\n",
                    LogText(log));
                Shot(box, "could-not-start");

                Assert.Null(endedWith);
                Point at = box.CloseButton.TranslatePoint(new Point(8, 8), box)!.Value;
                box.MouseMove(at);
                box.MouseDown(at, MouseButton.Left);
                box.MouseUp(at, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.False(box.IsVisible);
                Assert.Equal(1, endedWith);
            },
            () => throw new DirectoryNotFoundException("the bundle is not beside the program"));
    }

    [Fact]
    public void The_window_that_starts_has_the_choices_its_settings_file_holds()
    {
        Directory.CreateDirectory(_home);
        File.WriteAllText(
            Path.Combine(_home, "settings.json"),
            "{ \"version\": 1, \"window\": { \"maximised\": false, \"width\": 1100, \"height\": 700 }, "
            + "\"period\": \"MIN60\", \"scheme\": \"Light\", \"crosshair\": true, \"orderRows\": 5, \"lots\": \"0.25\" }");
        OnThePlatform((startup, log) =>
        {
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            TraderWindow window = startup.Window!;
            Dispatcher.UIThread.RunJobs();
            var workspace = (WorkspaceControl)window.Content!;
            Fxpa.Core.Session.AnalysisSession session = workspace.Editor.Session!;

            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.Equal(new Size(1100, 700), window.ClientSize);
            Assert.Equal(Interval.MIN60, session.Period);
            Assert.Equal(Fxpa.Core.Charting.AppearanceScheme.Light, session.View.Scheme);
            Assert.True(session.View.CrosshairVisible);
            Assert.Equal(5, workspace.OrderRowsShown);
            Assert.Equal("0.25", workspace.TicketLots.Text);
            Assert.Equal(67, session.Bars.Count);
        });
    }

    [Fact]
    public void A_settings_file_that_could_not_be_read_is_in_the_log()
    {
        Directory.CreateDirectory(_home);
        File.WriteAllText(Path.Combine(_home, "settings.json"), "{ \"scheme\": \"Purple\", \"window\": { \"maximised\": false } }");
        OnThePlatform((startup, log) =>
        {
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(": INFO, The settings file's \"scheme\" could not be read, so DarkNatural was taken.\n", LogText(log));
        });
    }
}
