using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Fxpa.Core.Logging;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;

namespace Fxpa.App;

/// <summary>
/// The trader's program from its first window to its last: the loading
/// window, the workspace opened behind it from the settings, the
/// trader's window in its place, and the watch kept for a fault nobody
/// caught. Such a fault is written to the log and told to the trader
/// in the status bar, and the window stays up.
/// </summary>
public sealed class Startup : IDisposable
{
    /// <summary>After so many faults in one run the rest are counted and not written.</summary>
    public const int FaultsWritten = 50;

    /// <summary>What the program ends with when it could not open its workspace: a script that started it can tell.</summary>
    public const int FailedStartExit = 1;

    private readonly SettingsStore _store;
    private readonly RunLog _log;
    private readonly Func<WorkspaceControl> _make;
    private bool _watching;

    public Startup(SettingsStore store, RunLog log, Func<WorkspaceControl>? make = null)
    {
        _store = store;
        _log = log;
        _make = make ?? (() => new WorkspaceControl());
    }

    /// <summary>The loading window, while it is up.</summary>
    public LoadingWindow? Loading { get; private set; }

    /// <summary>The trader's window, once it is up.</summary>
    public TraderWindow? Window { get; private set; }

    /// <summary>What is shown in the trader's window's place when the workspace could not be opened.</summary>
    public StartFailureDialog? FailureBox { get; private set; }

    /// <summary>How many faults nobody caught this run has seen.</summary>
    public int Faults { get; private set; }

    /// <summary>Raised with the trader's window just before it is shown.</summary>
    public event Action<TraderWindow>? Opened;

    /// <summary>
    /// Raised when the failure's window has been closed, with the code
    /// the program is to end with: it has nothing left to show.
    /// </summary>
    public event Action<int>? GaveUp;

    /// <summary>
    /// Shows the loading window, and opens the workspace once that
    /// window has had its turn to be painted.
    /// </summary>
    public void Begin()
    {
        Loading = new LoadingWindow();
        Loading.Show();
        Dispatcher.UIThread.Post(OpenWorkspace, DispatcherPriority.Background);
    }

    private void OpenWorkspace()
    {
        try
        {
            WorkspaceSettings settings = _store.Load();
            foreach (string note in _store.Notes)
            {
                _log.Info(note);
            }

            WorkspaceControl workspace = _make();
            workspace.Log = _log;
            workspace.Open(settings);
            Window = new TraderWindow(workspace, _store, settings);
            workspace.HostFacts.Add(new KeyValuePair<string, string>("log file", _log.Whereabouts));
            Window.Closed += (_, _) =>
            {
                if (Window.SaveFailure is { } failure)
                {
                    _log.Error(failure);
                }

                _log.Info("The window was closed.");
            };
            Opened?.Invoke(Window);
            Window.Show();
        }
        catch (Exception fault)
        {
            // Whatever stopped the workspace, the trader is told and the log has it.
            _log.Error("The workspace could not be opened", fault);
            Window = null;
            FailureBox = new StartFailureDialog(
                "FXPA could not open its workspace: " + fault.Message + "\n\nThe details are in the log: " + _log.Whereabouts);
            FailureBox.Closed += (_, _) => GaveUp?.Invoke(FailedStartExit);
            FailureBox.Show();
        }
        finally
        {
            Loading?.Close();
            Loading = null;
        }
    }

    /// <summary>Starts the watch for faults nobody caught: on the window's thread, on any other, and in a task nobody waited for.</summary>
    public void Watch()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        Dispatcher.UIThread.UnhandledException += OnWindowFault;
        AppDomain.CurrentDomain.UnhandledException += OnFatalFault;
        TaskScheduler.UnobservedTaskException += OnTaskFault;
    }

    private void OnWindowFault(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Report(e.Exception);
        e.Handled = true;
    }

    private void OnTaskFault(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _log.Error("A task failed and nobody waited for it", e.Exception);
        e.SetObserved();
    }

    private void OnFatalFault(object sender, UnhandledExceptionEventArgs e)
    {
        // Off the window's thread nothing can keep the program up: the log is all there is time for.
        _log.Error("FXPA is stopping on a fault off the window's thread: " + e.ExceptionObject);
    }

    /// <summary>Writes a fault nobody caught to the log and tells the trader in the status bar.</summary>
    public void Report(Exception fault)
    {
        Faults++;
        if (Faults <= FaultsWritten)
        {
            _log.Error("Unexpected error", fault);
        }
        else if (Faults == FaultsWritten + 1)
        {
            _log.Error(string.Create(
                CultureInfo.InvariantCulture,
                $"More than {FaultsWritten} unexpected errors in this run: the rest are not written."));
        }

        if (Window?.Content is WorkspaceControl workspace)
        {
            workspace.ShowFault(FaultReport.Kind, FaultReport.Detail(fault, _log));
        }
    }

    public void Dispose()
    {
        if (_watching)
        {
            _watching = false;
            Dispatcher.UIThread.UnhandledException -= OnWindowFault;
            AppDomain.CurrentDomain.UnhandledException -= OnFatalFault;
            TaskScheduler.UnobservedTaskException -= OnTaskFault;
        }
    }
}
