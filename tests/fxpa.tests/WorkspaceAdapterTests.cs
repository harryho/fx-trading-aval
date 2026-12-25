using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

// The framework's moving-average type stays reachable under its qualified
// name; the file's plain names are the rewrite's own.
using Core = TicTacTec.TA.Library.Core;

namespace fxpa.tests;

/// <summary>
/// The workspace control's own wiring: the list it shows, the selection it
/// carries and the refresh that writes them. Every rule is driven on the
/// headless platform's own thread - the control's events are posted
/// through the dispatcher, so the facts run where the events run.
/// </summary>
public class WorkspaceAdapterTests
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

    private static WorkspaceControl Workspace(out AnalysisSession session)
    {
        AppConst.InitAppSettings();
        var control = new WorkspaceControl();
        session = control.Open(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(120));
        return control;
    }

    [Fact]
    public void Adding_two_indicators_leaves_the_list_and_the_editor_in_step()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out AnalysisSession session);

            control.Editor.Add(IndicatorPicker.Create("Sma"));
            control.Editor.Add(IndicatorPicker.Create("MovingAverage"));

            Assert.Equal(2, session.Indicators.Count);
            Assert.Equal(2, control.IndicatorList.Items?.Count());
            Assert.Equal(1, control.Editor.SelectedIndex);
            Assert.Equal(1, control.IndicatorList.SelectedIndex);
        });
    }

    [Fact]
    public void A_change_that_leaves_the_indicator_set_alone_leaves_the_list_alone()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out AnalysisSession session);

            control.Editor.Add(IndicatorPicker.Create("Sma"));
            object? source = control.IndicatorList.ItemsSource;

            control.Editor.WriteProperty(0, 20);

            // The list's source is the same object, so the list was not
            // rebuilt and its selection was never disturbed.
            Assert.Same(source, control.IndicatorList.ItemsSource);
            Assert.Equal(20, session.Indicators[0].Properties[0].Value);
            Assert.Equal(0, control.IndicatorList.SelectedIndex);
        });
    }

    [Fact]
    public void A_model_change_announces_itself_once()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out _);

            int announcements = 0;
            control.Editor.Changed += _ => announcements++;

            control.Editor.Add(IndicatorPicker.Create("Sma"));

            // One change, one announcement: the refresh did not write the
            // selection it caused back into the editor.
            Assert.Equal(1, announcements);

            control.Editor.WriteProperty(0, 20);

            Assert.Equal(2, announcements);
        });
    }

    [Fact]
    public void The_lists_selection_still_drives_the_editor()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out AnalysisSession session);

            control.Editor.Add(IndicatorPicker.Create("Sma"));
            control.Editor.Add(IndicatorPicker.Create("MovingAverage"));

            // The trader picks the first row of the list.
            control.IndicatorList.SelectedIndex = 0;

            Assert.Equal(0, control.Editor.SelectedIndex);
            Assert.Same(session.Indicators[0], control.Editor.Selected);
        });
    }

    [Fact]
    public void A_change_under_the_trader_does_not_replace_the_property_row()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out _);

            control.Editor.Add(IndicatorPicker.Create("Sma"));
            object row = control.PropertyRows.Children[0];

            control.Editor.WriteProperty(0, 20);

            // The row the trader is typing in is still the row they typed in.
            Assert.Same(row, control.PropertyRows.Children[0]);
        });
    }

    [Fact]
    public void The_colour_row_writes_the_colour_the_trader_types()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out AnalysisSession session);
            control.Editor.Add(IndicatorPicker.Create("Sma"));

            var window = new Window { Width = 640, Height = 480, Content = control };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            // The colour row's box: the one text field the trader types
            // the colour into.
            TextBox box = control.PropertyRows.Children
                .SelectMany(row => ((Panel)row).Children)
                .OfType<TextBox>()
                .Single();
            Assert.Equal("#537576", box.Text);

            // A programmatic Text assignment raises no TextChanged in this
            // framework; the trader's typing does, through the headless
            // key-input route.
            box.Focus();
            Dispatcher.UIThread.RunJobs();
            box.SelectAll();
            window.KeyTextInput("#FF00FE");
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("#FF00FE", box.Text);
            Assert.Equal("#FF00FE", session.Indicators[0].Outputs[0].Colour);
        });
    }

    [Fact]
    public void A_row_left_behind_by_a_changed_selection_does_not_write()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out AnalysisSession session);
            control.Editor.Add(IndicatorPicker.Create("MovingAverage"));

            var window = new Window { Width = 640, Height = 480, Content = control };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            // The row's text is set while its handler is attached: the
            // framework queues the row's TextChanged and runs it on the
            // next dispatcher pass.
            TextBox box = control.PropertyRows.Children
                .SelectMany(row => ((Panel)row).Children)
                .OfType<TextBox>()
                .Single();
            box.Text = "#FF00FE";

            // The trader adds another indicator before that pass: the
            // selection moves and the rows are rebuilt while the row's
            // event is still queued.
            control.Editor.Add(IndicatorPicker.Create("Apo"));
            Assert.Same(session.Indicators[1], control.Editor.Selected);

            // The queued event runs now. The row it belonged to is not the
            // selection any more, so it writes nothing: the moving-average
            // type that now sits at the row's index stays a type.
            Dispatcher.UIThread.RunJobs();

            SessionIndicator apo = session.Indicators[1];
            var entry = (CatalogueIndicator)apo.Indicator;
            Assert.IsType<Core.MAType>(entry.Parameters[2]);
            // The typed text went nowhere near the new indicator: Apo's own
            // colour is the identity-derived one, untouched.
            Assert.Equal("#6E743E", apo.Outputs[0].Colour);
            // And the moving average keeps its own colour too.
            Assert.Equal("#9B2F9F", session.Indicators[0].Outputs[0].Colour);
        });
    }
}
