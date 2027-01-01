using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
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
/// caught. Such a fault is written to the log once and told to the
/// trader in the status bar, and the window stays up - also where the
/// telling faults in its turn.
/// </summary>
public sealed class Startup : IDisposable
{
    /// <summary>After so many faults in one run the rest are counted, and neither written nor told.</summary>
    public const int FaultsWritten = 50;

    /// <summary>What the program ends with when it could not open its workspace: a script that started it can tell.</summary>
    public const int FailedStartExit = 1;

    private readonly SettingsStore _store;
    private readonly RunLog _log;
    private readonly Func<WorkspaceControl> _make;

    // The framework keeps a handled fault of a posted job on the job's task,
    // and the task's finaliser hands it to the watch a second time.
    private static readonly object Seen = new();
    private readonly ConditionalWeakTable<Exception, object> _counted = new();
    private bool _watching;
    private int _faults;

    public Startup(SettingsStore store, RunLog log, Func<WorkspaceControl>? make = null)
    {
        _store = store;
        _log = log;
        _make = make ?? (() => new WorkspaceControl());
    }

    public LoadingWindow? Loading { get; private set; }

    public TraderWindow? Window { get; private set; }

    /// <summary>What is shown in the trader's window's place when the workspace could not be opened.</summary>
    public StartFailureDialog? FailureBox { get; private set; }

    /// <summary>How many faults nobody caught this run has seen, on the window's thread and off it.</summary>
    public int Faults => Volatile.Read(ref _faults);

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

                foreach (string note in Window.SaveNotes)
                {
                    _log.Info(note);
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
        // First of all: a fault that leaves this handler leaves the program's main loop.
        e.Handled = true;
        try
        {
            Report(e.Exception);
        }
        catch (Exception second)
        {
            _log.Error("The trader could not be told of an unexpected error", second);
        }
    }

    private void OnTaskFault(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        foreach (Exception fault in e.Exception.Flatten().InnerExceptions)
        {
            if (Count("A task failed and nobody waited for it", fault))
            {
                // The collector's thread is not the window's.
                Dispatcher.UIThread.Post(() => Tell(fault));
            }
        }
    }

    private void OnFatalFault(object sender, UnhandledExceptionEventArgs e)
    {
        // Nothing can keep the program up from here: the log is all there is time for.
        _log.Error("FXPA is stopping on a fault nothing could handle: " + e.ExceptionObject);
    }

    /// <summary>
    /// Writes a fault nobody caught to the log and tells the trader in
    /// the status bar. Past the cap it is counted and nothing more.
    /// </summary>
    public void Report(Exception fault)
    {
        if (Count("Unexpected error", fault))
        {
            Tell(fault);
        }
    }

    private void Tell(Exception fault)
    {
        if (Window?.Content is WorkspaceControl workspace)
        {
            workspace.ShowFault(FaultReport.Kind, FaultReport.Said(fault));
        }
    }

    /// <summary>
    /// Counts a fault and writes it, once however often it is handed
    /// in. The answer is whether it was written: one already counted,
    /// and one past the cap, are not.
    /// </summary>
    private bool Count(string what, Exception fault)
    {
        if (!_counted.TryAdd(fault, Seen))
        {
            return false;
        }

        int faults = Interlocked.Increment(ref _faults);
        if (faults <= FaultsWritten)
        {
            _log.Error(what, fault);
            return true;
        }

        if (faults == FaultsWritten + 1)
        {
            _log.Error(string.Create(
                CultureInfo.InvariantCulture,
                $"More than {FaultsWritten} unexpected errors in this run: the rest are not written."));
        }

        return false;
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
