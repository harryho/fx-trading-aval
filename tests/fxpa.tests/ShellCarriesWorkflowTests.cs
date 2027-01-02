using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core.Logging;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The shell's smaller acts, worked through the window: a shut section
/// stays shut until the trader asks for what it holds; the menu bar is
/// reached by Alt and F10 and not by Tab; Help opens the log's folder;
/// a failure that happened is told no longer once read; and the
/// properties scroll by whole rows of one height.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class ShellCarriesWorkflowTests : IDisposable
{
    private readonly FactFolders _made = new();

    public void Dispose() => _made.Dispose();

    [Fact]
    public void A_shut_properties_section_stays_shut_on_a_click_and_a_double_click_on_an_indicator_opens_it()
    {
        WindowStage.Run("shell-shut-section", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, workspace, "Cci");
            SideSection properties = workspace.Sections[2];
            stage.Click(properties.Heading);
            Assert.False(properties.IsOpen);

            Control first = workspace.IndicatorList.ContainerFromIndex(0)!;
            stage.Click(first);
            Assert.Equal(0, workspace.Editor.SelectedIndex);
            Assert.False(properties.IsOpen, "a click opened the section the trader shut");

            stage.DoubleClick(workspace.IndicatorList.ContainerFromIndex(1)!);
            Assert.Equal(1, workspace.Editor.SelectedIndex);
            Assert.True(properties.IsOpen, "a double-click on the indicator did not open its properties");
            Assert.Equal("Commodity Channel Index", workspace.Editor.PropertiesSubject);
            stage.Shot("opened-by-double-click");
        });
    }

    [Fact]
    public void Tab_never_enters_the_menu_bar_and_F10_opens_it_and_Escape_leaves_nothing_marked()
    {
        WindowStage.Run("shell-menu-keys", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Menu menu = workspace.MenuBar;
            stage.Chart.Focus();
            for (int press = 0; press < 60; press++)
            {
                stage.Key(PhysicalKey.Tab);
                IInputElement? focused = TopLevel.GetTopLevel(stage.Window)!.FocusManager!.GetFocusedElement();
                Assert.False(
                    focused is Visual visual && (ReferenceEquals(visual, menu) || visual.FindAncestorOfType<Menu>() is not null),
                    $"Tab press {press + 1} put the keyboard in the menu bar, on {focused}");
            }

            Assert.DoesNotContain(menu.Items.OfType<MenuItem>(), item => item.IsSelected);

            // F10 and Alt take the keys to File, and Escape gives them back to the chart.
            MenuItem file = menu.Items.OfType<MenuItem>().First();
            foreach (PhysicalKey way in new[] { PhysicalKey.F10, PhysicalKey.AltLeft })
            {
                stage.Chart.Focus();
                stage.Key(way);
                Assert.True(menu.IsOpen && file.IsSelected && file.IsFocused, $"{way} did not take the keys to File");
                stage.Key(PhysicalKey.ArrowDown);
                Assert.True(file.IsSubMenuOpen, $"after {way}, the arrow did not open File");
                stage.Key(PhysicalKey.Escape);
                stage.Key(PhysicalKey.Escape);
                Assert.False(menu.IsOpen);
                Assert.DoesNotContain(menu.Items.OfType<MenuItem>(), item => item.IsSelected || item.IsSubMenuOpen || item.IsFocused);
                Assert.True(stage.Chart.IsFocused, $"after {way} and Escape, the keys are not the chart's");
            }

            stage.Shot("menu-left");
        });
    }

    [Fact]
    public void Help_shows_the_log_folder_and_where_it_cannot_the_diagnostics_say_where_the_log_is()
    {
        string folder = _made.Create("fxpa-logs-");
        using RunLog log = RunLog.Open(folder, () => new DateTime(2027, 1, 1, 9, 0, 0));
        WindowStage.Run("shell-log-folder", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            string? shown = null;
            workspace.ShowFolder = asked =>
            {
                shown = asked;
                return Task.FromResult(true);
            };

            // With no log kept there is no folder to show.
            stage.ChooseFromMenu("Help");
            MenuItem item = workspace.MenuBar.Items.OfType<MenuItem>().Last().Items.OfType<MenuItem>().First();
            Assert.Equal("Show _log folder", item.Header);
            Assert.False(item.IsEnabled);
            stage.Key(PhysicalKey.Escape);
            stage.Key(PhysicalKey.Escape);

            workspace.Log = log;
            stage.ChooseFromMenu("Help", "Show log folder");
            Assert.Equal(Path.GetDirectoryName(log.FilePath), shown);
            Assert.Null(workspace.DiagnosticsBox);

            workspace.ShowFolder = _ => Task.FromResult(false);
            stage.ChooseFromMenu("Help", "Show log folder");
            Assert.NotNull(workspace.DiagnosticsBox);
            workspace.DiagnosticsBox!.Close();
        });
    }

    [Fact]
    public void A_failure_that_happened_is_told_no_longer_once_read_and_a_history_that_failed_stays_told()
    {
        string folder = _made.Create("fxpa-csv-");
        string bad = Path.Combine(folder, "bad.csv");
        File.WriteAllLines(bad, new[] { "not,a,bar" });
        WindowStage.Run("shell-failure-read", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            workspace.PickBarsFile = () => Task.FromResult<string?>(bad);
            stage.Key(PhysicalKey.O, RawInputModifiers.Control);
            Assert.StartsWith("Failed file open: ", workspace.FailureText);
            stage.Click(workspace.FailureLine);
            Assert.NotNull(workspace.DiagnosticsBox);
            Assert.Contains("failed file open", workspace.DiagnosticsBox!.Lines, StringComparison.Ordinal);
            workspace.DiagnosticsBox.Close();
            stage.Settle();
            Assert.Equal(string.Empty, workspace.FailureText);

            stage.DoubleClick(workspace.Watchlist.RowOf("EURUSD")!);
            Assert.StartsWith("Failed data load: ", workspace.FailureText);
            stage.Click(workspace.FailureLine);
            workspace.DiagnosticsBox!.Close();
            stage.Settle();
            Assert.StartsWith("Failed data load: ", workspace.FailureText);
        });
    }

    [Fact]
    public void A_shot_carries_the_pointer_off_a_control_and_leaves_it_on_the_chart()
    {
        WindowStage.Run("shell-parked", stage =>
        {
            ToggleButton crosshair = stage.Workspace.CrosshairButton;
            stage.Move(stage.Centre(crosshair));
            Assert.True(crosshair.IsPointerOver);
            stage.Shot("off-the-button");
            Assert.False(crosshair.IsPointerOver, "the frame was taken with the pointer on a button");
            Assert.False(stage.Window.IsPointerOver);

            Point plot = stage.PanePlot(0).Center;
            stage.Move(plot);
            Assert.True(stage.Chart.IsPointerOver);
            stage.Shot("on-the-chart");
            Assert.True(stage.Chart.IsPointerOver, "the shot carried the pointer off the chart");
        });
    }

    [Fact]
    public void In_the_smallest_window_the_properties_scroll_by_whole_rows_of_one_height()
    {
        WindowStage.Run("shell-property-rows", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "MacdExt");
            stage.Settle();
            SideSection section = workspace.Sections[2];
            ScrollViewer rows = section.GetVisualDescendants().OfType<ScrollViewer>().First();
            Panel form = (Panel)rows.Content!;
            Control[] lines = form.Children.ToArray();
            Assert.True(lines.Length > 6, $"MACD with its MA types shows {lines.Length} properties");
            Assert.All(lines, line => Assert.Equal(lines[0].Bounds.Height, line.Bounds.Height, 3));
            Assert.True(rows.Extent.Height > rows.Viewport.Height, "the properties all fit: nothing to scroll");

            void NoRowIsCut(string when)
            {
                (int whole, int cut) = stage.RowsIn(rows, lines);
                Assert.True(whole >= 2 && cut == 0, $"{when}, the properties show {whole} whole rows and {cut} cut ones");
            }

            NoRowIsCut("as opened");
            double step = lines[0].Bounds.Height + lines[0].Margin.Top + lines[0].Margin.Bottom;
            double at = rows.Offset.Y;
            stage.Wheel(stage.Centre(rows), -1);
            Assert.Equal(at + step, rows.Offset.Y, 3);
            NoRowIsCut("a notch down");
            rows.Offset = new Vector(0, rows.Extent.Height);
            stage.Settle();
            NoRowIsCut("at the foot");
            stage.Shot("whole-rows");
        }, 800, 600);
    }
}
