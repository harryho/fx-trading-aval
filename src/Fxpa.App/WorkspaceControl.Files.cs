using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// Bars in CSV files: File › Open CSV charts a file's bars for the symbol
/// and the period the trader says they are, and File › Export CSV writes
/// the bars the chart shows, as the source's own CSV format has them.
/// </summary>
public sealed partial class WorkspaceControl
{
    private static readonly FilePickerFileType CsvFiles = new("CSV files") { Patterns = new[] { "*.csv" } };

    private bool _offering;

    /// <summary>
    /// Asks the trader for a file of bars to open; none when the trader cancels.
    /// The platform's own file dialog, unless something else is given.
    /// </summary>
    public Func<Task<string?>> PickBarsFile { get; set; }

    /// <summary>
    /// Asks the trader where to write the bars, offering a name; none
    /// when the trader cancels. The platform's own file dialog, unless something
    /// else is given.
    /// </summary>
    public Func<string, Task<string?>> PickExportFile { get; set; }

    /// <summary>The dialog that asks what a file's bars are, while it is open.</summary>
    public OpenBarsDialog? OpenBarsBox { get; private set; }

    private async Task<string?> PickBarsFileOnThePlatform()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open bars from a CSV file",
            AllowMultiple = false,
            FileTypeFilter = new[] { CsvFiles, FilePickerFileTypes.All },
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    private async Task<string?> PickExportFileOnThePlatform(string name)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export the chart's bars to a CSV file",
            SuggestedFileName = name,
            DefaultExtension = "csv",
            FileTypeChoices = new[] { CsvFiles },
        });
        return file?.TryGetLocalPath();
    }

    /// <summary>
    /// Asks for a CSV file, reads it whole, and asks what its bars are.
    /// A file that cannot be charted is told in the status bar and
    /// changes no chart.
    /// </summary>
    public async Task OpenCsvAsync()
    {
        string? path = await PickBarsFile();
        if (path is null || OpenBarsBox is not null)
        {
            return;
        }

        if (!CsvFeed.TryRead(path, out List<Bar> bars, out string detail))
        {
            Log.Error("Failed file open: " + detail);
            if (_editor.Session is { } session)
            {
                session.RecordFailure(WorkspaceFailure.FileOpen, detail);
            }

            Refresh();
            return;
        }

        Symbol shown = _editor.Session?.Symbol ?? Symbol.GBPUSD;
        var dialog = new OpenBarsDialog(path, bars, _editor.Symbols, CsvFeed.GuessSymbol(path, shown), CsvFeed.GuessPeriod(bars));
        dialog.Closed += (_, _) =>
        {
            OpenBarsBox = null;
            if (dialog.Chosen is { } chosen)
            {
                ChartTheFile(chosen.Symbol, chosen.Period, path, bars);
            }

            _chart.Focus();
        };
        OpenBarsBox = dialog;
        ShowOverTheWindow(dialog);
    }

    /// <summary>
    /// Charts a file's bars in the symbol's tab, unless the symbol's
    /// replay has orders they would end: that is told, and no chart
    /// changes.
    /// </summary>
    private void ChartTheFile(Symbol symbol, Interval period, string path, List<Bar> bars)
    {
        if (_editor.FileRefusal(symbol) is { } why)
        {
            string detail = Path.GetFileName(path) + " was not opened: " + why;
            Log.Error("Failed file open: " + detail);
            _editor.Session?.RecordFailure(WorkspaceFailure.FileOpen, detail);
            Refresh();
            return;
        }

        // What the trader had put on the symbol's chart stays on it.
        ShowChart(_editor.OpenTab(symbol));
        AnalysisSession session = _editor.OpenFile(symbol, bars, path, period);
        Log.Info(string.Create(
            CultureInfo.InvariantCulture,
            $"Opened {session.Symbol} from {path} with {bars.Count:N0} bars at {Intervals.Label(period)}, the last at {bars[^1].Time:yyyy-MM-dd HH:mm}."));
    }

    /// <summary>
    /// Writes the bars the chart shows, at its period, to a file the
    /// trader names. A file that cannot be written is told in the
    /// status bar.
    /// </summary>
    public async Task ExportCsvAsync()
    {
        if (_editor.Session is not { Bars.Count: > 0 } session)
        {
            return;
        }

        IReadOnlyList<Bar> bars = session.Bars;
        string label = Intervals.Label(session.Period);
        string? path = await PickExportFile(session.Symbol + "_" + label + ".csv");
        if (path is null)
        {
            return;
        }

        if (CsvFormat.Save(path, bars))
        {
            Log.Info(string.Create(CultureInfo.InvariantCulture, $"Exported {bars.Count:N0} bars of {session.Symbol} at {label} to {path}."));
            return;
        }

        string detail = "could not write " + path;
        Log.Error("Failed file write: " + detail);
        session.RecordFailure(WorkspaceFailure.FileWrite, detail);
        Refresh();
    }

    /// <summary>
    /// Charts a file's bars again, as a settings file asks. A file that
    /// cannot be read now is told, and the symbol's own history is
    /// charted in its place. The answer is whether the file was read.
    /// </summary>
    private bool LoadFile(AnalysisSession session, string path, Interval period)
    {
        if (CsvFeed.TryRead(path, out List<Bar> bars, out string detail))
        {
            session.LoadFile(bars, path, period);
            Log.Info(string.Create(
                CultureInfo.InvariantCulture,
                $"Opened {session.Symbol} from {path} with {bars.Count:N0} bars at {Intervals.Label(period)}, the last at {bars[^1].Time:yyyy-MM-dd HH:mm}."));
            return true;
        }

        Load(session);
        detail += ", so " + session.Symbol + "'s own history is charted";
        Log.Error("Failed file open: " + detail);
        session.RecordFailure(WorkspaceFailure.FileOpen, detail);
        return false;
    }

    /// <summary>The tab's tooltip: where its chart's bars come from, and the keys that move between tabs.</summary>
    private string TabTip(int index, string title)
    {
        string? file = _editor.TabFile(index);
        string from = file is not null
            ? "bars from " + file
            : _editor.FileAway(_editor.Tabs[index]) is { } away
                ? "the bundled history, as " + away + " could not be read"
                : "the bundled history";
        return title + ": " + from + ".\nCtrl+Tab shows the next chart, and Ctrl+F4 closes the one shown.";
    }

    /// <summary>The period box and the menu's periods offer none shorter than the chart's bars'.</summary>
    private void OfferPeriods()
    {
        IReadOnlyList<Interval> offered = _editor.PeriodsOffered;
        if (_periods.ItemsSource is not IReadOnlyList<Interval> shown || !Same(shown, offered))
        {
            // A new list keeps the period the box last showed where it
            // can, and that is the chart left's, not a choice.
            _offering = true;
            try
            {
                _periods.ItemsSource = offered;
                _periods.SelectedItem = _editor.Period;
            }
            finally
            {
                _offering = false;
            }
        }

        AnalysisSession? session = _editor.Session;
        foreach (KeyValuePair<Interval, MenuItem> item in _periodItems)
        {
            item.Value.IsEnabled = session is null || session.Shows(item.Key);
        }

        _exportItem.IsEnabled = session is { Bars.Count: > 0 };
    }

    private static bool Same(IReadOnlyList<Interval> one, IReadOnlyList<Interval> other)
    {
        if (one.Count != other.Count)
        {
            return false;
        }

        for (int i = 0; i < one.Count; i++)
        {
            if (one[i] != other[i])
            {
                return false;
            }
        }

        return true;
    }
}
