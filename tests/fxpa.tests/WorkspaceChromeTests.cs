using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace fxpa.tests;

/// <summary>
/// The workspace's menu bar, tool row, side column, pane titles and
/// status bar as a trader works them: every step is a click, a pointer
/// move or a key delivered to the shown window on the bundled history,
/// and what is read back is what the trader would then see.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class WorkspaceChromeTests
{
    private sealed class Stage
    {
        private readonly string _shots;
        private int _shot;

        public Stage(Window window, WorkspaceControl workspace, AnalysisSession session, string shots)
        {
            Window = window;
            Workspace = workspace;
            Session = session;
            _shots = shots;
        }

        public Window Window { get; }

        public WorkspaceControl Workspace { get; }

        public AnalysisSession Session { get; }

        public FxpaChart Chart => Workspace.Chart;

        public Point Centre(Control control)
            => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

        public void DoubleClick(Point at) => WindowStage.DoubleClick(Window, at);

        public void DoubleClick(Control control) => DoubleClick(Centre(control));

        public Rect Placed(Control control)
            => new(control.TranslatePoint(new Point(0, 0), Window)!.Value, control.Bounds.Size);

        /// <summary>A window point from a point of the chart.</summary>
        public Point OnChart(float x, float y)
        {
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            return new Point(Math.Round(origin.X + x), Math.Round(origin.Y + y));
        }

        /// <summary>A window point inside the price plot, by fractions of its size.</summary>
        public Point InPlot(double across, double down)
        {
            PixelRect plot = Session.View.PlotArea;
            return OnChart((float)(plot.X + plot.Width * across), (float)(plot.Y + plot.Height * down));
        }

        public void Move(Point to)
        {
            Window.MouseMove(to);
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(Point at)
        {
            Move(at);
            Window.MouseDown(at, MouseButton.Left);
            Window.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(Control control) => Click(Centre(control));

        public void Key(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.KeyPressQwerty(key, modifiers);
            Window.KeyReleaseQwerty(key, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>
        /// The item of a menu by its wording, without the mark of its
        /// access key.
        /// </summary>
        public static MenuItem Item(ItemsControl parent, string header)
        {
            MenuItem? item = parent.Items.OfType<MenuItem>()
                .FirstOrDefault(entry => (entry.Header as string)?.Replace("_", string.Empty) == header);
            Assert.True(item is not null, $"the menu has no item '{header}'");
            return item!;
        }

        /// <summary>
        /// Opens a menu of the bar by a click on it and answers it, its
        /// items on screen.
        /// </summary>
        public MenuItem OpenMenu(string header)
        {
            MenuItem menu = Item(Workspace.MenuBar, header);
            Click(menu);
            Assert.True(menu.IsSubMenuOpen, $"a click on {header} did not open it");
            return menu;
        }

        /// <summary>
        /// Walks the menu bar by clicks: the menu, then each item on the
        /// way down to the last one named.
        /// </summary>
        public void ChooseFromMenu(params string[] path)
        {
            MenuItem item = OpenMenu(path[0]);
            for (int i = 1; i < path.Length; i++)
            {
                item = Item(item, path[i]);
                Assert.True(item.IsEffectivelyEnabled, $"'{path[i]}' is not live");
                Click(item);
            }
        }

        public DrawingKind? Pressed
        {
            get
            {
                DrawingKind[] pressed = DrawingKinds.All
                    .Where(kind => Workspace.ToolButton(kind).IsChecked == true)
                    .ToArray();
                Assert.True(
                    pressed.Length + (Workspace.CursorButton.IsChecked == true ? 1 : 0) == 1,
                    "exactly one button of the tool row is pressed in at any time");
                return pressed.Length == 0 ? null : pressed[0];
            }
        }

        /// <summary>The price pane's title as the chart last painted it.</summary>
        public string PriceTitle()
        {
            Painted();
            return Chart.Surface!.Panes[0].Title!.Text;
        }

        public PaneSurface IndicatorPane(int index)
        {
            Painted();
            return Chart.Surface!.Panes.Where(pane => pane.CloseBox is not null).ElementAt(index);
        }

        public void Painted()
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap? frame = Window.CaptureRenderedFrame();
            Assert.NotNull(frame);
        }

        /// <summary>
        /// How many pixels of an area of the window's frame differ from
        /// the area's top-left one.
        /// </summary>
        public int Inked(Rect area)
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap? frame = Window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using Avalonia.Platform.ILockedFramebuffer pixels = frame!.Lock();
            int Pixel(int x, int y)
                => System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, (y * pixels.RowBytes) + (x * 4));

            int ground = Pixel((int)area.X, (int)area.Y);
            int inked = 0;
            for (int y = (int)area.Y; y < (int)area.Bottom; y++)
            {
                for (int x = (int)area.X; x < (int)area.Right; x++)
                {
                    inked += Pixel(x, y) == ground ? 0 : 1;
                }
            }

            return inked;
        }

        /// <summary>
        /// Runs the platform's own render pass and saves the frame the
        /// window - or a dialog over it - then shows, when pictures are
        /// asked for.
        /// </summary>
        public void Shot(string step, Window? of = null)
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap? frame = (of ?? Window).CaptureRenderedFrame();
            Assert.NotNull(frame);

            string? folder = Environment.GetEnvironmentVariable("FXPA_WORKFLOW_SHOTS");
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            Directory.CreateDirectory(folder);
            _shot++;
            frame!.Save(Path.Combine(folder, $"{_shots}-{_shot:00}-{step}.png"));
        }
    }

    private static void OnThePlatform(string shots, Action<Stage> work, int width = 1024, int height = 640, string? dataRoot = null)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl(dataRoot);
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);

            var window = new Window { Width = width, Height = height, Content = workspace };
            window.Show();
            try
            {
                var stage = new Stage(window, workspace, session, shots);
                stage.Painted();
                work(stage);
            }
            finally
            {
                workspace.IndicatorPickerDialog?.Close();
                workspace.AboutBox?.Close();
                workspace.DiagnosticsBox?.Close();
                window.Close();
            }
        });
    }

    private static string Price(double value) => value.ToString(AppConst.MessageFormatFor(Symbol.GBPUSD), System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1024, 640)]
    [InlineData(1920, 1040)]
    public void The_window_is_laid_out_in_bands_with_the_chart_the_largest_part_of_it(int width, int height)
    {
        OnThePlatform($"open-{width}x{height}", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Rect menu = stage.Placed(workspace.MenuBar);
            Rect cursor = stage.Placed(workspace.CursorButton);
            Rect chart = stage.Placed(workspace.Chart);
            Rect watchlist = stage.Placed(workspace.Watchlist);
            Rect orders = stage.Placed(workspace.OrdersPanel);
            Rect window = new(0, 0, stage.Window.ClientSize.Width, stage.Window.ClientSize.Height);

            // From the top: the menu bar, the tool row, the chart beside
            // the side column, the tabs.
            Assert.Equal(0, menu.Y);
            Assert.True(cursor.Y >= menu.Bottom, "the tool row is not under the menu bar");
            Assert.True(chart.Y >= cursor.Bottom, "the chart is not under the tool row");
            Assert.True(orders.Y >= chart.Bottom, "the tabs are not under the chart");
            Assert.True(watchlist.Right <= chart.X, "the side column is not left of the chart");
            Assert.True(watchlist.Y >= cursor.Bottom, "the side column is not under the tool row");

            // The tool row is one line at any size the trader can make
            // the window. Where that is too narrow for every tool, the
            // zooms and the indicators' button have left the row for
            // the menu its last button opens; in a window with room for
            // all of them that button is not shown.
            var row = new List<Control>
            {
                workspace.SessionChooser, workspace.PeriodChooser, workspace.CursorButton, workspace.CrosshairButton,
                workspace.ZoomInButton, workspace.ZoomOutButton, workspace.FitButton, workspace.IndicatorsButton,
                workspace.ReplayPlayButton, workspace.ReplayStepButton, workspace.ReplayStopButton,
                workspace.ReplaySpeedChooser, workspace.MoreToolsButton,
            };
            row.AddRange(DrawingKinds.All.Select(kind => (Control)workspace.ToolButton(kind)));
            Assert.Equal(
                width < 1024
                    ? new Control[]
                    {
                        workspace.ZoomInButton, workspace.ZoomOutButton, workspace.FitButton, workspace.IndicatorsButton,
                    }
                    : new Control[] { workspace.MoreToolsButton },
                row.Where(control => !control.IsVisible));
            double left = -1;
            foreach (Control control in row.Where(control => control.IsVisible).OrderBy(control => stage.Placed(control).X))
            {
                Rect placed = stage.Placed(control);
                Assert.True(window.Contains(placed), $"{control.GetType().Name} at {placed} is not inside the window");
                Assert.True(placed.Height >= 24 && placed.Width >= 24, $"a control of the tool row is {placed.Size}");
                Assert.True(
                    Math.Abs(placed.Center.Y - cursor.Center.Y) < 1,
                    $"a control of the tool row is on a line of its own at {width} wide");
                Assert.True(placed.X >= left, "two controls of the tool row overlap");
                left = placed.Right;
            }

            // The chart is the largest part of the window: more than two
            // thirds of its width and more than half its height.
            Assert.True(window.Contains(chart), $"the chart at {chart} is not inside the window");
            Assert.True(chart.Width >= width * 2 / 3, $"the chart is {chart.Width} wide of {width}");
            Assert.True(chart.Height > height / 2, $"the chart is {chart.Height} high of {height}");

            // The status bar is the last band, and nothing is under it.
            Assert.Equal("GBPUSD · M1 · 3,300 bars", workspace.SummaryText);
            Assert.Equal(string.Empty, workspace.FailureText);
            Assert.NotEqual(string.Empty, workspace.HintText);
            stage.Shot("opened");
        }, width, height);
    }

    [Fact]
    public void In_a_narrow_window_the_tools_that_left_the_row_are_run_from_the_menu_at_its_end()
    {
        OnThePlatform("more-tools", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            AnalysisSession session = stage.Session;
            Button more = workspace.MoreToolsButton;
            var menu = Assert.IsType<MenuFlyout>(more.Flyout);
            var zooms = new Control[] { workspace.ZoomInButton, workspace.ZoomOutButton, workspace.FitButton };

            string[] Offered() => menu.Items.OfType<MenuItem>().Where(item => item.IsVisible)
                .Select(item => ((string)item.Header!).Replace("_", string.Empty)).ToArray();

            void Choose(string header)
            {
                stage.Click(more);
                Assert.True(menu.IsOpen, "a click on the row's last button did not open its menu");
                MenuItem item = menu.Items.OfType<MenuItem>()
                    .Single(entry => ((string)entry.Header!).Replace("_", string.Empty) == header);
                Assert.True(item.IsEffectivelyVisible && item.IsEffectivelyEnabled, $"'{header}' cannot be chosen");
                stage.Click(item);
                Assert.False(menu.IsOpen, $"the menu stayed open after '{header}'");
            }

            // The smallest window: the indicators' button and the zooms
            // are in the menu, and the row's last button says so.
            Assert.True(more.IsVisible);
            Assert.All(zooms, zoom => Assert.False(zoom.IsVisible));
            Assert.False(workspace.IndicatorsButton.IsVisible);
            Assert.Equal(new[] { "Indicators…", "Zoom In", "Zoom Out", "Fit screen" }, Offered());
            Assert.StartsWith("More tools", ToolTip.GetTip(more) as string);
            Assert.True(stage.Placed(more).X >= stage.Placed(workspace.ReplaySpeedChooser).Right);
            stage.Click(more);
            Assert.True(menu.IsOpen);
            stage.Shot("menu");
            stage.Click(more);

            float fitted = session.View.ViewZoom;
            Choose("Zoom In");
            Assert.Equal(fitted * 2, session.View.ViewZoom, 3);
            Choose("Zoom In");
            Assert.Equal(fitted * 4, session.View.ViewZoom, 3);
            Choose("Zoom Out");
            Assert.Equal(fitted * 2, session.View.ViewZoom, 3);
            Choose("Fit screen");
            Assert.Equal(fitted, session.View.ViewZoom, 3);

            Choose("Indicators…");
            Assert.NotNull(workspace.IndicatorPickerDialog);
            workspace.IndicatorPickerDialog!.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.Null(workspace.IndicatorPickerDialog);

            // A little wider and the zooms are back on the row; the
            // indicators' button is the first to leave and the last
            // to return.
            stage.Window.Width = 900;
            stage.Painted();
            Assert.All(zooms, zoom => Assert.True(zoom.IsVisible));
            Assert.False(workspace.IndicatorsButton.IsVisible);
            Assert.True(more.IsVisible);
            Assert.Equal(new[] { "Indicators…" }, Offered());
            Assert.Equal(stage.Centre(workspace.CursorButton).Y, stage.Centre(workspace.ReplaySpeedChooser).Y, 1);
            stage.Shot("900-wide");

            // With room for every tool the button has nothing to offer
            // and is gone.
            stage.Window.Width = 1024;
            stage.Painted();
            Assert.True(workspace.IndicatorsButton.IsVisible);
            Assert.All(zooms, zoom => Assert.True(zoom.IsVisible));
            Assert.False(more.IsVisible);
            Assert.Empty(Offered());
            float wide = session.View.ViewZoom;
            stage.Click(workspace.ZoomInButton);
            Assert.Equal(wide * 2, session.View.ViewZoom, 3);
            stage.Click(workspace.FitButton);

            // And narrow again they leave as they did.
            stage.Window.Width = 800;
            stage.Painted();
            Assert.True(more.IsVisible);
            Assert.Equal(new[] { "Indicators…", "Zoom In", "Zoom Out", "Fit screen" }, Offered());
            Assert.Equal(stage.Centre(workspace.CursorButton).Y, stage.Centre(workspace.ReplaySpeedChooser).Y, 1);
            Assert.True(stage.Placed(more).Right <= 800);
        }, 800, 600);
    }

    [Fact]
    public void The_side_columns_sections_stand_clear_of_each_other_as_indicators_come_and_go_in_the_smallest_window()
    {
        OnThePlatform("side-column", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Rect column = new(0, stage.Placed(workspace.Chart).Y, stage.Placed(workspace.Chart).X, workspace.Chart.Bounds.Height);

            void AssertStacked(string when)
            {
                // A hit is tested against the frame last shown.
                stage.Painted();
                Rect watchlist = stage.Placed(workspace.Watchlist);
                Rect add = stage.Placed(workspace.AddButton);
                var scroller = (ScrollViewer)workspace.PropertyRows.Parent!;
                Rect properties = stage.Placed(scroller);
                Assert.True(watchlist.Bottom <= add.Y, $"{when}: the watchlist runs under the indicators");
                Assert.True(add.Bottom <= properties.Y, $"{when}: the indicators run under the properties");
                Assert.True(column.Contains(add), $"{when}: Add indicator at {add} is outside the column {column}");
                Assert.True(watchlist.Height >= 100, $"{when}: the watchlist is left {watchlist.Height} high");

                // The properties show all they hold, or scroll it in a
                // height that still shows two of them.
                double shown = column.Bottom - properties.Y;
                Control? first = workspace.PropertyRows.Children.FirstOrDefault();
                double row = first is null ? 0 : first.Bounds.Height + first.Margin.Top + first.Margin.Bottom;
                Assert.True(
                    shown >= Math.Min(2 * row, scroller.Extent.Height),
                    $"{when}: the properties are left {shown} high for {scroller.Extent.Height}, in rows of {row}");

                // Each control is the one a click on it lands on.
                var hit = (Visual)stage.Window.InputHitTest(add.Center)!;
                Assert.True(
                    hit.FindAncestorOfType<Button>(includeSelf: true) == workspace.AddButton,
                    $"{when}: a {hit.GetType().Name} lies over Add indicator");
            }

            AssertStacked("on opening");
            foreach (string type in new[] { "Rsi", "MACD", "Adx", "Sma", "Cci" })
            {
                IndicatorPickerDriver.Add(stage.Window, workspace, type);
                AssertStacked($"with {workspace.Editor.IndicatorNames.Count} indicators");
            }

            stage.Shot("five-indicators");
            while (workspace.Editor.IndicatorNames.Count > 0)
            {
                workspace.Editor.RemoveAt(0);
                AssertStacked($"back to {workspace.Editor.IndicatorNames.Count} indicators");
            }
        }, (int)TraderWindow.SmallestWidth, (int)TraderWindow.SmallestHeight);
    }

    [Fact]
    public void Each_button_of_the_tool_row_says_what_it_is_and_which_keys_do_the_same()
    {
        OnThePlatform("tips", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            string Tip(Control control) => ToolTip.GetTip(control) as string ?? string.Empty;

            Assert.StartsWith("Cursor (Esc)", Tip(workspace.CursorButton));
            Assert.StartsWith("Crosshair", Tip(workspace.CrosshairButton));
            Assert.Equal("Zoom In (Ctrl++)", Tip(workspace.ZoomInButton));
            Assert.Equal("Zoom Out (Ctrl+-)", Tip(workspace.ZoomOutButton));
            Assert.Equal("Fit screen (Ctrl+0)", Tip(workspace.FitButton));
            Assert.StartsWith("Add an indicator", Tip(workspace.IndicatorsButton));
            Assert.Equal("Symbol", Tip(workspace.SessionChooser));
            Assert.Equal("Period", Tip(workspace.PeriodChooser));

            string[] names =
            {
                "Draw Line Segment", "Draw Line", "Draw Horizontal Line", "Draw Vertical Line",
                "Fibonacci Retracement", "Text",
            };
            int digit = 1;
            foreach (DrawingKind kind in DrawingKinds.All)
            {
                string tip = Tip(workspace.ToolButton(kind));
                Assert.StartsWith($"{names[digit - 1]} (Alt+{digit}): ", tip);
                Assert.Contains("Esc", tip);
                digit++;
            }

            // Every button of the row carries a drawn icon, not a word.
            foreach (Button button in new Button[]
                     {
                         workspace.CursorButton, workspace.CrosshairButton, workspace.ZoomInButton,
                         workspace.ZoomOutButton, workspace.FitButton, workspace.ToolButton(DrawingKind.Text),
                     })
            {
                Assert.IsNotType<string>(button.Content);
                Assert.NotNull(button.Content);
            }
        });
    }

    [Fact]
    public void Zoom_in_from_the_chart_menu_from_its_button_and_from_its_keys_each_doubles_the_zoom_and_fit_takes_it_back()
    {
        OnThePlatform("zoom", stage =>
        {
            ChartViewState view = stage.Session.View;
            float fitted = view.ViewZoom;

            stage.ChooseFromMenu("Chart", "Zoom In");
            Assert.Equal(fitted * 2f, view.ViewZoom, 5);

            stage.Click(stage.Workspace.ZoomInButton);
            Assert.Equal(fitted * 4f, view.ViewZoom, 5);

            stage.Key(PhysicalKey.Equal, RawInputModifiers.Control);
            Assert.Equal(fitted * 8f, view.ViewZoom, 5);

            stage.Key(PhysicalKey.Minus, RawInputModifiers.Control);
            Assert.Equal(fitted * 4f, view.ViewZoom, 5);

            stage.Click(stage.Workspace.ZoomOutButton);
            Assert.Equal(fitted * 2f, view.ViewZoom, 5);

            stage.ChooseFromMenu("Chart", "Zoom Out");
            Assert.Equal(fitted, view.ViewZoom, 5);

            stage.Click(stage.Workspace.ZoomInButton);
            stage.Key(PhysicalKey.Digit0, RawInputModifiers.Control);
            Assert.Equal(fitted, view.ViewZoom, 5);

            stage.Click(stage.Workspace.ZoomInButton);
            stage.Click(stage.Workspace.FitButton);
            Assert.Equal(fitted, view.ViewZoom, 5);

            stage.Click(stage.Workspace.ZoomInButton);
            stage.ChooseFromMenu("Chart", "Fit screen");
            Assert.Equal(fitted, view.ViewZoom, 5);
        });
    }

    [Fact]
    public void A_scheme_chosen_from_the_view_menu_is_the_charts_and_is_the_one_ticked()
    {
        OnThePlatform("scheme", stage =>
        {
            AppearanceScheme before = stage.Session.View.Scheme;
            AppearanceScheme chosen = before == AppearanceScheme.Light ? AppearanceScheme.Dark : AppearanceScheme.Light;
            string wording = ReadoutText.Words(chosen.ToString());

            MenuItem view = stage.OpenMenu("View");
            stage.Shot("menu-view");
            MenuItem scheme = Stage.Item(view, "Scheme");
            stage.Click(scheme);
            Assert.True(scheme.IsSubMenuOpen, "a click on Scheme did not open its list");
            stage.Shot("menu-view-scheme");

            // Every scheme of the source's list but its no-op member.
            Assert.Equal(
                Enum.GetNames<AppearanceScheme>().Where(name => name != nameof(AppearanceScheme.Custom))
                    .Select(ReadoutText.Words),
                scheme.Items.OfType<MenuItem>().Select(item => item.Header as string));
            Assert.True(Stage.Item(scheme, ReadoutText.Words(before.ToString())).IsChecked);

            stage.Click(Stage.Item(scheme, wording));

            Assert.Equal(chosen, stage.Session.View.Scheme);
            Assert.True(Stage.Item(scheme, wording).IsChecked);
            Assert.Single(scheme.Items.OfType<MenuItem>(), item => item.IsChecked);
            Assert.Contains("scheme: " + chosen, stage.Workspace.DiagnosticsText);
            stage.Shot("scheme-chosen");
        });
    }

    [Fact]
    public void A_tool_chosen_from_the_tools_menu_is_armed_as_its_button_and_the_status_bar_show()
    {
        OnThePlatform("tools-menu", stage =>
        {
            MenuItem tools = stage.OpenMenu("Tools");
            stage.Shot("menu-tools");
            Assert.True(Stage.Item(tools, "Cursor").IsChecked);
            Assert.False(Stage.Item(tools, "Delete selected").IsEffectivelyEnabled);
            stage.Click(Stage.Item(tools, DrawingKinds.Name(DrawingKind.HorizontalLine)));

            Assert.Equal(DrawingKind.HorizontalLine, stage.Session.Drawings.ArmedTool);
            Assert.Equal(DrawingKind.HorizontalLine, stage.Pressed);
            Assert.StartsWith(DrawingKinds.Name(DrawingKind.HorizontalLine) + ": click", stage.Workspace.HintText);
            Assert.True(Stage.Item(tools, DrawingKinds.Name(DrawingKind.HorizontalLine)).IsChecked);
            Assert.False(Stage.Item(tools, "Cursor").IsChecked);
            stage.Move(stage.InPlot(0.5, 0.4));
            stage.Shot("tool-armed");

            // The level is placed by the next click on the plot.
            stage.Click(stage.InPlot(0.5, 0.4));
            Assert.Equal(1, stage.Session.Drawings.Count);
            Assert.Null(stage.Pressed);

            // The menu's cursor puts an armed tool down.
            stage.ChooseFromMenu("Tools", DrawingKinds.Name(DrawingKind.Text));
            Assert.Equal(DrawingKind.Text, stage.Pressed);
            stage.ChooseFromMenu("Tools", "Cursor");
            Assert.Null(stage.Pressed);
            Assert.Null(stage.Session.Drawings.ArmedTool);
        });
    }

    [Fact]
    public void Delete_selected_is_live_only_with_a_selection_and_deletes_it()
    {
        OnThePlatform("delete", stage =>
        {
            stage.Click(stage.Workspace.ToolButton(DrawingKind.HorizontalLine));
            Point level = stage.InPlot(0.5, 0.4);
            stage.Click(level);
            Assert.Equal(1, stage.Session.Drawings.Count);

            MenuItem tools = stage.OpenMenu("Tools");
            Assert.False(Stage.Item(tools, "Delete selected").IsEffectivelyEnabled);
            stage.Key(PhysicalKey.Escape);

            stage.Click(new Point(level.X - 60, level.Y));
            Assert.Equal(1, stage.Session.Drawings.SelectedCount);
            Assert.Equal("Horizontal line", stage.Workspace.PropertiesSubject);
            stage.Shot("selected");

            stage.ChooseFromMenu("Tools", "Delete selected");

            Assert.Equal(0, stage.Session.Drawings.Count);
            Assert.Equal("Select an indicator or a drawing to edit it.", stage.Workspace.PropertiesSubject);
        });
    }

    [Fact]
    public void Alt_and_a_digit_takes_up_each_tool_and_escape_puts_it_down_wherever_the_keys_are()
    {
        OnThePlatform("keys", stage =>
        {
            PhysicalKey[] digits =
            {
                PhysicalKey.Digit1, PhysicalKey.Digit2, PhysicalKey.Digit3,
                PhysicalKey.Digit4, PhysicalKey.Digit5, PhysicalKey.Digit6,
            };

            for (int i = 0; i < digits.Length; i++)
            {
                DrawingKind kind = DrawingKinds.All[i];
                stage.Key(digits[i], RawInputModifiers.Alt);
                Assert.Equal(kind, stage.Pressed);
                Assert.Equal(kind, stage.Session.Drawings.ArmedTool);
            }

            // The same keys again put the tool down, as a second click
            // on its button does.
            stage.Key(digits[5], RawInputModifiers.Alt);
            Assert.Null(stage.Pressed);

            // Escape answers with the keys on a control that is not the
            // chart.
            stage.Key(digits[1], RawInputModifiers.Alt);
            stage.Workspace.ZoomInButton.Focus();
            Assert.False(stage.Chart.IsFocused);
            stage.Key(PhysicalKey.Escape);
            Assert.Null(stage.Pressed);
            Assert.Null(stage.Session.Drawings.ArmedTool);

            // A digit alone, or with Control, is no tool's key.
            stage.Key(digits[0]);
            stage.Key(digits[0], RawInputModifiers.Control);
            Assert.Null(stage.Pressed);
        });
    }

    [Fact]
    public void The_crosshair_is_one_state_shown_by_its_button_and_its_menu_item()
    {
        OnThePlatform("crosshair", stage =>
        {
            Assert.False(stage.Session.View.CrosshairVisible);
            Assert.False(stage.Workspace.CrosshairButton.IsChecked);

            stage.Click(stage.Workspace.CrosshairButton);
            Assert.True(stage.Session.View.CrosshairVisible);
            Assert.True(stage.Workspace.CrosshairButton.IsChecked);
            MenuItem view = stage.OpenMenu("View");
            Assert.True(Stage.Item(view, "Crosshair").IsChecked);

            stage.Click(Stage.Item(view, "Crosshair"));
            Assert.False(stage.Session.View.CrosshairVisible);
            Assert.False(stage.Workspace.CrosshairButton.IsChecked);

            // The chart's own double-click moves the button too.
            stage.DoubleClick(stage.InPlot(0.5, 0.5));
            Assert.True(stage.Session.View.CrosshairVisible, "the chart's double-click did not turn the crosshair on");
            Assert.True(stage.Workspace.CrosshairButton.IsChecked);
        });
    }

    [Fact]
    public void A_period_chosen_from_the_chart_menu_is_the_sessions_the_pickers_and_the_status_bars()
    {
        OnThePlatform("period", stage =>
        {
            MenuItem chart = stage.OpenMenu("Chart");
            stage.Shot("menu-chart");
            MenuItem period = Stage.Item(chart, "Period");
            stage.Click(period);
            stage.Shot("menu-chart-period");
            Assert.Equal(
                new[] { "M1", "M3", "M5", "M15", "M30", "H1", "H2", "D1" },
                period.Items.OfType<MenuItem>().Select(item => item.Header as string));
            Assert.True(Stage.Item(period, "M1").IsChecked);

            stage.Click(Stage.Item(period, "H1"));

            Assert.Equal(Interval.MIN60, stage.Session.Period);
            Assert.Equal(Interval.MIN60, stage.Workspace.PeriodChooser.SelectedItem);
            Assert.True(Stage.Item(period, "H1").IsChecked);
            Assert.False(Stage.Item(period, "M1").IsChecked);
            Assert.Equal($"GBPUSD · H1 · {stage.Session.Bars.Count} bars", stage.Workspace.SummaryText);
            Assert.InRange(stage.Session.Bars.Count, 50, 80);
            Assert.StartsWith("GBPUSD · H1", stage.PriceTitle());
        });
    }

    [Fact]
    public void The_indicator_picker_is_searched_by_name_and_adds_the_row_the_trader_picks()
    {
        OnThePlatform("picker", stage =>
        {
            stage.Click(stage.Workspace.IndicatorsButton);
            IndicatorDialog? picker = stage.Workspace.IndicatorPickerDialog;
            Assert.NotNull(picker);
            Dispatcher.UIThread.RunJobs();
            stage.Shot("opened", picker);

            // Every indicator, by its full name and its short one.
            Assert.Equal(IndicatorPicker.Names.Count, picker!.ShownNames.Count);
            var rows = picker.Rows.Items.Cast<string>().ToList();
            Assert.Contains("Relative Strength Index (RSI)", rows);
            Assert.Contains("Moving Average Convergence/Divergence (MACD)", rows);
            Assert.Equal(rows.OrderBy(row => row, StringComparer.OrdinalIgnoreCase), rows);

            // Typing narrows the rows, by the full name or the short one
            // and whatever the case.
            picker.KeyTextInput("bollinger");
            Dispatcher.UIThread.RunJobs();
            Assert.All(picker.Rows.Items.Cast<string>(), row => Assert.Contains("Bollinger", row));
            Assert.True(picker.ShownNames.Count is > 0 and < 5, $"'bollinger' leaves {picker.ShownNames.Count} rows");

            picker.SearchBox.SelectAll();
            picker.KeyTextInput("rsi");
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("Rsi", picker.ShownNames);
            Assert.True(picker.ShownNames.Count < 10);
            Assert.False(picker.AddButton.IsEnabled);
            stage.Shot("searched", picker);

            int row = picker.ShownNames.ToList().IndexOf("Rsi");
            Control line = picker.Rows.ContainerFromIndex(row)!;
            IndicatorPickerDriver.Click(picker, IndicatorPickerDriver.Centre(line, picker));
            Assert.True(picker.AddButton.IsEnabled);
            stage.Shot("picked", picker);

            IndicatorPickerDriver.Click(picker, IndicatorPickerDriver.Centre(picker.AddButton, picker));

            Assert.Null(stage.Workspace.IndicatorPickerDialog);
            Assert.Equal(new[] { "Relative Strength Index" }, stage.Workspace.Editor.IndicatorNames);
            Assert.Equal(new[] { "RSI (14)" }, stage.Workspace.Editor.IndicatorTitles);
            Assert.Equal("Relative Strength Index", stage.Workspace.PropertiesSubject);
            Assert.Single(stage.Chart.Binding!.Panes);
            stage.Shot("added");
        });
    }

    [Fact]
    public void A_search_that_leaves_one_row_adds_it_on_enter_and_a_search_that_leaves_none_says_so()
    {
        OnThePlatform("picker-enter", stage =>
        {
            IndicatorDialog picker = IndicatorPickerDriver.Open(stage.Window, stage.Workspace, stage.Workspace.IndicatorsButton);

            picker.KeyTextInput("no such indicator");
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(picker.ShownNames);
            Assert.Contains("No indicator", picker.CountText);
            picker.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(picker, stage.Workspace.IndicatorPickerDialog);
            Assert.Empty(stage.Workspace.Editor.IndicatorNames);

            picker.SearchBox.SelectAll();
            picker.KeyTextInput("relative strength index (rsi)");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "Rsi" }, picker.ShownNames);

            picker.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(stage.Workspace.IndicatorPickerDialog);
            Assert.Equal(new[] { "Relative Strength Index" }, stage.Workspace.Editor.IndicatorNames);
        });
    }

    [Fact]
    public void Escape_closes_the_picker_and_adds_nothing()
    {
        OnThePlatform("picker-escape", stage =>
        {
            IndicatorDialog picker = IndicatorPickerDriver.Open(stage.Window, stage.Workspace);
            IndicatorPickerDriver.Choose(picker, "Adx");

            picker.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(stage.Workspace.IndicatorPickerDialog);
            Assert.Empty(stage.Workspace.Editor.IndicatorNames);
            Assert.Null(stage.Workspace.Editor.ChosenType);
        });
    }

    [Fact]
    public void A_click_on_a_panes_close_mark_removes_its_indicator_and_no_other()
    {
        OnThePlatform("pane-close", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "MACD");
            Assert.Equal(2, stage.Chart.Binding!.Panes.Count);

            PaneSurface first = stage.IndicatorPane(0);
            PaneSurface second = stage.IndicatorPane(1);
            Assert.StartsWith("RSI (14)", first.Title!.Text);
            Assert.StartsWith("FXPA MACD (12, 26, 9)", second.Title!.Text);
            Assert.Null(stage.Chart.Surface!.Panes[0].CloseBox);
            stage.Shot("two-panes");

            // The mark is in its plot's top right corner.
            PixelRect mark = first.CloseBox!.Value;
            Assert.True(mark.Right <= first.PlotArea.Right && mark.Y >= first.PlotArea.Y);
            Assert.True(mark.X > first.PlotArea.Right - 24 && mark.Bottom < first.PlotArea.Y + 24);

            // Over the mark the pointer is a hand; a step left of it, not.
            stage.Move(stage.OnChart(mark.X + mark.Width / 2, mark.Y + mark.Height / 2));
            Assert.Equal("Remove this indicator", ToolTip.GetTip(stage.Chart));
            stage.Move(stage.OnChart(mark.X - 20, mark.Y + mark.Height / 2));
            Assert.Null(ToolTip.GetTip(stage.Chart));

            stage.Click(stage.OnChart(mark.X + mark.Width / 2, mark.Y + mark.Height / 2));

            Assert.Equal(new[] { "FXPA MACD (12, 26, 9)" }, stage.Workspace.Editor.IndicatorTitles);
            Assert.Single(stage.Chart.Binding!.Panes);
            Assert.StartsWith("FXPA MACD (12, 26, 9)", stage.IndicatorPane(0).Title!.Text);
            Assert.Equal(0, stage.Session.Drawings.Count);

            // A click a step left of the mark is the chart's own.
            PixelRect left = stage.IndicatorPane(0).CloseBox!.Value;
            stage.Click(stage.OnChart(left.X - 20, left.Y + left.Height / 2));
            Assert.Single(stage.Chart.Binding!.Panes);
        });
    }

    [Fact]
    public void A_bar_parts_the_panes_and_a_drag_on_it_moves_the_boundary_and_nothing_else()
    {
        OnThePlatform("splitter", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            IndicatorPickerDriver.Add(stage.Window, workspace, "MACD");
            IndicatorPickerDriver.Add(stage.Window, workspace, "STO");
            stage.Painted();

            ChartSurface surface = stage.Chart.Surface!;
            Assert.Null(surface.Panes[0].Splitter);
            PixelRect first = surface.Panes[1].Splitter!.Value;
            PixelRect second = surface.Panes[2].Splitter!.Value;
            Assert.Equal(PaneSplitters.Height, first.Height);
            Assert.Equal(stage.Chart.Bounds.Width, first.Width);
            Assert.True(surface.Panes[0].PlotArea.Bottom <= first.Y, "the price plot runs under the first bar");
            Assert.True(surface.Panes[1].PlotArea.Bottom <= second.Y, "a pane's plot runs under the bar below it");
            stage.Shot("two-panes-parted");

            // Over a bar the pointer shows that it can be dragged.
            Point grip = stage.OnChart(400, second.Y + 2);
            stage.Move(stage.InPlot(0.5, 0.5));
            Assert.False(stage.Chart.PointerResizes);
            stage.Move(grip);
            Assert.True(stage.Chart.PointerResizes);

            float pan = stage.Session.View.ViewPan;
            float priceHeight = surface.Panes[0].PlotArea.Height;
            float upper = surface.Panes[1].PlotArea.Height;
            float lower = surface.Panes[2].PlotArea.Height;

            // The lower bar, dragged up: the pane under it grows by what
            // the pane over it gives, and the prices keep their room.
            stage.Window.MouseDown(grip, MouseButton.Left);
            stage.Move(new Point(grip.X + 60, grip.Y - 40));
            stage.Window.MouseUp(new Point(grip.X + 60, grip.Y - 40), MouseButton.Left);
            stage.Painted();

            surface = stage.Chart.Surface!;
            Assert.Equal(second.Y - 40, surface.Panes[2].Splitter!.Value.Y);
            Assert.Equal(first.Y, surface.Panes[1].Splitter!.Value.Y);
            Assert.Equal(lower + 40, surface.Panes[2].PlotArea.Height);
            Assert.Equal(upper - 40, surface.Panes[1].PlotArea.Height);
            Assert.Equal(priceHeight, surface.Panes[0].PlotArea.Height);
            Assert.Equal(pan, stage.Session.View.ViewPan);
            stage.Shot("lower-bar-dragged-up");

            // The first bar, dragged down, with a tool armed: the price
            // pane grows, and the press places no point.
            stage.Click(workspace.ToolButton(DrawingKind.HorizontalLine));
            Point top = stage.OnChart(400, first.Y + 1);
            stage.Window.MouseDown(top, MouseButton.Left);
            stage.Move(new Point(top.X, top.Y + 30));
            stage.Window.MouseUp(new Point(top.X, top.Y + 30), MouseButton.Left);
            stage.Painted();

            surface = stage.Chart.Surface!;
            Assert.Equal(first.Y + 30, surface.Panes[1].Splitter!.Value.Y);
            Assert.Equal(priceHeight + 30, surface.Panes[0].PlotArea.Height);
            Assert.Equal(second.Y - 40, surface.Panes[2].Splitter!.Value.Y);
            Assert.Equal(0, stage.Session.Drawings.Count);
            Assert.Equal(DrawingKind.HorizontalLine, stage.Session.Drawings.ArmedTool);
            stage.Key(PhysicalKey.Escape);
            stage.Shot("first-bar-dragged-down");

            // A double-click on a bar hands every pane its own height back.
            Point back = stage.OnChart(400, surface.Panes[1].Splitter!.Value.Y + 1);
            stage.DoubleClick(back);
            stage.Painted();

            surface = stage.Chart.Surface!;
            Assert.Equal(first.Y, surface.Panes[1].Splitter!.Value.Y);
            Assert.Equal(second.Y, surface.Panes[2].Splitter!.Value.Y);

            // The bar is the chart's frame: its double-click is not the chart's, and no crosshair comes of it.
            Assert.False(stage.Session.View.CrosshairVisible, "a double-click on a bar between panes switched the crosshair on");
        }, 1920, 1040);
    }

    [Fact]
    public void A_click_on_an_indicator_rows_remove_mark_removes_that_indicator_and_keeps_the_selection_on_its_own()
    {
        OnThePlatform("row-remove", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Adx");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Sma");
            Assert.Equal(new[] { "RSI (14)", "ADX (14)", "SMA (14)" }, stage.Workspace.Editor.IndicatorTitles);
            Assert.Equal(2, stage.Workspace.Editor.SelectedIndex);

            Button Remove(int row) => stage.Workspace.IndicatorList.ContainerFromIndex(row)!
                .GetVisualDescendants().OfType<Button>().Single();

            stage.Click(Remove(0));

            Assert.Equal(new[] { "ADX (14)", "SMA (14)" }, stage.Workspace.Editor.IndicatorTitles);
            Assert.Equal(1, stage.Workspace.Editor.SelectedIndex);
            Assert.Equal("Simple Moving Average", stage.Workspace.PropertiesSubject);
            Assert.Equal(1, stage.Workspace.IndicatorList.SelectedIndex);

            stage.Click(Remove(1));
            Assert.Equal(new[] { "ADX (14)" }, stage.Workspace.Editor.IndicatorTitles);
        });
    }

    [Fact]
    public void An_indicators_row_and_its_panes_title_follow_its_settings()
    {
        OnThePlatform("retitle", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            object rows = stage.Workspace.IndicatorList.ItemsSource!;
            Assert.Equal("RSI (14)", stage.Workspace.IndicatorList.Items[0]!.ToString());

            NumericUpDown period = stage.Workspace.PropertyRows.Children
                .SelectMany(row => ((Panel)row).Children).OfType<NumericUpDown>().First();
            period.Value = 21;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new[] { "RSI (21)" }, stage.Workspace.Editor.IndicatorTitles);
            Assert.Same(rows, stage.Workspace.IndicatorList.ItemsSource);
            Assert.Equal("RSI (21)", stage.Workspace.IndicatorList.Items[0]!.ToString());
            Assert.StartsWith("RSI (21)", stage.IndicatorPane(0).Title!.Text);
        });
    }

    [Fact]
    public void The_status_bar_shows_a_failure_only_while_the_session_has_one()
    {
        OnThePlatform("failure", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.Equal(string.Empty, workspace.FailureText);

            // The trader picks a symbol the bundle has no history for.
            stage.Click(workspace.SessionChooser);
            Assert.True(workspace.SessionChooser.IsDropDownOpen);
            int row = workspace.Editor.Symbols.ToList().IndexOf(Symbol.USDJPY);
            stage.Click(workspace.SessionChooser.ContainerFromIndex(row)!);

            Assert.Equal(Symbol.USDJPY, workspace.Editor.Session!.Symbol);
            Assert.StartsWith("Failed data load: ", workspace.FailureText);
            Assert.Contains("USDJPY", workspace.FailureText);
            Assert.Equal("USDJPY · M1 · 0 bars", workspace.SummaryText);
            Assert.False(workspace.IndicatorsButton.IsEnabled, "an indicator can be added to a session with no bars");
            Assert.False(workspace.AddButton.IsEnabled);

            // The chart is not left blank: it says what is missing, on
            // the scheme's background and on nothing else.
            Rect chart = stage.Placed(workspace.Chart);
            int words = stage.Inked(chart.Deflate(8));
            Assert.True(words > 400, $"the chart of a session with no bars shows {words} pixels of wording");
            Assert.True(words < chart.Width * chart.Height / 20, "the chart of a session with no bars is not its background");
            stage.Shot("load-failure");

            // Back on the symbol that loaded, the bar says nothing of it.
            stage.Click(workspace.SessionChooser);
            stage.Click(workspace.SessionChooser.ContainerFromIndex(workspace.Editor.Symbols.ToList().IndexOf(Symbol.GBPUSD))!);

            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(string.Empty, workspace.FailureText);
            Assert.Equal("GBPUSD · M1 · 3,300 bars", workspace.SummaryText);
            Assert.True(workspace.IndicatorsButton.IsEnabled);

            // The failed session still holds its failure when it is come
            // back to: it is that session's, not the window's.
            stage.Click(workspace.SessionChooser);
            stage.Click(workspace.SessionChooser.ContainerFromIndex(row)!);
            Assert.StartsWith("Failed data load: ", workspace.FailureText);
        });
    }

    [Fact]
    public void A_double_click_on_a_watchlist_row_charts_that_symbol_and_a_single_click_does_not()
    {
        OnThePlatform("watchlist", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            // Every symbol the picker offers has a row, and the other way.
            Assert.Equal(
                workspace.Editor.Symbols.Select(symbol => symbol.ToString()),
                Enumerable.Range(0, workspace.Watchlist.RowCount).Select(row => workspace.Watchlist.RowCells(row)[0]));

            Control eurusd = workspace.Watchlist.RowOf("EURUSD")!;
            stage.Click(eurusd);
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);

            // The pair is counted by the platform's own clock, set by the
            // stage, so a host that stalls between two presses cannot
            // part them, nor a quick one join the single click to them.
            stage.DoubleClick(eurusd);

            Assert.Equal(Symbol.EURUSD, workspace.Editor.Session!.Symbol);
            Assert.Equal(Symbol.EURUSD, workspace.SessionChooser.SelectedItem);
            Assert.Equal("EURUSD", workspace.Watchlist.MarkedSymbol);
            Assert.StartsWith("EURUSD · M1", workspace.SummaryText);

            // Back by the same gesture: the session it left is as it was.
            stage.DoubleClick(workspace.Watchlist.RowOf("GBPUSD")!);
            Assert.Equal(Symbol.GBPUSD, workspace.Editor.Session!.Symbol);
            Assert.Same(stage.Session, workspace.Editor.Session);
            Assert.Equal("GBPUSD", workspace.Watchlist.MarkedSymbol);
            Assert.Equal("GBPUSD · M1 · 3,300 bars", workspace.SummaryText);
            Assert.Equal(string.Empty, workspace.FailureText);
        }, 1920, 1040);
    }

    [Fact]
    public void A_click_on_the_line_of_a_failed_load_opens_the_diagnostics_and_the_line_stays_while_the_load_has_failed()
    {
        OnThePlatform("failed-load", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            Assert.False(workspace.FailureLine.IsVisible);

            // The euro has no history on this machine.
            stage.DoubleClick(workspace.Watchlist.RowOf("EURUSD")!);
            string told = workspace.FailureText;
            Assert.StartsWith("Failed data load: ", told);
            Assert.True(workspace.FailureLine.IsVisible);
            Assert.Equal(told + "\nClick for the diagnostics.", ToolTip.GetTip(workspace.FailureLine));
            stage.Shot("told");

            Assert.Null(workspace.DiagnosticsBox);
            stage.Click(workspace.FailureLine);
            DiagnosticsDialog? diagnostics = workspace.DiagnosticsBox;
            Assert.NotNull(diagnostics);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("last failure: failed data load: ", diagnostics!.Lines);
            IndicatorPickerDriver.Click(diagnostics, IndicatorPickerDriver.Centre(diagnostics.CloseButton, diagnostics));
            Assert.Null(workspace.DiagnosticsBox);

            // The euro's chart is as empty as it was, and the bar still says why.
            Assert.Equal(told, workspace.FailureText);
            Assert.True(workspace.FailureLine.IsVisible);

            // The pound's session never failed, and its bar says nothing.
            stage.DoubleClick(workspace.Watchlist.RowOf("GBPUSD")!);
            Assert.Equal(string.Empty, workspace.FailureText);
            Assert.False(workspace.FailureLine.IsVisible);
        });
    }

    [Fact]
    public void The_price_panes_title_reads_the_bar_under_the_pointer_and_the_newest_bar_once_it_leaves()
    {
        OnThePlatform("readout", stage =>
        {
            AnalysisSession session = stage.Session;
            IReadOnlyList<Bar> bars = session.Bars;
            string Reading(Bar bar)
                => $"GBPUSD · M1  {AxisLayout.FormatShortDateTime(bar.Time)}  O {Price(bar.Open)}  H {Price(bar.High)}  "
                   + $"L {Price(bar.Low)}  C {Price(bar.Close)}";

            // With the pointer off the chart: the newest bar.
            Assert.Null(session.PointedBar);
            Assert.Equal(Reading(bars[^1]), stage.PriceTitle());

            // Zoomed in, a bar is several pixels wide and the pointer
            // picks one out.
            stage.Click(stage.Workspace.ZoomInButton);
            stage.Click(stage.Workspace.ZoomInButton);
            stage.Click(stage.Workspace.ZoomInButton);
            stage.Painted();

            var seen = new HashSet<int>();
            foreach (double across in new[] { 0.2, 0.5, 0.8 })
            {
                Point at = stage.InPlot(across, 0.5);
                stage.Move(at);
                int? pointed = session.PointedBar;
                Assert.NotNull(pointed);

                // The bar whose column the pointer is in.
                Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
                float x = session.View.DrawingPointAt(new Pt((float)(at.X - origin.X), session.View.PlotArea.Y)).X;
                Assert.Equal((int)MathF.Floor(x / session.View.Pitch), pointed);
                Assert.Equal(Reading(bars[pointed!.Value]), stage.PriceTitle());
                seen.Add(pointed.Value);
            }

            Assert.Equal(3, seen.Count);
            stage.Shot("pointed");

            // Off the chart again the title returns to the newest bar.
            stage.Move(stage.Centre(stage.Workspace.Watchlist));
            Assert.Null(session.PointedBar);
            Assert.Equal(Reading(bars[^1]), stage.PriceTitle());
        });
    }

    [Fact]
    public void An_indicator_panes_title_reads_its_value_at_the_bar_under_the_pointer()
    {
        OnThePlatform("pane-readout", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            SessionIndicator rsi = stage.Session.Indicators[0];
            double[] values = rsi.Outputs[0].Values;

            Assert.Equal("RSI (14)  " + ReadoutText.Value(values[^1]), stage.IndicatorPane(0).Title!.Text);

            stage.Click(stage.Workspace.ZoomInButton);
            stage.Click(stage.Workspace.ZoomInButton);
            stage.Painted();
            stage.Move(stage.InPlot(0.4, 0.5));
            int pointed = stage.Session.PointedBar!.Value;

            PaneTitle title = stage.IndicatorPane(0).Title!;
            Assert.Equal("RSI (14)  " + ReadoutText.Value(values[pointed]), title.Text);

            // The value is in its line's own colour.
            Assert.Null(title.Runs[0].Colour);
            Assert.Equal(rsi.Outputs[0].Colour, title.Runs[1].Colour);
        });
    }

    [Fact]
    public void The_side_column_names_what_is_selected_and_its_properties_in_words()
    {
        OnThePlatform("properties", stage =>
        {
            WorkspaceControl workspace = stage.Workspace;
            List<string> Labels() => workspace.PropertyRows.Children
                .Select(row => ((Panel)row).Children.OfType<TextBlock>().First().Text ?? string.Empty).ToList();

            Assert.Equal("Select an indicator or a drawing to edit it.", workspace.PropertiesSubject);
            Assert.Empty(workspace.PropertyRows.Children);

            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "MACD");
            Assert.Equal("Moving Average Convergence/Divergence", workspace.PropertiesSubject);
            List<string> labels = Labels();
            Assert.All(labels, label => Assert.DoesNotContain(":", label));
            Assert.All(labels, label => Assert.True(char.IsUpper(label[0]), $"'{label}' does not start as a label does"));
            Assert.Contains(labels, label => label.EndsWith("colour", StringComparison.Ordinal));
            stage.Shot("indicator-properties");

            // A drawing selected on the chart takes the surface over.
            stage.Click(workspace.ToolButton(DrawingKind.Segment));
            stage.Click(stage.InPlot(0.30, 0.30));
            stage.Move(stage.InPlot(0.55, 0.45));
            stage.Click(stage.InPlot(0.55, 0.45));
            stage.Click(stage.InPlot(0.425, 0.375));
            Assert.Equal(1, stage.Session.Drawings.SelectedCount);

            Assert.Equal("Segment", workspace.PropertiesSubject);
            Assert.Equal("Kind", Labels()[0]);
            stage.Shot("drawing-properties");

            // The watchlist marks the symbol on the chart.
            Assert.Equal("GBPUSD", workspace.Watchlist.MarkedSymbol);
            Assert.Equal(new[] { "Symbol", "Bid", "Ask" }, workspace.Watchlist.Headers);
            Assert.StartsWith("No live feed", workspace.Watchlist.EmptyReason);
        });
    }

    [Fact]
    public void About_names_the_app_and_its_version_and_diagnostics_lists_what_the_workspace_knows()
    {
        OnThePlatform("help", stage =>
        {
            MenuItem help = stage.OpenMenu("Help");
            stage.Shot("menu-help");
            stage.Click(Stage.Item(help, "About FXPA"));

            AboutDialog? about = stage.Workspace.AboutBox;
            Assert.NotNull(about);
            Dispatcher.UIThread.RunJobs();
            stage.Shot("about", about);
            var words = about!.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            Assert.Contains(AboutDialog.ProductName, words);
            Assert.Contains(AboutDialog.VersionLine, words);
            Assert.Matches(@"^Version \d+\.\d+\.\d+$", AboutDialog.VersionLine);
            Assert.Contains(AboutDialog.LicenceLine, words);
            IndicatorPickerDriver.Click(about, IndicatorPickerDriver.Centre(about.OkButton, about));
            Assert.Null(stage.Workspace.AboutBox);

            stage.ChooseFromMenu("View", "Diagnostics…");
            DiagnosticsDialog? diagnostics = stage.Workspace.DiagnosticsBox;
            Assert.NotNull(diagnostics);
            Dispatcher.UIThread.RunJobs();
            stage.Shot("diagnostics", diagnostics);
            Assert.Contains("session: GBPUSD", diagnostics!.Lines);
            Assert.Contains("bars: 3300", diagnostics.Lines);
            Assert.Contains("last failure: none", diagnostics.Lines);
            Assert.Contains("tool: none", diagnostics.Lines);
            IndicatorPickerDriver.Click(diagnostics, IndicatorPickerDriver.Centre(diagnostics.CloseButton, diagnostics));
            Assert.Null(stage.Workspace.DiagnosticsBox);

            // None of it is on the window the trader works in.
            var shown = stage.Window.GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.IsEffectivelyVisible).Select(block => block.Text ?? string.Empty).ToList();
            Assert.DoesNotContain(shown, text => text.Contains("last failure:", StringComparison.Ordinal));
            Assert.DoesNotContain(shown, text => text.Contains("scheme:", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Exit_closes_the_window()
    {
        OnThePlatform("file", stage =>
        {
            bool closed = false;
            stage.Window.Closed += (_, _) => closed = true;

            MenuItem file = stage.OpenMenu("File");
            stage.Shot("menu-file");
            stage.Click(Stage.Item(file, "Exit"));

            Assert.True(closed, "Exit left the window open");
        });
    }

    [Fact]
    public void The_window_with_its_indicators_a_drawing_and_a_note_reads_at_both_sizes()
    {
        foreach ((int width, int height) in new[] { (1024, 640), (1920, 1040) })
        {
            OnThePlatform($"full-{width}x{height}", stage =>
            {
                IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
                IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "MACD");
                stage.Shot("two-indicators");

                stage.Click(stage.Workspace.ToolButton(DrawingKind.FibonacciRetracement));
                stage.Click(stage.InPlot(0.15, 0.25));
                stage.Move(stage.InPlot(0.45, 0.75));
                stage.Click(stage.InPlot(0.45, 0.75));

                stage.Click(stage.Workspace.ToolButton(DrawingKind.Text));
                stage.Click(stage.InPlot(0.60, 0.20));
                stage.Window.KeyTextInput("Breakout above 1.5480");
                stage.Key(PhysicalKey.Enter);
                Assert.Equal(2, stage.Session.Drawings.Count);

                stage.Click(stage.Workspace.ToolButton(DrawingKind.Line));
                stage.Click(stage.InPlot(0.55, 0.60));
                stage.Move(stage.InPlot(0.80, 0.45));
                stage.Shot("tool-armed-rubber-band");
                stage.Click(stage.InPlot(0.80, 0.45));

                // The whole of the chart is still inside the window, and
                // the price plot keeps half of it.
                Rect chart = stage.Placed(stage.Chart);
                Assert.True(chart.Bottom <= stage.Placed(stage.Workspace.OrdersPanel).Y + 1);
                stage.Painted();
                Assert.True(stage.Session.View.PlotArea.Height >= chart.Height / 2 - 25);

                stage.Click(stage.InPlot(0.675, 0.525));
                Assert.Equal(1, stage.Session.Drawings.SelectedCount);
                stage.Shot("selection-and-properties");
            }, width, height);
        }
    }
}
