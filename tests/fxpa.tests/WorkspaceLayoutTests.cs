using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The workspace in the gate's own 640 by 480 window, with the theme
/// registered: the chart keeps its size inside the window, and the
/// workspace's controls answer a pointer click at their geometric centre.
/// </summary>
public class WorkspaceLayoutTests
{
    private static List<Bar> MinuteBars(int count)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + i * 0.0010d;
            bars.Add(new Bar(start.AddMinutes(i), open, open + 0.0005d, open - 0.0005d, open + 0.0002d, 0d));
        }

        return bars;
    }

    private static Window Shown(out WorkspaceControl control)
    {
        AppConst.InitAppSettings();
        control = new WorkspaceControl();
        AnalysisSession session = control.Open(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(120));

        var window = new Window { Width = 640, Height = 480, Content = control };
        window.Show();

        // The two indicators the gate adds, and the layout pass they ask for.
        control.Editor.Add(IndicatorPicker.Create("Sma"));
        control.Editor.Add(IndicatorPicker.Create("MovingAverage"));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Point Centre(Control control, Window window)
    {
        Point? centre = control.TranslatePoint(
            new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        Assert.NotNull(centre);

        // A control that is not inside the window cannot be clicked there.
        Assert.InRange(centre!.Value.X, 0, window.ClientSize.Width);
        Assert.InRange(centre.Value.Y, 0, window.ClientSize.Height);
        return centre.Value;
    }

    private static void Click(Window window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void The_chart_keeps_its_size_and_all_of_it_lies_inside_the_gate_window()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            Window window = Shown(out WorkspaceControl control);
            FxpaChart chart = control.Chart;

            // The size the chart had before the controls were themed.
            Assert.True(chart.Bounds.Width >= 320, $"the chart is {chart.Bounds.Width} wide");
            Assert.True(chart.Bounds.Height >= 366, $"the chart is {chart.Bounds.Height} high");

            Point? origin = chart.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(origin);
            Assert.True(origin!.Value.X >= 0 && origin.Value.Y >= 0, $"the chart starts at {origin}");
            Assert.True(
                origin.Value.X + chart.Bounds.Width <= window.ClientSize.Width,
                $"the chart ends at {origin.Value.X + chart.Bounds.Width} of {window.ClientSize.Width}");
            Assert.True(
                origin.Value.Y + chart.Bounds.Height <= window.ClientSize.Height,
                $"the chart ends at {origin.Value.Y + chart.Bounds.Height} of {window.ClientSize.Height}");
        });
    }

    [Fact]
    public void A_click_at_the_centre_of_the_add_button_adds_the_picked_indicator()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            Window window = Shown(out WorkspaceControl control);
            Assert.True(control.AddButton.Bounds.Height >= 20, "the button has no face to click");

            ComboBox chooser = control.IndicatorChooser;
            Click(window, Centre(chooser, window));
            Control? row = chooser.ContainerFromIndex(IndicatorPicker.Names.ToList().IndexOf("Adx"));
            Assert.NotNull(row);
            Click(window, Centre(row!, window));
            Assert.True(control.AddButton.IsEnabled, "the button is not live with an indicator picked");

            Click(window, Centre(control.AddButton, window));

            Assert.Equal(3, control.Editor.IndicatorNames.Count);
            Assert.Equal(IndicatorPicker.DisplayNameFor("Adx"), control.Editor.IndicatorNames[2]);
        });
    }

    [Fact]
    public void A_click_at_the_centre_of_the_period_drop_down_opens_it()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            Window window = Shown(out WorkspaceControl control);
            Assert.True(control.PeriodChooser.Bounds.Height >= 20, "the drop-down has no height");
            Assert.False(control.PeriodChooser.IsDropDownOpen);

            Click(window, Centre(control.PeriodChooser, window));

            Assert.True(control.PeriodChooser.IsDropDownOpen);
            control.PeriodChooser.IsDropDownOpen = false;
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact]
    public void A_click_on_the_property_field_gives_it_the_keyboard_focus()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            Window window = Shown(out WorkspaceControl control);

            // The selected indicator's colour field.
            TextBox field = control.PropertyRows.Children
                .SelectMany(row => ((Panel)row).Children)
                .OfType<TextBox>()
                .Single();
            Assert.True(field.Bounds.Width > 0 && field.Bounds.Height > 0, "the field has no face to click");
            Assert.False(field.IsFocused);

            Click(window, Centre(field, window));

            Assert.True(field.IsFocused);
        });
    }
}
