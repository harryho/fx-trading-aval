using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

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
}
