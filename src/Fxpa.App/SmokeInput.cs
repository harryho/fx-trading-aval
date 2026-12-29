using System;
using System.Collections.Generic;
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
    private static readonly DrawingKind[] StrokeTools =
    {
        DrawingKind.Segment,
        DrawingKind.Line,
        DrawingKind.HorizontalLine,
        DrawingKind.VerticalLine,
        DrawingKind.FibonacciRetracement,
    };

    // The type the gate chooses: a row the open list shows without a
    // scroll, and one that computes over the bundled history.
    private const string ChosenType = "Adx";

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

        // The property surface now shows the drawing: its colour field
        // takes the focus on a click and the typed colour reaches the
        // drawing.
        TextBox? field = workspace.PropertyRows.Children
            .SelectMany(row => ((Panel)row).Children)
            .OfType<TextBox>()
            .FirstOrDefault();
        if (field is null)
        {
            Console.WriteLine("avalonia-smoke property-field=MISSING");
            return 21;
        }

        Click(window, Centre(field, window));
        bool focused = field.IsFocused;
        field.SelectAll();
        window.KeyTextInput("#00FF7F");
        Dispatcher.UIThread.RunJobs();
        string colour = session.Drawings.Placements()[2].Colour;
        Console.WriteLine($"avalonia-smoke property-field focused-by-click={focused} colour={colour}");
        if (!focused || colour != "#00FF7F")
        {
            Console.WriteLine("avalonia-smoke property-field=NOT-EDITABLE-BY-CLICK-AND-TYPING");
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

        int indicators = workspace.Editor.IndicatorNames.Count;
        bool waits = !workspace.AddButton.IsEnabled;
        Click(window, Centre(workspace.AddButton, window));
        waits = waits && workspace.Editor.IndicatorNames.Count == indicators;

        ComboBox chooser = workspace.IndicatorChooser;
        Click(window, Centre(chooser, window));
        if (chooser.ContainerFromIndex(IndicatorPicker.Names.ToList().IndexOf(ChosenType)) is { } row)
        {
            Click(window, Centre(row, window));
        }

        if (workspace.Editor.ChosenType != ChosenType)
        {
            Console.WriteLine("avalonia-smoke chooser=NOT-CHOSEN-BY-A-CLICK-ON-ITS-ROW");
            return 25;
        }

        Click(window, Centre(workspace.AddButton, window));
        bool added = workspace.Editor.IndicatorNames.Count == indicators + 1;
        bool spent = workspace.Editor.ChosenType is null && !workspace.AddButton.IsEnabled;
        Console.WriteLine(
            $"avalonia-smoke chooser add-waits-for-a-choice={waits} chosen={ChosenType} spent-by-the-add={spent}");
        if (!waits || !spent)
        {
            Console.WriteLine("avalonia-smoke chooser=ADD-DOES-NOT-FOLLOW-THE-CHOICE");
            return 26;
        }

        Click(window, Centre(workspace.PeriodChooser, window));
        bool opened = workspace.PeriodChooser.IsDropDownOpen;
        workspace.PeriodChooser.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();
        Console.WriteLine($"avalonia-smoke controls add-button={added} period-drop-down={opened}");
        if (!added || !opened)
        {
            Console.WriteLine("avalonia-smoke controls=NOT-CLICKABLE-AT-THEIR-CENTRE");
            return 23;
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
        using var target = new RenderTargetBitmap(new PixelSize(640, 480), new Vector(96, 96));
        target.Render(window);
    }
}
