using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The indicator picker, by the rule of the source's indicators dialog:
/// no type is chosen until the trader chooses one, Add is live only while
/// a type is chosen, an add with nothing chosen adds nothing, and an add
/// spends the choice. The rule is the editing surface's; the picker's
/// rows and its Add button show it.
/// </summary>
public class IndicatorChooserTests
{
    private static void OnTheWorkspace(Action<Window, WorkspaceControl> work)
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var control = new WorkspaceControl();
            control.Open(Symbol.GBPUSD);

            var window = new Window { Width = 1024, Height = 640, Content = control };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                work(window, control);
            }
            finally
            {
                control.IndicatorPickerDialog?.Close();
                window.Close();
            }
        });
    }

    private static Point Centre(Control control, Window window) => IndicatorPickerDriver.Centre(control, window);

    private static void Click(Window window, Point at) => IndicatorPickerDriver.Click(window, at);

    private static void OnTheSurface(Action<WorkspaceEditor, AnalysisSession> work)
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var editor = new WorkspaceEditor(SessionCatalogue.Default());
            AnalysisSession session = editor.Bind(Symbol.GBPUSD);
            session.LoadBars(MinuteBars(120));
            work(editor, session);
        });
    }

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

    [Fact]
    public void The_picker_opens_with_add_not_live()
    {
        OnTheWorkspace((window, control) =>
        {
            IndicatorDialog picker = IndicatorPickerDriver.Open(window, control);

            Assert.False(picker.AddButton.IsEnabled, "Add is live before any indicator type is chosen");
        });
    }

    [Fact]
    public void A_press_on_add_with_nothing_chosen_adds_nothing()
    {
        OnTheWorkspace((window, control) =>
        {
            IndicatorDialog picker = IndicatorPickerDriver.Open(window, control);

            Click(picker, Centre(picker.AddButton, picker));
            Assert.True(
                control.Editor.IndicatorNames.Count == 0,
                "a press on Add with nothing chosen added " + string.Join(", ", control.Editor.IndicatorNames));
            Assert.Same(picker, control.IndicatorPickerDialog);

            // The press that slips past a button that is not live: the
            // click itself, handed to the button.
            picker.AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.True(
                control.Editor.IndicatorNames.Count == 0,
                "a click handed to Add with nothing chosen added " + string.Join(", ", control.Editor.IndicatorNames));
        });
    }

    [Fact]
    public void The_picker_opens_on_no_type_whatever_was_chosen_before_and_asks_for_a_search()
    {
        OnTheWorkspace((window, control) =>
        {
            control.Editor.ChooseType("Sma");

            IndicatorDialog picker = IndicatorPickerDriver.Open(window, control);

            Assert.Equal(-1, picker.Rows.SelectedIndex);
            Assert.Null(picker.Rows.SelectedItem);
            Assert.Null(control.Editor.ChosenType);
            Assert.StartsWith("Search", picker.SearchBox.PlaceholderText);
            Assert.True(picker.SearchBox.IsFocused, "the search field does not hold the keys");
            Assert.Equal(IndicatorPicker.Names.Count, picker.ShownNames.Count);
        });
    }

    [Fact]
    public void A_type_chosen_from_the_rows_makes_add_live_and_a_press_adds_that_type()
    {
        OnTheWorkspace((window, control) =>
        {
            IndicatorDialog picker = IndicatorPickerDriver.Open(window, control);
            IndicatorPickerDriver.Choose(picker, "Adx");

            Assert.Equal("Adx", control.Editor.ChosenType);
            Assert.True(picker.AddButton.IsEnabled, "Add is not live with a type chosen");

            Click(picker, Centre(picker.AddButton, picker));

            Assert.Null(control.IndicatorPickerDialog);
            string added = Assert.Single(control.Editor.IndicatorNames);
            Assert.Equal(IndicatorPicker.DisplayNameFor("Adx"), added);
            Assert.Equal(0, control.IndicatorList.SelectedIndex);
        });
    }

    [Fact]
    public void An_add_spends_the_choice_and_the_next_add_waits_for_another()
    {
        OnTheWorkspace((window, control) =>
        {
            IndicatorPickerDriver.Add(window, control, "Adx");

            Assert.Null(control.Editor.ChosenType);

            IndicatorDialog again = IndicatorPickerDriver.Open(window, control);
            Assert.Equal(-1, again.Rows.SelectedIndex);
            Assert.False(again.AddButton.IsEnabled, "Add stays live after the add spent the choice");

            Click(again, Centre(again.AddButton, again));
            again.AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Single(control.Editor.IndicatorNames);

            // The same type is there to be chosen again, and the second
            // choice adds a second indicator.
            IndicatorPickerDriver.Choose(again, "Adx");
            Click(again, Centre(again.AddButton, again));
            Assert.Equal(2, control.Editor.IndicatorNames.Count);
        });
    }

    [Fact]
    public void The_rows_and_add_show_the_choice_the_editing_surface_holds()
    {
        OnTheWorkspace((window, control) =>
        {
            IndicatorDialog picker = IndicatorPickerDriver.Open(window, control);

            control.Editor.ChooseType("EMA");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(IndicatorPicker.LabelFor("EMA"), picker.Rows.SelectedItem);
            Assert.True(picker.AddButton.IsEnabled, "Add is not live with a type chosen");

            control.Editor.ChooseType(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(-1, picker.Rows.SelectedIndex);
            Assert.False(picker.AddButton.IsEnabled, "Add is live with the choice taken back");
        });
    }

    [Fact]
    public void A_picker_closed_without_an_add_takes_its_choice_back()
    {
        OnTheWorkspace((window, control) =>
        {
            IndicatorDialog picker = IndicatorPickerDriver.Open(window, control);
            IndicatorPickerDriver.Choose(picker, "Adx");
            Assert.Equal("Adx", control.Editor.ChosenType);

            Click(picker, Centre(picker.CancelButton, picker));

            Assert.Null(control.IndicatorPickerDialog);
            Assert.Null(control.Editor.ChosenType);
            Assert.Empty(control.Editor.IndicatorNames);
        });
    }

    [Fact]
    public void Nothing_is_chosen_until_the_trader_chooses()
    {
        OnTheSurface((editor, _) =>
        {
            Assert.Null(editor.ChosenType);
            Assert.False(editor.CanAdd);
        });
    }

    [Fact]
    public void An_add_with_nothing_chosen_adds_nothing_and_announces_nothing()
    {
        OnTheSurface((editor, session) =>
        {
            int announced = 0;
            editor.Changed += _ => announced++;

            Assert.Null(editor.AddChosen());

            Assert.Empty(session.Indicators);
            Assert.Equal(-1, editor.SelectedIndex);
            Assert.Equal(0, announced);
        });
    }

    [Fact]
    public void A_chosen_type_can_be_added_and_a_choice_taken_back_cannot()
    {
        OnTheSurface((editor, _) =>
        {
            int announced = 0;
            editor.Changed += _ => announced++;

            editor.ChooseType("Sma");
            Assert.Equal("Sma", editor.ChosenType);
            Assert.True(editor.CanAdd);
            Assert.Equal(1, announced);

            // The same choice again is no change.
            editor.ChooseType("Sma");
            Assert.Equal(1, announced);

            editor.ChooseType(null);
            Assert.Null(editor.ChosenType);
            Assert.False(editor.CanAdd);
            Assert.Equal(2, announced);
        });
    }

    [Fact]
    public void A_name_the_picker_does_not_offer_is_no_choice()
    {
        OnTheSurface((editor, _) =>
        {
            foreach (string name in new[] { "FxpaRsi", "sma", "No such indicator", string.Empty })
            {
                editor.ChooseType(name);
                Assert.Null(editor.ChosenType);
                Assert.False(editor.CanAdd);
            }

            editor.ChooseType("Sma");
            editor.ChooseType("FxpaRsi");
            Assert.Null(editor.ChosenType);
        });
    }

    [Fact]
    public void The_add_adds_the_chosen_type_selects_it_and_spends_the_choice()
    {
        OnTheSurface((editor, session) =>
        {
            editor.ChooseType("Sma");
            int announced = 0;
            editor.Changed += _ => announced++;

            SessionIndicator? added = editor.AddChosen();

            Assert.NotNull(added);
            Assert.Same(added, Assert.Single(session.Indicators));
            Assert.Equal(IndicatorPicker.DisplayNameFor("Sma"), added!.Name);
            Assert.Same(added, editor.Selected);
            Assert.Null(editor.ChosenType);
            Assert.False(editor.CanAdd);
            Assert.Equal(1, announced);

            Assert.Null(editor.AddChosen());
            Assert.Single(session.Indicators);
        });
    }

    [Fact]
    public void Each_choice_adds_an_indicator_of_its_own()
    {
        OnTheSurface((editor, session) =>
        {
            editor.ChooseType("Sma");
            SessionIndicator? first = editor.AddChosen();
            editor.ChooseType("Sma");
            SessionIndicator? second = editor.AddChosen();

            Assert.Equal(2, session.Indicators.Count);
            Assert.NotSame(first!.Indicator, second!.Indicator);
            Assert.Same(second, editor.Selected);
        });
    }

    [Fact]
    public void With_no_session_bound_a_choice_adds_nothing()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var editor = new WorkspaceEditor(SessionCatalogue.Default());

            editor.ChooseType("Sma");

            Assert.Equal("Sma", editor.ChosenType);
            Assert.False(editor.CanAdd);
            Assert.Null(editor.AddChosen());
            Assert.Equal("Sma", editor.ChosenType);
        });
    }

    [Fact]
    public void The_choice_is_the_workspaces_and_stays_across_a_session_change()
    {
        OnTheSurface((editor, session) =>
        {
            editor.ChooseType("Sma");

            AnalysisSession other = editor.Bind(Symbol.EURUSD);

            Assert.NotSame(session, other);
            Assert.Equal("Sma", editor.ChosenType);
            Assert.True(editor.CanAdd);
        });
    }
}
