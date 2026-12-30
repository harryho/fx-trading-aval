using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The side column as the trader works it in the window: the handle
/// beside the chart, the sections that shut, and the keys on both
/// handles.
/// </summary>
public class SideColumnWorkflowTests
{
    private static void OnThePlatform(string shots, Action<WindowStage> work, int width = 1280, int height = 760)
        => WindowStage.Run("side-" + shots, work, width, height);

    private static double ChartLeft(WindowStage stage) => stage.Left(stage.Chart);

    [Fact]
    public void The_handle_beside_the_chart_widens_the_side_column_and_a_double_click_takes_it_back()
    {
        OnThePlatform("handle", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            SideHandle handle = workspace.SideHandle;
            Assert.True(handle.CanMove);
            Assert.Equal(250, workspace.SideWidthShown);
            Assert.Equal(250, stage.Left(handle));
            Assert.Equal(5, handle.Bounds.Width);
            Assert.Equal(255, ChartLeft(stage));
            Assert.Equal(workspace.Chart.Bounds.Height, handle.Bounds.Height);
            double chartRight = stage.Right(stage.Chart);

            // A hundred to the right: the column is a hundred wider, the
            // chart starts a hundred later and still ends at the window's edge.
            Point at = stage.Centre(handle);
            stage.Drag(at, new Point(at.X + 100, at.Y));
            Assert.Equal(350, workspace.SideWidthShown);
            Assert.Equal(355, ChartLeft(stage));
            Assert.Equal(chartRight, stage.Right(stage.Chart));
            Assert.Equal(350, stage.Placed(workspace.Watchlist).Width);
            stage.Shot("a-hundred-wider");

            // The mouse does not leave the keys on the handle: an arrow
            // key after the drag moves nothing, and off the pointer the
            // bar is plain.
            Assert.True(stage.Chart.IsFocused, "the keys did not come back to the chart");
            stage.Key(PhysicalKey.ArrowRight);
            Assert.Equal(350, workspace.SideWidthShown);
            stage.Move(stage.Centre(stage.Chart));
            Assert.False(handle.IsHot, "the bar stays lit after it is let go");

            // Back past its own width: it stops there.
            at = stage.Centre(handle);
            stage.Drag(at, new Point(at.X - 300, at.Y));
            Assert.Equal(250, workspace.SideWidthShown);

            // As far right as the pointer goes: the chart keeps 545.
            at = stage.Centre(handle);
            stage.Drag(at, new Point(1270, at.Y));
            Assert.Equal(1280 - 5 - 545, workspace.SideWidthShown);
            Assert.Equal(545, stage.Chart.Bounds.Width);
            stage.Shot("widest");

            // A double-click is the column's own width again.
            at = stage.Centre(handle);
            stage.Window.MouseDown(at, MouseButton.Left);
            stage.Window.MouseUp(at, MouseButton.Left);
            stage.Window.MouseDown(at, MouseButton.Left);
            stage.Window.MouseUp(at, MouseButton.Left);
            stage.Settle();
            Assert.Equal(250, workspace.SideWidthShown);
            Assert.Equal(255, ChartLeft(stage));
            Assert.True(stage.Chart.IsFocused, "a double-click left the keys on the handle");
        });
    }

    [Fact]
    public void In_the_smallest_window_the_handle_has_nowhere_to_go_and_says_so()
    {
        OnThePlatform("handle-800", stage =>
        {
            SideHandle handle = stage.Workspace.SideHandle;
            Assert.False(handle.CanMove);
            Assert.Null(handle.Cursor);
            Assert.Equal("No room to widen the side column: make the window wider.", ToolTip.GetTip(handle));

            Point at = stage.Centre(handle);
            stage.Drag(at, new Point(at.X + 100, at.Y));
            Assert.Equal(250, stage.Workspace.SideWidthShown);
            Assert.Equal(545, stage.Chart.Bounds.Width);

            // A wider window gives it room, and a narrower one takes
            // the room back with the width the trader asked for kept.
            stage.Resize(1024, 640);
            Assert.True(handle.CanMove);
            at = stage.Centre(handle);
            stage.Drag(at, new Point(at.X + 150, at.Y));
            Assert.Equal(400, stage.Workspace.SideWidthShown);
            stage.Resize(900, 640);
            Assert.Equal(350, stage.Workspace.SideWidthShown);
            Assert.Equal(545, stage.Chart.Bounds.Width);
            stage.Resize(1024, 640);
            Assert.Equal(400, stage.Workspace.SideWidthShown);
        }, 800, 600);
    }

    [Fact]
    public void The_arrow_keys_move_a_handle_that_has_the_keyboard_and_Home_takes_it_back()
    {
        OnThePlatform("keys", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            SideHandle side = workspace.SideHandle;
            TabsHandle tabs = workspace.TabsHandle;
            Assert.True(side.Focusable);
            Assert.True(tabs.Focusable);

            // Tab from the chart comes round to the handle beside it.
            stage.Chart.Focus();
            stage.Move(stage.Centre(stage.Chart));
            int presses = 0;
            while (!side.IsFocused && presses < 60)
            {
                stage.Key(PhysicalKey.Tab);
                presses++;
            }

            Assert.True(side.IsFocused, "Tab does not reach the handle beside the chart");
            Assert.True(side.IsHot, "the handle with the keyboard is not lit");
            stage.Key(PhysicalKey.ArrowRight);
            stage.Key(PhysicalKey.ArrowRight);
            Assert.Equal(280, workspace.SideWidthShown);
            stage.Key(PhysicalKey.ArrowLeft);
            Assert.Equal(265, workspace.SideWidthShown);
            stage.Shot("side-by-keys");
            stage.Key(PhysicalKey.Home);
            Assert.Equal(250, workspace.SideWidthShown);
            stage.Key(PhysicalKey.ArrowLeft);
            Assert.Equal(250, workspace.SideWidthShown);

            // Tab goes on to the handle over the tabs.
            presses = 0;
            while (!tabs.IsFocused && presses < 60)
            {
                stage.Key(PhysicalKey.Tab);
                presses++;
            }

            Assert.True(tabs.IsFocused, "Tab does not reach the handle over the tabs");
            Assert.False(side.IsHot);
            Assert.True(tabs.IsHot);
            stage.Key(PhysicalKey.ArrowUp);
            stage.Key(PhysicalKey.ArrowUp);
            Assert.Equal(5, workspace.OrderRowsShown);
            stage.Key(PhysicalKey.ArrowDown);
            Assert.Equal(4, workspace.OrderRowsShown);
            stage.Shot("tabs-by-keys");
            stage.Key(PhysicalKey.Home);
            Assert.Equal(3, workspace.OrderRowsShown);
            stage.Key(PhysicalKey.ArrowDown);
            Assert.Equal(3, workspace.OrderRowsShown);
        });
    }

    [Fact]
    public void A_click_on_a_sections_heading_shuts_it_and_its_neighbours_take_the_room()
    {
        OnThePlatform("sections", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            SideSection watchlist = workspace.Sections[0];
            SideSection indicators = workspace.Sections[1];
            SideSection properties = workspace.Sections[2];
            Assert.All(workspace.Sections, section => Assert.True(section.IsOpen));
            Assert.Equal(new[] { "Watchlist", "Indicators", "Properties" }, workspace.Sections.Select(section => section.Title));

            // A list's heading says how many rows it holds, which a
            // short list's bar cannot; the properties are no list.
            Assert.Equal(
                new[] { $"WATCHLIST · {workspace.Watchlist.RowCount}", "INDICATORS · 0", "PROPERTIES" },
                workspace.Sections.Select(section => section.HeadingText));
            Assert.Equal(12, workspace.Watchlist.RowCount);
            Assert.All(workspace.Sections, section => Assert.Equal(
                section.HeadingText,
                section.Heading.GetVisualDescendants().OfType<TextBlock>().Single().Text));
            Assert.Equal("Click to hide the watchlist.", ToolTip.GetTip(watchlist.Heading));
            double indicatorsTop = stage.Top(indicators.Heading);

            stage.Click(watchlist.Heading);
            Assert.False(watchlist.IsOpen);
            Assert.False(workspace.Watchlist.IsEffectivelyVisible);
            Assert.Equal("Click to show the watchlist.", ToolTip.GetTip(watchlist.Heading));

            // The indicators' heading stands right under the watchlist's.
            Assert.Equal(stage.Bottom(watchlist.Heading), stage.Top(indicators.Heading), 1);
            Assert.True(stage.Top(indicators.Heading) < indicatorsTop - 100);
            stage.Shot("watchlist-shut");

            stage.Click(properties.Heading);
            stage.Click(indicators.Heading);
            Assert.All(workspace.Sections, section => Assert.False(section.IsOpen));
            Assert.Equal(stage.Bottom(indicators.Heading), stage.Top(properties.Heading), 1);
            stage.Shot("all-shut");

            // Enter and Space on a heading that has the keyboard.
            Assert.True(watchlist.Heading.Focus(NavigationMethod.Tab));
            stage.Key(PhysicalKey.Enter);
            Assert.True(watchlist.IsOpen);
            Assert.True(workspace.Watchlist.IsEffectivelyVisible);
            stage.Key(PhysicalKey.Space);
            Assert.False(watchlist.IsOpen);
            stage.Key(PhysicalKey.Space);
            Assert.True(watchlist.IsOpen);

            stage.Click(indicators.Heading);
            stage.Click(properties.Heading);
            Assert.All(workspace.Sections, section => Assert.True(section.IsOpen));
            Assert.Equal(indicatorsTop, stage.Top(indicators.Heading), 1);
        });
    }

    [Fact]
    public void In_the_smallest_window_the_charted_symbol_stays_whole_in_sight_and_a_shut_watchlist_gives_the_settings_its_room()
    {
        OnThePlatform("small", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            foreach (string type in new[] { "Rsi", "Adx", "Sma", "Cci", "MacdExt" })
            {
                IndicatorPickerDriver.Add(stage.Window, workspace, type);
            }

            stage.Settle();
            Assert.Equal(5, workspace.Editor.IndicatorNames.Count);

            // The pound is the third symbol of twelve: the
            // list has given way to the indicators, and the pound's row
            // is whole inside what is left of it.
            Control row = workspace.Watchlist.RowOf("GBPUSD")!;
            ScrollViewer rows = workspace.Watchlist.GetVisualDescendants().OfType<ScrollViewer>().First();
            Rect list = stage.Placed(rows);
            Rect pound = stage.Placed(row);
            Assert.True(
                pound.Y >= list.Y - 0.5 && pound.Bottom <= list.Bottom + 0.5,
                $"the charted symbol's row at {pound} is not whole inside the list at {list}");
            stage.Shot("five-indicators");

            // MACDEXT is selected, the last added: its settings scroll in
            // what the column has left. With the watchlist shut they
            // have its room as well.
            var scroller = (ScrollViewer)workspace.PropertyRows.Parent!.Parent!;
            double before = scroller.Viewport.Height;
            Assert.True(scroller.Extent.Height > before + 1, "the settings already fit: the fact has nothing to show");

            stage.Click(workspace.Sections[0].Heading);
            double after = scroller.Viewport.Height;
            Assert.True(after >= before + 30, $"the settings had {before} and have {after} with the watchlist shut");
            stage.Shot("watchlist-shut");

            // The list of indicators took the first of that room back.
            // Shut as well, it leaves the settings all the column has.
            stage.Click(workspace.Sections[1].Heading);
            double most = scroller.Viewport.Height;
            Assert.True(most >= before + 180, $"the settings had {before} and have {most} with both sections shut");
            stage.Shot("settings-alone");

            // Opened again, the pound's row is still whole in sight.
            stage.Click(workspace.Sections[1].Heading);
            stage.Click(workspace.Sections[0].Heading);
            list = stage.Placed(rows);
            pound = stage.Placed(row);
            Assert.True(
                pound.Y >= list.Y - 0.5 && pound.Bottom <= list.Bottom + 0.5,
                $"opened again, the charted symbol's row at {pound} is not whole inside the list at {list}");
        }, 800, 600);
    }

    [Fact]
    public void In_the_smallest_window_a_list_of_the_side_column_shows_whole_rows_only_however_it_is_moved()
    {
        OnThePlatform("whole-rows", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            foreach (string type in new[] { "Rsi", "Adx", "Sma", "Cci", "MacdExt" })
            {
                IndicatorPickerDriver.Add(stage.Window, workspace, type);
            }

            stage.Settle();
            Assert.Equal(new[] { "WATCHLIST · 12", "INDICATORS · 5", "PROPERTIES" }, workspace.Sections.Select(section => section.HeadingText));
            ListBox indicators = workspace.IndicatorList;
            ScrollViewer symbolRows = workspace.Watchlist.GetVisualDescendants().OfType<ScrollViewer>().First();
            ScrollViewer indicatorRows = indicators.GetVisualDescendants().OfType<ScrollViewer>().First();
            IEnumerable<Control> Symbols() => Enumerable.Range(0, workspace.Watchlist.RowCount).Select(row => workspace.Watchlist.RowOf(workspace.Watchlist.RowCells(row)[0])!);
            IEnumerable<Control> Indicators() => indicators.GetRealizedContainers().Where(row => row.IsVisible);

            void NoRowIsCut(string when)
            {
                (int whole, int cut) = stage.RowsIn(symbolRows, Symbols());
                Assert.True(whole >= 2 && cut == 0, $"{when}, the watchlist shows {whole} whole rows and {cut} cut ones");
                (whole, cut) = stage.RowsIn(indicatorRows, Indicators());
                Assert.True(whole >= 2 && cut == 0, $"{when}, the indicator list shows {whole} whole rows and {cut} cut ones");
            }

            NoRowIsCut("as opened");
            Control pound = workspace.Watchlist.RowOf("GBPUSD")!;
            Assert.True(stage.RowsIn(symbolRows, new[] { pound }).Whole == 1, "the charted symbol's row is not whole in sight");

            // A notch of the wheel is one row, in either list.
            double row = pound.Bounds.Height;
            double at = symbolRows.Offset.Y;
            stage.Wheel(stage.Centre(symbolRows), -1);
            Assert.Equal(at + row, symbolRows.Offset.Y, 3);
            NoRowIsCut("a notch down the watchlist");
            stage.Wheel(stage.Centre(symbolRows), 1);
            Assert.Equal(at, symbolRows.Offset.Y, 3);

            double indicatorsAt = indicatorRows.Offset.Y;
            stage.Wheel(stage.Centre(indicatorRows), 1);
            Assert.Equal(indicatorsAt - Indicators().First().Bounds.Height, indicatorRows.Offset.Y, 3);
            NoRowIsCut("a notch up the indicators");

            // Each list's bar is a slim one with no arrows, and its
            // thumb is on the screen in the muted ink, so the trader
            // sees that the list goes on and how far down it stands.
            foreach ((string list, ScrollViewer rows) in new[] { ("watchlist", symbolRows), ("indicator list", indicatorRows) })
            {
                ScrollBar slim = rows.GetVisualDescendants().OfType<ScrollBar>().Single(found => found.IsEffectivelyVisible);
                Assert.Equal(10, slim.Bounds.Width);
                Assert.True(stage.IsOnTheWindow(slim), $"the {list}'s bar is off the window");
                Assert.DoesNotContain(
                    slim.GetVisualDescendants().OfType<RepeatButton>(),
                    arrow => arrow.Name is "PART_LineUpButton" or "PART_LineDownButton" && arrow.IsEffectivelyVisible);
                Thumb slimThumb = slim.GetVisualDescendants().OfType<Thumb>().Single();
                Assert.True(slimThumb.IsEffectivelyVisible, $"the {list}'s bar has no thumb in the smallest window");
                Rect thumbAt = stage.Placed(slimThumb);
                Rect barAt = stage.Placed(slim);
                Assert.Equal(6, thumbAt.Width);
                Assert.True(thumbAt.Height >= 12, $"the {list}'s thumb is {thumbAt.Height} high");
                Assert.True(
                    thumbAt.Y >= barAt.Y - 0.5 && thumbAt.Bottom <= barAt.Bottom + 0.5 && thumbAt.Height < barAt.Height,
                    $"the {list}'s thumb at {thumbAt} is not inside its bar at {barAt}");
                Assert.True(
                    stage.Pixels(thumbAt, "#666666") > thumbAt.Width * thumbAt.Height * 0.5,
                    $"the {list}'s thumb is not painted in the muted ink");
            }

            // A press on the bar under its thumb moves the watchlist by
            // the rows in sight, and one over it brings them back.
            ScrollBar bar = symbolRows.GetVisualDescendants().OfType<ScrollBar>().Single(found => found.IsEffectivelyVisible);
            double middle = stage.Left(bar) + (bar.Bounds.Width / 2);
            int inSight = stage.RowsIn(symbolRows, Symbols()).Whole;
            stage.Click(new Point(middle, stage.Bottom(bar) - 3));
            Assert.Equal(at + (inSight * row), symbolRows.Offset.Y, 3);
            NoRowIsCut("the watchlist's bar pressed under its thumb");
            stage.Click(new Point(middle, stage.Top(bar) + 2));
            Assert.Equal(at, symbolRows.Offset.Y, 3);
            NoRowIsCut("the watchlist's bar pressed over its thumb");

            // The keys walk the indicators a row at a time.
            stage.Click(Indicators().First());
            foreach (PhysicalKey key in new[] { PhysicalKey.ArrowDown, PhysicalKey.ArrowDown, PhysicalKey.ArrowUp, PhysicalKey.ArrowUp, PhysicalKey.ArrowUp, PhysicalKey.End, PhysicalKey.Home })
            {
                stage.Key(key);
                NoRowIsCut($"after {key} in the indicator list");
            }

            stage.Shot("moved");

            // A window a few pixels higher at a time gives a list a
            // row when it has the room for a whole one, and not before.
            for (int height = 603; height <= 660; height += 3)
            {
                stage.Resize(800, height);
                NoRowIsCut($"in a window {height} high");
            }

            stage.Shot("higher");

            // The rows follow the indicators' thumb while it is held, two
            // pixels of the hand at a time, and come to rest on a row's
            // top when it is let go: the nearer one.
            stage.Resize(800, 760);
            stage.Key(PhysicalKey.Home);
            Assert.Equal(0, indicatorRows.Offset.Y);
            ScrollBar rowsBar = indicatorRows.GetVisualDescendants().OfType<ScrollBar>().Single(found => found.IsEffectivelyVisible);
            Thumb thumb = rowsBar.GetVisualDescendants().OfType<Thumb>().Single(found => found.IsEffectivelyVisible);
            double rowHigh = Indicators().First().Bounds.Height;
            double handPerRow = rowHigh * (rowsBar.Bounds.Height - thumb.Bounds.Height) / (indicatorRows.Extent.Height - indicatorRows.Viewport.Height);
            Assert.True(handPerRow >= 8, $"a row is {handPerRow:0.0} pixels of the thumb's way: too few to hold it between two rows");

            void Hold(double share, Action whileHeld)
            {
                Point grip = stage.Centre(thumb);
                stage.Move(grip);
                stage.Window.MouseDown(grip, MouseButton.Left);
                int hand = (int)Math.Round(handPerRow * share);
                for (int pixels = 2; pixels < hand; pixels += 2)
                {
                    stage.Move(new Point(grip.X, grip.Y + pixels));
                }

                stage.Move(new Point(grip.X, grip.Y + hand));
                whileHeld();
                stage.Window.MouseUp(new Point(grip.X, grip.Y + hand), MouseButton.Left);
                stage.Settle();
            }

            Hold(0.3, () => Assert.InRange(indicatorRows.Offset.Y, rowHigh * 0.15, rowHigh * 0.45));
            Assert.Equal(0, indicatorRows.Offset.Y);
            NoRowIsCut("the indicators' bar let go a little way down");

            Hold(0.8, () => Assert.InRange(indicatorRows.Offset.Y, rowHigh * 0.6, rowHigh * 0.95));
            Assert.Equal(rowHigh, indicatorRows.Offset.Y, 3);
            NoRowIsCut("the indicators' bar let go most of the way down");
        }, 800, 600);
    }
}
