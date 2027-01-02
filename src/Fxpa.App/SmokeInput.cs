using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;

// The framework's name for this one stays reachable under its qualified
// name; the file's plain name is the rewrite's own.
using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace Fxpa.App;

/// <summary>
/// The gate's input legs: pointer and key events delivered to the running
/// window, each followed by a read of what the session then holds. Nothing
/// here calls a drawing rule - a step that needed to would not be proof
/// that the input arrives.
/// </summary>
internal static class SmokeInput
{
    private const string Prefix = "fxpa-smoke-";

    // One folder a smoke: its picture stays to be looked at until a later smoke finds the process that made it gone.
    public static readonly string Folder = Own();

    private static string Own()
    {
        foreach (string folder in Directory.EnumerateDirectories(Path.GetTempPath(), Prefix + "*").ToList())
        {
            if (int.TryParse(Path.GetFileName(folder).AsSpan(Prefix.Length), out int id) && id != Environment.ProcessId && Gone(id))
            {
                try
                {
                    Directory.Delete(folder, recursive: true);
                }
                catch (Exception fault) when (fault is IOException or UnauthorizedAccessException)
                {
                }
            }
        }

        return Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Prefix + Environment.ProcessId)).FullName;
    }

    private static bool Gone(int id)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(id);
            return process.HasExited;
        }
        catch (Exception fault) when (fault is ArgumentException or InvalidOperationException)
        {
            return true;
        }
    }

    private static readonly DrawingKind[] StrokeTools =
    {
        DrawingKind.Segment,
        DrawingKind.Line,
        DrawingKind.HorizontalLine,
        DrawingKind.VerticalLine,
        DrawingKind.FibonacciRetracement,
    };

    // The type the gate chooses, and what it types to find it: a search
    // that leaves its row among a few, and a type that computes over the
    // bundled history.
    private const string ChosenType = "Adx";
    private const string SearchedFor = "directional movement index";

    public static int Run(Window window, WorkspaceControl workspace, AnalysisSession session)
    {
        FxpaChart chart = workspace.Chart;
        Paint(window);

        Point? origin = chart.TranslatePoint(new Point(0, 0), window);
        if (origin is null)
        {
            Console.WriteLine("avalonia-smoke chart=NOT-PLACED");
            return 7;
        }

        // Every delivered point is taken from the price pane's plot area,
        // and no two successive presses share a pixel: two presses on one
        // pixel are a double-click.
        PixelRect plot = session.View.PlotArea;
        Point At(double acrossPlot, double downPlot) => new(
            Math.Round(origin.Value.X + plot.X + plot.Width * acrossPlot),
            Math.Round(origin.Value.Y + plot.Y + plot.Height * downPlot));
        Pt Local(Point inWindow) => new(
            (float)(inWindow.X - origin.Value.X), (float)(inWindow.Y - origin.Value.Y));

        if (!Report("start", session, null, 0, 0))
        {
            return 16;
        }

        Point onTheHorizontalLine = default;
        for (int i = 0; i < StrokeTools.Length; i++)
        {
            DrawingKind kind = StrokeTools[i];
            Click(window, Centre(workspace.ToolButton(kind), window));
            if (!Report("armed", session, kind, i, 0))
            {
                Console.WriteLine("avalonia-smoke tool=NOT-ARMED-BY-A-CLICK-AT-ITS-CENTRE");
                return 16;
            }

            Point first = At(0.20 + 0.04 * i, 0.30 + 0.05 * i);
            Point second = At(0.55 + 0.04 * i, 0.60 - 0.05 * i);
            if (kind == DrawingKind.HorizontalLine)
            {
                // The line runs across the plot at the row it was placed
                // on; it is picked again well away from its point.
                onTheHorizontalLine = new Point(At(0.90, 0).X, first.Y);
            }

            Click(window, first);
            if (DrawingKinds.PointsNeeded(kind) == 2)
            {
                window.MouseMove(second);
                Click(window, second);
            }

            IReadOnlyList<DrawingPlacement> placements = session.Drawings.Placements();
            bool built = Report("built", session, null, i + 1, 0)
                         && placements[i].Kind == kind
                         && placements[i].Colour == DrawingSet.DefaultColour
                         && Near(placements[i].Points[0], session.View.DrawingPointAt(Local(first)))
                         && (placements[i].Points.Count == 1
                             || Near(placements[i].Points[1], session.View.DrawingPointAt(Local(second))));
            if (!built)
            {
                Console.WriteLine($"avalonia-smoke drawing=NOT-BUILT-WHERE-IT-WAS-PLACED tool={kind}");
                return 17;
            }
        }

        Click(window, Centre(workspace.ToolButton(DrawingKind.Segment), window));
        Click(window, At(0.30, 0.80));
        window.MouseMove(At(0.50, 0.85));
        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (!Report("escape", session, null, StrokeTools.Length, 0))
        {
            Console.WriteLine("avalonia-smoke escape=DID-NOT-CANCEL-THE-BUILD");
            return 18;
        }

        // A click on a second tool arms it in place of the first, and a
        // second click on the armed tool hands back to the cursor.
        Click(window, Centre(workspace.ToolButton(DrawingKind.Line), window));
        Click(window, Centre(workspace.ToolButton(DrawingKind.Segment), window));
        bool switched = Report("second-tool", session, DrawingKind.Segment, StrokeTools.Length, 0)
                        && workspace.ToolButton(DrawingKind.Segment).IsChecked == true
                        && workspace.ToolButton(DrawingKind.Line).IsChecked != true
                        && workspace.CursorButton.IsChecked != true;
        window.MouseMove(At(0.40, 0.10));
        Dispatcher.UIThread.RunJobs();
        Click(window, Centre(workspace.ToolButton(DrawingKind.Segment), window));
        bool putDown = Report("same-tool-again", session, null, StrokeTools.Length, 0)
                       && workspace.ToolButton(DrawingKind.Segment).IsChecked != true
                       && workspace.CursorButton.IsChecked == true;
        if (!switched || !putDown)
        {
            Console.WriteLine("avalonia-smoke second-tool=DID-NOT-TAKE-OVER-OR-THE-ARMED-ONE-DID-NOT-HAND-BACK");
            return 19;
        }

        // One click on the horizontal line selects it and leaves the
        // crosshair alone.
        bool crosshair = session.View.CrosshairVisible;
        Click(window, onTheHorizontalLine);
        if (!Report("selected", session, null, StrokeTools.Length, 1)
            || session.View.CrosshairVisible != crosshair)
        {
            Console.WriteLine("avalonia-smoke click=DID-NOT-SELECT-THE-DRAWING");
            return 20;
        }

        // The property surface now shows the drawing: a click on its
        // colour field opens the picker, and a click on a colour there
        // reaches the drawing and closes it.
        ColourField? field = workspace.PropertyRows.Children
            .SelectMany(row => ((Panel)row).Children)
            .OfType<ColourField>()
            .FirstOrDefault();
        if (field is null)
        {
            Console.WriteLine("avalonia-smoke colour-field=MISSING");
            return 21;
        }

        Click(window, Centre(field, window));
        bool pickerOpened = field.IsOpen;
        ColourCell choice = field.Picker.Cells[ColourPalette.RowForEveryScheme * ColourPalette.Columns];
        if (pickerOpened)
        {
            Click(window, Centre(choice, window));
        }

        string colour = session.Drawings.Placements()[2].Colour;
        Console.WriteLine($"avalonia-smoke colour-field opened-by-click={pickerOpened} open-after-choice={field.IsOpen} colour={colour}");
        if (!pickerOpened || field.IsOpen || colour != choice.Colour.Code)
        {
            Console.WriteLine("avalonia-smoke colour-field=A-CLICK-DID-NOT-OPEN-THE-PICKER-OR-A-COLOUR-DID-NOT-APPLY");
            return 21;
        }

        // A press on the selected line brings the keys back to the chart
        // and keeps it selected, and Delete removes it.
        Click(window, new Point(At(0.80, 0).X, onTheHorizontalLine.Y));
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (!Report("deleted", session, null, StrokeTools.Length - 1, 0))
        {
            Console.WriteLine("avalonia-smoke delete=DID-NOT-REMOVE-THE-SELECTION");
            return 22;
        }

        // The text tool: its click opens a field on the chart that holds
        // the keys, and Enter places what was typed into it.
        Click(window, Centre(workspace.ToolButton(DrawingKind.Text), window));
        Click(window, At(0.15, 0.85));
        TextBox entry = chart.TextEntry;
        bool shown = entry.IsVisible && entry.IsFocused;
        window.KeyTextInput("note");
        Dispatcher.UIThread.RunJobs();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        IReadOnlyList<DrawingPlacement> withText = session.Drawings.Placements();
        string wording = withText.Count == StrokeTools.Length ? withText[withText.Count - 1].Text : string.Empty;
        Console.WriteLine(
            $"avalonia-smoke text field-shown-and-focused={shown} closed-by-enter={!entry.IsVisible} wording=\"{wording}\"");
        if (!Report("text", session, null, StrokeTools.Length, 0) || !shown || entry.IsVisible || wording != "note")
        {
            Console.WriteLine("avalonia-smoke text=NOT-TYPED-INTO-A-VISIBLE-FIELD-AND-PLACED-BY-ENTER");
            return 27;
        }

        // The indicator picker: the tool row's button opens it on no
        // choice, typing narrows its rows, a click on a row chooses, and
        // Add adds that indicator and closes it.
        int indicators = workspace.Editor.IndicatorNames.Count;
        Click(window, Centre(workspace.IndicatorsButton, window));
        IndicatorDialog? picker = workspace.IndicatorPickerDialog;
        if (picker is null)
        {
            Console.WriteLine("avalonia-smoke picker=NOT-OPENED-BY-A-CLICK-ON-ITS-BUTTON");
            return 25;
        }

        Dispatcher.UIThread.RunJobs();
        bool waits = !picker.AddButton.IsEnabled && workspace.Editor.ChosenType is null;
        int offered = picker.ShownNames.Count;
        picker.KeyTextInput(SearchedFor);
        Dispatcher.UIThread.RunJobs();
        int narrowed = picker.ShownNames.Count;
        if (picker.Rows.ContainerFromIndex(picker.ShownNames.ToList().IndexOf(ChosenType)) is { } row)
        {
            Click(picker, Centre(row, picker));
        }

        if (workspace.Editor.ChosenType != ChosenType || !picker.AddButton.IsEnabled)
        {
            Console.WriteLine("avalonia-smoke picker=NOT-CHOSEN-BY-A-CLICK-ON-ITS-ROW");
            return 25;
        }

        Click(picker, Centre(picker.AddButton, picker));
        bool added = workspace.Editor.IndicatorNames.Count == indicators + 1;
        bool spent = workspace.Editor.ChosenType is null && workspace.IndicatorPickerDialog is null;
        Console.WriteLine(
            $"avalonia-smoke picker add-waits-for-a-choice={waits} offered={offered} "
            + $"narrowed-by-\"{SearchedFor}\"={narrowed} chosen={ChosenType} added={added} spent-by-the-add={spent}");
        if (!waits || !spent || !added || narrowed >= offered)
        {
            Console.WriteLine("avalonia-smoke picker=ADD-DOES-NOT-FOLLOW-THE-CHOICE");
            return 26;
        }

        // The new pane's close mark removes its indicator.
        Paint(window);
        PaneSurface? newest = chart.Surface?.Panes.LastOrDefault(pane => pane.CloseBox is not null);
        if (newest?.CloseBox is { } mark)
        {
            Click(window, new Point(
                Math.Round(origin.Value.X + mark.X + mark.Width / 2),
                Math.Round(origin.Value.Y + mark.Y + mark.Height / 2)));
        }

        bool closed = workspace.Editor.IndicatorNames.Count == indicators;
        Console.WriteLine($"avalonia-smoke pane close-mark-removed-its-indicator={closed}");
        if (!closed)
        {
            Console.WriteLine("avalonia-smoke pane=NOT-CLOSED-BY-A-CLICK-ON-ITS-MARK");
            return 28;
        }

        // The menu bar: Chart, then Zoom In, doubles the zoom.
        float zoom = session.View.ViewZoom;
        MenuItem? chartMenu = Item(workspace.MenuBar, "_Chart");
        if (chartMenu is not null)
        {
            Click(window, Centre(chartMenu, window));
            if (Item(chartMenu, "Zoom _In") is { } zoomIn)
            {
                Click(window, Centre(zoomIn, window));
            }
        }

        bool zoomed = session.View.ViewZoom == zoom * 2f;
        Console.WriteLine($"avalonia-smoke menu chart-zoom-in zoom={zoom}->{session.View.ViewZoom}");
        if (!zoomed)
        {
            Console.WriteLine("avalonia-smoke menu=ZOOM-IN-NOT-RUN-BY-A-CLICK-ON-ITS-ITEM");
            return 29;
        }

        Click(window, Centre(workspace.PeriodChooser, window));
        bool opened = workspace.PeriodChooser.IsDropDownOpen;
        workspace.PeriodChooser.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();
        Console.WriteLine($"avalonia-smoke controls period-drop-down={opened}");
        if (!opened)
        {
            Console.WriteLine("avalonia-smoke controls=NOT-CLICKABLE-AT-THEIR-CENTRE");
            return 23;
        }

        // The replay: a click on Play starts it short of the whole
        // history, a second's pulses play one bar and move the price,
        // and a click on Stop brings the whole history back.
        // The pulses are sent from here, so the window's clock is held
        // off: one of its own in a slow moment would be counted too.
        int whole = session.Bars.Count;
        workspace.ReplayPulsePeriod = TimeSpan.FromDays(1);
        Click(window, Centre(workspace.ReplayPlayButton, window));
        bool playing = session.Replay.IsPlaying && workspace.ReplayTimerRunning;
        int started = session.Bars.Count;
        for (int pulse = 0; pulse < SessionReplay.PulsesPerSecond; pulse++)
        {
            workspace.ReplayPulse();
        }

        Paint(window);
        int played = session.Bars.Count - started;
        string bid = string.Empty;
        for (int line = 0; line < workspace.Watchlist.RowCount; line++)
        {
            if (workspace.Watchlist.RowCells(line)[0] == session.Symbol.ToString())
            {
                bid = workspace.Watchlist.RowCells(line)[1];
            }
        }

        string status = workspace.ReplayStatusText;

        // The ticket: a click on Buy opens an order at the replay's
        // price, and a click on its row's Close closes it into the
        // second tab.
        Click(window, Centre(workspace.BuyButton, window));
        Paint(window);
        string bought = workspace.TradeNoteText;
        int open = workspace.OrdersPanel.RowCount;
        if (workspace.OrdersPanel.CloseButton(0) is { } close)
        {
            Click(window, Centre(close, window));
            Paint(window);
        }

        Console.WriteLine(
            $"avalonia-smoke trade bought=\"{bought}\" open-rows={open} closed=\"{workspace.TradeNoteText}\" "
            + $"tabs=\"{workspace.OrdersTabCaption} | {workspace.StatisticsTabCaption}\"");
        if (open != 1 || session.Orders.OpenCount != 0 || session.Orders.ClosedCount != 1
            || workspace.StatisticsPanel.RowCount != 1 || workspace.StatisticsTabCaption != "Statistics (1)")
        {
            Console.WriteLine("avalonia-smoke trade=NOT-PLACED-AND-CLOSED-BY-CLICKS-ON-THE-TICKET");
            return 31;
        }

        Click(window, Centre(workspace.ReplayStopButton, window));
        Paint(window);
        bool stopped = !session.Replay.IsActive && !workspace.ReplayTimerRunning && session.Bars.Count == whole;
        Console.WriteLine(
            $"avalonia-smoke replay playing={playing} started-at={started} played-bars={played} bid={bid} "
            + $"status=\"{status}\" stopped-bars={session.Bars.Count}");
        if (!playing || started >= whole || played != 1 || bid.Length == 0 || status.Length == 0 || !stopped)
        {
            Console.WriteLine("avalonia-smoke replay=NOT-PLAYED-AND-STOPPED-BY-CLICKS-ON-ITS-BUTTONS");
            return 30;
        }

        // The crosshair: a click on its button turns it on, and with
        // the pointer over a bar it tags the price and the time on the axes.
        Click(window, Centre(workspace.CrosshairButton, window));
        Paint(window);
        PixelRect plotNow = session.View.PlotArea;
        Point corner = chart.TranslatePoint(new Point(0, 0), window) ?? new Point(-1, -1);
        window.MouseMove(new Point(
            Math.Round(corner.X + plotNow.X + plotNow.Width * 0.4), Math.Round(corner.Y + plotNow.Y + plotNow.Height * 0.4)));
        Paint(window);
        CrosshairSurface? lines = chart.Surface?.Crosshair;
        Console.WriteLine(
            $"avalonia-smoke crosshair on={session.View.CrosshairVisible} "
            + $"time=\"{lines?.TimeTag?.Text}\" price=\"{lines?.ValueTag?.Text}\"");
        if (!session.View.CrosshairVisible || lines?.TimeTag is null || lines.ValueTag is null)
        {
            Console.WriteLine("avalonia-smoke crosshair=NOT-TURNED-ON-BY-A-CLICK-OR-NO-TAG-ON-AN-AXIS");
            return 32;
        }

        // The settings: what the workspace remembers is written to a
        // file and read back as it was, in a folder of the gate's own.
        string folder = Path.Combine(Folder, "settings");
        WorkspaceSettings remembered = workspace.Remembered(new WorkspaceSettings());
        string? failure = new SettingsStore(folder).Save(remembered);
        var again = new SettingsStore(folder);
        bool same = failure is null && again.Load().Equals(remembered) && again.Notes.Count == 0;

        Console.WriteLine(
            $"avalonia-smoke settings written-and-read-back={same} symbol={remembered.Symbol} "
            + $"period={remembered.Period} crosshair={remembered.Crosshair} charts={remembered.Charts.Count}");
        if (!same || !remembered.Crosshair)
        {
            Console.WriteLine("avalonia-smoke settings=NOT-READ-BACK-AS-WRITTEN: " + failure);
            return 33;
        }

        return 0;
    }

    /// <summary>
    /// Prints the three drawing facts the diagnostics publish and says
    /// whether they are the expected ones.
    /// </summary>
    private static bool Report(string step, AnalysisSession session, DrawingKind? armed, int count, int selected)
    {
        WorkspaceSnapshot snapshot = new WorkspaceDiagnostics(session).Publish();
        Console.WriteLine(
            $"avalonia-smoke drawings step={step} armed={snapshot.ArmedToolText} "
            + $"count={snapshot.Drawings} selected={snapshot.SelectedDrawings}");
        return snapshot.ArmedTool == armed && snapshot.Drawings == count && snapshot.SelectedDrawings == selected;
    }

    private static MenuItem? Item(ItemsControl parent, string header)
        => parent.Items.OfType<MenuItem>().FirstOrDefault(item => item.Header as string == header);

    private static void Click(Window window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Point Centre(Control control, Window window)
        => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
           ?? new Point(-1, -1);

    private static bool Near(Pt a, Pt b)
        => Math.Abs(a.X - b.X) < 0.01f && Math.Abs(a.Y - b.Y) < 0.00001f;

    /// <summary>
    /// Runs a render pass, so the view carries the plot area the chart
    /// was last painted with.
    /// </summary>
    private static void Paint(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        using var target = new RenderTargetBitmap(
            new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height), new Vector(96, 96));
        target.Render(window);
    }
}
