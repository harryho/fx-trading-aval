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

    private static void Click(Window window, Control control)
    {
        Point at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static int Count(string text, string part) => text.Split(part).Length - 1;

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

            // The bar says first that the program goes on, and says it whole.
            Assert.Equal("FXPA is still running — an error was logged", workspace.FailureText);
            Assert.False(
                workspace.FailureLine.TextLayout.TextLines[0].HasCollapsed,
                "the fault's line is cut in a window " + window.ClientSize.Width + " wide");
            Assert.Equal(
                "FXPA is still running — an error was logged: the indicator's table is empty. The details are in the log: "
                + log.FilePath + "\nClick for the diagnostics.",
                ToolTip.GetTip(workspace.FailureLine));
            string text = LogText(log);
            Assert.Contains(": ERROR, Unexpected error: System.InvalidOperationException: the indicator's table is empty\n    at ", text);
            Assert.Equal(1, Count(text, "the indicator's table is empty"));
            Shot(window, "fault");

            // The window still answers: a click on Zoom In zooms.
            float zoom = workspace.Editor.Session!.View.ViewZoom;
            Click(window, workspace.ZoomInButton);
            Assert.Equal(zoom * 2f, workspace.Editor.Session.View.ViewZoom, 5);
            Assert.Equal("FXPA is still running — an error was logged", workspace.FailureText);

            // A click on the line opens the diagnostics, which carry what
            // the fault said and where the log is, and the line is read.
            Assert.Null(workspace.DiagnosticsBox);
            Click(window, workspace.FailureLine);
            DiagnosticsDialog dialog = workspace.DiagnosticsBox!;
            Assert.True(dialog.IsVisible);
            Assert.Contains("last failure: unexpected error: the indicator's table is empty.", dialog.Lines);
            Assert.Contains("log file: " + log.FilePath, dialog.Lines);
            Shot(dialog, "fault-diagnostics");
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(string.Empty, workspace.FailureText);
            Assert.False(workspace.FailureLine.IsVisible);
            Shot(window, "fault-read");

            // It stays read through the trader's next acts, one of which
            // writes the whole workspace again, and the diagnostics keep it.
            Click(window, workspace.ZoomOutButton);
            Assert.Equal(string.Empty, workspace.FailureText);
            IndicatorPickerDriver.Add(window, workspace, "Rsi");
            Assert.Equal(new[] { "RSI (14)" }, workspace.Editor.IndicatorTitles);
            Assert.Equal(string.Empty, workspace.FailureText);
            Assert.False(workspace.FailureLine.IsVisible);
            dialog = workspace.ShowDiagnostics()!;
            Assert.Contains("last failure: unexpected error: the indicator's table is empty.", dialog.Lines);
            dialog.Close();

            // The next fault is told anew.
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("again"));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, startup.Faults);
            Assert.Equal("FXPA is still running — an error was logged", workspace.FailureText);
        });
    }

    [Fact]
    public void In_the_smallest_window_the_faults_line_is_whole()
    {
        Directory.CreateDirectory(_home);
        File.WriteAllText(
            Path.Combine(_home, "settings.json"),
            "{ \"version\": 1, \"window\": { \"maximised\": false, \"width\": 800, \"height\": 600 } }");
        OnThePlatform((startup, log) =>
        {
            startup.Watch();
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            TraderWindow window = startup.Window!;
            var workspace = (WorkspaceControl)window.Content!;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new Size(800, 600), window.ClientSize);

            Dispatcher.UIThread.Post(() => throw new InvalidOperationException(
                "a fault whose own words are far longer than a status bar of this width could ever hold beside its hint"));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("FXPA is still running — an error was logged", workspace.FailureText);
            Assert.False(workspace.FailureLine.TextLayout.TextLines[0].HasCollapsed, "the fault's line is cut at 800 wide");
            Shot(window, "fault-800");
        });
    }

    [Fact]
    public void A_fault_raised_again_while_the_trader_is_told_is_logged_and_the_window_goes_on()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Watch();
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            TraderWindow window = startup.Window!;
            var workspace = (WorkspaceControl)window.Content!;
            Dispatcher.UIThread.RunJobs();

            // The telling itself faults: the status bar's line throws as it is written.
            int thrown = 0;
            workspace.FailureLine.PropertyChanged += (_, change) =>
            {
                if (change.Property == TextBlock.TextProperty && change.NewValue is string { Length: > 0 })
                {
                    thrown++;
                    throw new InvalidOperationException("the telling failed as well");
                }
            };

            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("the first fault"));
            Exception? escaped = Record.Exception(() => Dispatcher.UIThread.RunJobs());

            Assert.True(escaped is null, "the second fault left the window's thread: " + escaped);
            Assert.Equal(1, thrown);
            Assert.Equal(1, startup.Faults);
            Assert.True(window.IsVisible);
            string text = LogText(log);
            Assert.Contains(": ERROR, Unexpected error: System.InvalidOperationException: the first fault\n", text);
            Assert.Contains(
                ": ERROR, The trader could not be told of an unexpected error: System.InvalidOperationException: the telling failed as well\n",
                text);

            // The window still takes the trader's input.
            float zoom = workspace.Editor.Session!.View.ViewZoom;
            Click(window, workspace.ZoomInButton);
            Assert.Equal(zoom * 2f, workspace.Editor.Session.View.ViewZoom, 5);
        });
    }

    [Fact]
    public void The_telling_writes_the_status_bars_line_and_nothing_else_of_the_workspace()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            TraderWindow window = startup.Window!;
            var workspace = (WorkspaceControl)window.Content!;
            Dispatcher.UIThread.RunJobs();

            // The session changes behind the workspace, as it has when a
            // refresh faulted half way: the button would follow at the
            // next refresh.
            workspace.Editor.Session!.View.CrosshairVisible = true;
            Assert.False(workspace.CrosshairButton.IsChecked);

            startup.Report(new InvalidOperationException("half way through a refresh"));

            Assert.Equal("FXPA is still running — an error was logged", workspace.FailureText);
            Assert.False(workspace.CrosshairButton.IsChecked, "the telling ran the workspace's whole refresh");

            // The trader's next act refreshes as it always did.
            Click(window, workspace.ZoomInButton);
            Assert.True(workspace.CrosshairButton.IsChecked);
        });
    }

    [Fact]
    public void A_fault_already_handled_on_the_windows_thread_is_not_written_again_when_its_job_is_collected()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Watch();
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            const int Storm = Startup.FaultsWritten + 10;
            for (int i = 0; i < Storm; i++)
            {
                int n = i;
                Dispatcher.UIThread.Post(() => throw new ArgumentException("storm " + n + " of the window's"));
            }

            Dispatcher.UIThread.RunJobs();

            // The framework keeps each job's fault on the job's task, and
            // a collected task hands it to the watch for tasks nobody waited for.
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Dispatcher.UIThread.RunJobs();

            string text = LogText(log);
            Assert.Equal(Startup.FaultsWritten, Count(text, ": ERROR, Unexpected error: System.ArgumentException: storm "));
            Assert.Equal(1, Count(text, ": ERROR, More than 50 unexpected errors in this run: the rest are not written."));
            Assert.Equal(Startup.FaultsWritten, Count(text, " of the window's"));
            string[] asTasks = text.Split('\n').Where(line => line.Contains("A task failed and nobody waited for it") && line.Contains("of the window's")).ToArray();
            Assert.True(asTasks.Length == 0, asTasks.Length + " handled faults were written a second time as tasks nobody waited for");
        });
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void LoseATask(string message) => _ = Task.FromException(new InvalidOperationException(message));

    private static void CollectLostTasks()
    {
        for (int i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    [Fact]
    public void A_task_that_failed_and_nobody_waited_for_is_written_once_and_counts_towards_the_fifty()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Watch();
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            var workspace = (WorkspaceControl)startup.Window!.Content!;

            LoseATask("lost while the cap was far");
            CollectLostTasks();
            string text = LogText(log);
            Assert.Equal(
                1,
                Count(text, ": ERROR, A task failed and nobody waited for it: System.InvalidOperationException: lost while the cap was far"));
            Assert.True(startup.Faults >= 1);

            // It is off the window's thread, so the status bar is written on the window's.
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("FXPA is still running — an error was logged", workspace.FailureText);

            // The cap is one cap: with fifty written, a lost task is counted and not written.
            for (int i = startup.Faults; i < Startup.FaultsWritten; i++)
            {
                startup.Report(new InvalidOperationException("again"));
            }

            Assert.Equal(Startup.FaultsWritten, startup.Faults);
            LoseATask("lost past the cap");
            CollectLostTasks();
            text = LogText(log);
            Assert.True(startup.Faults > Startup.FaultsWritten, "a lost task past the cap was not counted");
            Assert.DoesNotContain("lost past the cap", text);
            Assert.Equal(1, Count(text, ": ERROR, More than 50 unexpected errors in this run: the rest are not written."));
        });
    }

    [Fact]
    public void Past_the_fifty_a_fault_is_counted_and_the_trader_is_told_nothing_more()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            TraderWindow window = startup.Window!;
            var workspace = (WorkspaceControl)window.Content!;
            Dispatcher.UIThread.RunJobs();
            for (int i = 0; i < Startup.FaultsWritten; i++)
            {
                startup.Report(new InvalidOperationException("again"));
            }

            // The fiftieth was told; the trader reads it.
            Assert.Equal("FXPA is still running — an error was logged", workspace.FailureText);
            Click(window, workspace.FailureLine);
            workspace.DiagnosticsBox!.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(string.Empty, workspace.FailureText);

            // The fifty-first and those after it: counted, and the bar is left alone.
            for (int i = 0; i < 5; i++)
            {
                startup.Report(new InvalidOperationException("past the cap"));
            }

            Assert.Equal(Startup.FaultsWritten + 5, startup.Faults);
            Assert.Equal(string.Empty, workspace.FailureText);
            DiagnosticsDialog dialog = workspace.ShowDiagnostics()!;
            Assert.Contains("last failure: unexpected error: again.", dialog.Lines);
            dialog.Close();
            Assert.DoesNotContain("past the cap", LogText(log));
        });
    }

    [Fact]
    public void The_same_fault_handed_in_twice_is_one_fault()
    {
        OnThePlatform((startup, log) =>
        {
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            var fault = new InvalidOperationException("once");
            startup.Report(fault);
            startup.Report(fault);
            Assert.Equal(1, startup.Faults);
            Assert.Equal(1, Count(LogText(log), ": ERROR, Unexpected error: System.InvalidOperationException: once"));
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
    public void What_the_closing_window_did_not_save_and_why_is_in_the_log()
    {
        const string Newer = "{ \"version\": 3, \"lots\": \"0.25\", \"gridlines\": \"dotted\" }";
        Directory.CreateDirectory(_home);
        string file = Path.Combine(_home, "settings.json");
        File.WriteAllText(file, Newer);
        OnThePlatform((startup, log) =>
        {
            startup.Begin();
            Dispatcher.UIThread.RunJobs();
            TraderWindow window = startup.Window!;
            Dispatcher.UIThread.RunJobs();
            var workspace = (WorkspaceControl)window.Content!;
            Assert.Contains(
                ": INFO, The settings file was written by a newer FXPA (version 3; this one writes version 2): "
                + "what this one knows was read, and the file is left as it is.\n",
                LogText(log));
            Assert.Equal("0.25", workspace.TicketLots.Text);

            workspace.TicketLots.Text = "lots";
            window.Close();
            Dispatcher.UIThread.RunJobs();

            string text = LogText(log);
            Assert.Contains(
                ": INFO, The ticket's lots \"lots\" were not kept in the settings (the volume is not a number: lots), so 0.25 was.\n",
                text);
            Assert.Contains(
                $": INFO, The settings were not saved: {file} was written by a newer FXPA and is left as it is.\n",
                text);
            Assert.DoesNotContain(": ERROR, ", text);
            Assert.EndsWith(": INFO, The window was closed.\n", text);
        });

        Assert.Equal(Newer, File.ReadAllText(file));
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
