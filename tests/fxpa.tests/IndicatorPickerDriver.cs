using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core.Indicators;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The indicator picker as a trader works it: a click opens it, typing
/// narrows its rows, a click on a row chooses and a click on Add adds.
/// Every step is input delivered to the shown windows.
/// </summary>
internal static class IndicatorPickerDriver
{
    public static Point Centre(Control control, Window window)
    {
        Point? centre = control.TranslatePoint(
            new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        Assert.NotNull(centre);
        return centre!.Value;
    }

    public static void Click(Window window, Point at)
    {
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Opens the picker by a click on one of its two buttons.</summary>
    public static IndicatorDialog Open(Window window, WorkspaceControl workspace, Button? opener = null)
    {
        Point at = Centre(opener ?? workspace.AddButton, window);
        Click(window, at);
        IndicatorDialog? picker = workspace.IndicatorPickerDialog;
        Assert.True(
            picker is not null,
            $"the click at {at} did not open the indicator picker, with {workspace.Editor.IndicatorNames.Count} indicators");
        Dispatcher.UIThread.RunJobs();
        return picker!;
    }

    /// <summary>
    /// Narrows the rows to the type by typing its row's own wording, then
    /// chooses it by a click on its row.
    /// </summary>
    public static void Choose(IndicatorDialog picker, string type)
    {
        picker.SearchBox.Focus();
        picker.SearchBox.SelectAll();
        picker.KeyTextInput(IndicatorPicker.LabelFor(type));
        Dispatcher.UIThread.RunJobs();

        int row = picker.ShownNames.ToList().IndexOf(type);
        Assert.True(row >= 0, $"the narrowed list does not show {type}");
        Control? line = picker.Rows.ContainerFromIndex(row);
        Assert.True(line is not null, $"the row of {type} is not on screen");
        Click(picker, Centre(line!, picker));
    }

    /// <summary>Opens the picker, chooses the type and presses Add.</summary>
    public static void Add(Window window, WorkspaceControl workspace, string type)
    {
        IndicatorDialog picker = Open(window, workspace);
        Choose(picker, type);
        Assert.True(picker.AddButton.IsEnabled, "Add is not live with a type chosen");
        Click(picker, Centre(picker.AddButton, picker));
        Assert.Null(workspace.IndicatorPickerDialog);
    }
}
