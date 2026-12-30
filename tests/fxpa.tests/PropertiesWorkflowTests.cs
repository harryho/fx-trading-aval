using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Xunit;

using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace fxpa.tests;

/// <summary>
/// The side column's indicator list and property surface as a trader
/// works them: the colour picker, the settings' names and a long title
/// in the list. Every step is a click, a pointer move or a key delivered
/// to the shown window on the bundled history, and what is read back is
/// what the trader would then see.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
public class PropertiesWorkflowTests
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

        public Rect Placed(Control control)
            => new(control.TranslatePoint(new Point(0, 0), Window)!.Value, control.Bounds.Size);

        /// <summary>A window point inside the price plot, by fractions of its size.</summary>
        public Point InPlot(double across, double down)
        {
            PixelRect plot = Session.View.PlotArea;
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            return new Point(
                Math.Round(origin.X + plot.X + plot.Width * across),
                Math.Round(origin.Y + plot.Y + plot.Height * down));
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

        /// <summary>Turns the wheel towards the trader, the pointer at a point.</summary>
        public void WheelDown(Point at)
        {
            Move(at);
            Window.MouseWheel(at, new Vector(0, -1));
            Dispatcher.UIThread.RunJobs();
        }

        public void Key(PhysicalKey key)
        {
            Window.KeyPressQwerty(key, RawInputModifiers.None);
            Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Types over whatever the field holds, as the keyboard does.</summary>
        public void TypeOver(TextBox field, string text)
        {
            Click(field);
            field.SelectAll();
            Window.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>The rows of the property surface, as label and control.</summary>
        public List<(string Label, Control Editor)> Rows()
            => Workspace.PropertyRows.Children
                .Select(row => (Panel)row)
                .Select(row => (row.Children.OfType<TextBlock>().First().Text ?? string.Empty, row.Children[1]))
                .ToList();

        public List<string> Labels() => Rows().Select(row => row.Label).ToList();

        public ColourField ColourFieldOf(string label)
            => (ColourField)Rows().Single(row => row.Label == label).Editor;

        /// <summary>
        /// How many pixels of an area of the window's frame are exactly
        /// the colour.
        /// </summary>
        public int Pixels(Rect area, string colour)
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap? frame = Window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using Avalonia.Platform.ILockedFramebuffer pixels = frame!.Lock();
            Color wanted = Color.Parse(colour);
            bool blueFirst = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            int found = 0;
            for (int y = (int)Math.Ceiling(area.Y); y < (int)Math.Floor(area.Bottom); y++)
            {
                for (int x = (int)Math.Ceiling(area.X); x < (int)Math.Floor(area.Right); x++)
                {
                    int at = (y * pixels.RowBytes) + (x * 4);
                    byte first = System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, at);
                    byte green = System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, at + 1);
                    byte third = System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, at + 2);
                    bool same = (blueFirst ? third : first) == wanted.R && green == wanted.G && (blueFirst ? first : third) == wanted.B;
                    found += same ? 1 : 0;
                }
            }

            return found;
        }

        /// <summary>The plot of an indicator's own pane, in the window.</summary>
        public Rect IndicatorPlot(int index)
        {
            Dispatcher.UIThread.RunJobs();
            using (WriteableBitmap? frame = Window.CaptureRenderedFrame())
            {
                Assert.NotNull(frame);
            }

            PixelRect plot = Chart.Surface!.Panes.Where(pane => pane.CloseBox is not null).ElementAt(index).PlotArea;
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            return new Rect(origin.X + plot.X, origin.Y + plot.Y, plot.Width, plot.Height);
        }

        /// <summary>The price plot, in the window.</summary>
        public Rect PricePlot()
        {
            PixelRect plot = Session.View.PlotArea;
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            return new Rect(origin.X + plot.X, origin.Y + plot.Y, plot.Width, plot.Height);
        }

        public Rect Client => new(0, 0, Window.ClientSize.Width, Window.ClientSize.Height);

        /// <summary>Opens a colour field's picker by a click on the field.</summary>
        public ColourPicker Open(ColourField field)
        {
            Click(field);
            Assert.True(field.IsOpen, "a click on the colour field did not open its picker");
            return field.Picker;
        }

        public static string Painted(Border swatch)
            => "#" + ((ISolidColorBrush)swatch.Background!).Color.ToString().ToUpperInvariant().Substring(3);

        public void Shot(string step)
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap? frame = Window.CaptureRenderedFrame();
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

    private static void OnThePlatform(string shots, Action<Stage> work, int width = 1280, int height = 760)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl();
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);

            var window = new Window { Width = width, Height = height, Content = workspace };
            window.Show();
            try
            {
                var stage = new Stage(window, workspace, session, shots);
                stage.Shot("opened");
                work(stage);
            }
            finally
            {
                workspace.IndicatorPickerDialog?.Close();
                window.Close();
            }
        });
    }

    private const int BrightYellow = 10;
    private const int Blue = 21;

    [Fact]
    public void A_click_on_the_colour_field_opens_the_picker_and_one_click_on_a_colour_changes_the_line()
    {
        OnThePlatform("colour-picker", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorOutput line = stage.Session.Indicators[0].Outputs[0];
            string own = line.Colour;
            Rect pane = stage.IndicatorPlot(0);

            // The field shows the line's colour: a swatch of it and its code.
            Assert.Equal(new[] { "Period", "Colour" }, stage.Labels());
            ColourField field = stage.ColourFieldOf("Colour");
            Assert.Equal(own, field.Colour);
            Assert.Equal(own, Stage.Painted(field.Swatch));
            Assert.Contains(field.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == own);
            Assert.True(stage.Pixels(stage.Placed(field.Swatch), own) >= 200, "the swatch is not filled with the colour");
            Assert.True(stage.Pixels(pane, own) > 50, "the line is not drawn in its colour");
            Assert.False(field.IsOpen);
            Assert.DoesNotContain(stage.Workspace.PropertyRows.GetVisualDescendants().OfType<TextBox>(), box => box.Text == own);

            // A click on the field opens the picker: forty colours, all of
            // them inside the window, and under them the line's own code.
            ColourPicker picker = stage.Open(field);
            Assert.Equal(40, picker.Cells.Count);
            Assert.All(picker.Cells, cell => Assert.True(stage.Client.Contains(stage.Placed(cell)), $"{cell.Colour.Name} is outside the window"));
            Assert.True(stage.Client.Contains(stage.Placed(picker.Apply)));
            Assert.Equal(8, picker.Cells.Select(cell => stage.Placed(cell).X).Distinct().Count());
            Assert.Equal(5, picker.Cells.Select(cell => stage.Placed(cell).Y).Distinct().Count());
            Assert.All(picker.Cells, cell => Assert.Equal(new Size(ColourCell.Side, ColourCell.Side), cell.Bounds.Size));
            Assert.All(picker.Cells, cell => Assert.Equal(cell.Colour.Name + "  " + cell.Colour.Code, ToolTip.GetTip(cell)));
            Assert.Equal(own, picker.Custom.Text);
            Assert.Equal(own, Stage.Painted(picker.Preview));
            Assert.True(picker.Apply.IsEnabled);

            // The line's first colour is none of the forty, so none is ringed.
            Assert.Equal(-1, ColourPalette.IndexOf(own));
            Assert.DoesNotContain(picker.Cells, cell => cell.IsCurrent);
            Assert.All(picker.Cells, cell => Assert.Equal(0, stage.Pixels(stage.Placed(cell).Deflate(4), "#000000") - (cell.Colour.Code == "#000000" ? 169 : 0)));
            Assert.All(picker.Cells, cell => Assert.Equal(169, stage.Pixels(stage.Placed(cell).Deflate(4), cell.Colour.Code)));
            stage.Shot("picker-open");

            // Esc closes it and changes nothing.
            stage.Key(PhysicalKey.Escape);
            Assert.False(field.IsOpen);
            Assert.Equal(own, line.Colour);
            Assert.Equal(own, field.Colour);

            // So does a click somewhere else. The swatch opens it as the code does.
            stage.Click(field.Swatch);
            Assert.True(field.IsOpen);
            stage.Click(stage.InPlot(0.5, 0.2));
            Assert.False(field.IsOpen);
            Assert.Equal(own, line.Colour);
            Assert.True(stage.Pixels(pane, own) > 50);

            // A press that slides off the colour before it is let go
            // chooses nothing, as on any button.
            ColourCell yellow = stage.Open(field).Cells[BrightYellow];
            Assert.Equal("Bright yellow", yellow.Colour.Name);
            stage.Move(stage.Centre(yellow));
            stage.Window.MouseDown(stage.Centre(yellow), MouseButton.Left);
            stage.Move(stage.Centre(picker.Cells[BrightYellow + 3]));
            stage.Window.MouseUp(stage.Centre(picker.Cells[BrightYellow + 3]), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(field.IsOpen);
            Assert.Equal(own, line.Colour);

            // One click on a colour: the line is that colour on the chart,
            // the swatch and the code follow, and the picker is closed.
            stage.Click(yellow);

            Assert.Equal("#FFEB3B", line.Colour);
            Assert.False(field.IsOpen);
            Assert.Equal("#FFEB3B", field.Colour);
            Assert.Equal("#FFEB3B", Stage.Painted(field.Swatch));
            Assert.True(stage.Pixels(stage.Placed(field.Swatch), "#FFEB3B") >= 200);
            Assert.Contains(field.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "#FFEB3B");
            Assert.True(stage.Pixels(pane, "#FFEB3B") > 50, "the line did not turn yellow on the chart");
            Assert.Equal(0, stage.Pixels(pane, own));
            stage.Shot("picked");

            // Opened again, the picker rings the colour now in use, and
            // that one alone.
            picker = stage.Open(field);
            Assert.Equal(new[] { BrightYellow }, Enumerable.Range(0, 40).Where(cell => picker.Cells[cell].IsCurrent));
            Assert.True(stage.Pixels(stage.Placed(yellow), "#000000") >= 140, "the colour in use is not ringed in black");
            Assert.True(stage.Pixels(stage.Placed(yellow), "#FFFFFF") >= 60, "the ring has no white inside it");
            Assert.Equal(0, stage.Pixels(stage.Placed(picker.Cells[BrightYellow + 1]), "#000000"));
            Assert.Equal("#FFEB3B", picker.Custom.Text);
            stage.Shot("in-use-ringed");

            // What is not a colour cannot be applied: the button is dead
            // and Enter does nothing.
            stage.TypeOver(picker.Custom, "#12");
            Assert.False(picker.Apply.IsEnabled);
            Assert.Null(picker.Preview.Background);
            stage.Key(PhysicalKey.Enter);
            Assert.True(field.IsOpen);
            Assert.Equal("#FFEB3B", line.Colour);
            stage.Click(picker.Apply);
            Assert.True(field.IsOpen);
            Assert.Equal("#FFEB3B", line.Colour);

            // A code typed without its hash and in small letters is a
            // colour: nothing changes while it is typed, and Apply writes it.
            stage.TypeOver(picker.Custom, "2981e7");
            Assert.True(picker.Apply.IsEnabled);
            Assert.Equal("#2981E7", Stage.Painted(picker.Preview));
            Assert.True(stage.Pixels(stage.Placed(picker.Preview), "#2981E7") >= 300, "the square beside the field does not show the typed colour");
            Assert.Equal("#FFEB3B", line.Colour);
            stage.Shot("typed");
            stage.Click(picker.Apply);

            Assert.Equal("#2981E7", line.Colour);
            Assert.False(field.IsOpen);
            Assert.Equal("#2981E7", field.Colour);
            Assert.True(stage.Pixels(pane, "#2981E7") > 50);
            Assert.Equal(0, stage.Pixels(pane, "#FFEB3B"));

            // The typed colour is one of the forty, and is ringed as one.
            picker = stage.Open(field);
            Assert.Equal(new[] { Blue }, Enumerable.Range(0, 40).Where(cell => picker.Cells[cell].IsCurrent));

            // Enter in the field applies as the button does.
            stage.TypeOver(picker.Custom, "#00FF7F");
            stage.Key(PhysicalKey.Enter);
            Assert.Equal("#00FF7F", line.Colour);
            Assert.False(field.IsOpen);
            Assert.True(stage.Pixels(pane, "#00FF7F") > 50);
        });
    }

    [Fact]
    public void The_arrow_keys_walk_the_pickers_colours_and_Enter_chooses_the_one_they_are_on()
    {
        OnThePlatform("colour-keys", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorOutput line = stage.Session.Indicators[0].Outputs[0];
            ColourField field = stage.ColourFieldOf("Colour");
            int OnCell() => field.Picker.Cells.ToList().FindIndex(cell => cell.IsFocused);

            // With the keys on the field, the space bar opens the picker.
            field.Focus();
            stage.Key(PhysicalKey.Space);
            Assert.True(field.IsOpen);
            Assert.Equal(0, OnCell());

            // The ends of a row and of a column stop the keys.
            stage.Key(PhysicalKey.ArrowLeft);
            Assert.Equal(0, OnCell());
            stage.Key(PhysicalKey.ArrowUp);
            Assert.Equal(0, OnCell());

            stage.Key(PhysicalKey.ArrowRight);
            stage.Key(PhysicalKey.ArrowRight);
            Assert.Equal(2, OnCell());
            stage.Key(PhysicalKey.ArrowDown);
            Assert.Equal(BrightYellow, OnCell());
            stage.Key(PhysicalKey.ArrowLeft);
            Assert.Equal(BrightYellow - 1, OnCell());
            stage.Key(PhysicalKey.ArrowRight);
            stage.Shot("on-bright-yellow");

            stage.Key(PhysicalKey.Enter);
            Assert.Equal("#FFEB3B", line.Colour);
            Assert.False(field.IsOpen);

            // Opened again, the keys start on the colour in use.
            stage.Open(field);
            Assert.Equal(BrightYellow, OnCell());
            for (int down = 0; down < 5; down++)
            {
                stage.Key(PhysicalKey.ArrowDown);
            }

            Assert.Equal(BrightYellow + 24, OnCell());
            stage.Key(PhysicalKey.ArrowUp);
            Assert.Equal(BrightYellow + 16, OnCell());
            stage.Key(PhysicalKey.Space);
            Assert.Equal(ColourPalette.Presets[BrightYellow + 16].Code, line.Colour);
            Assert.Equal("Olive", ColourPalette.Presets[BrightYellow + 16].Name);
            Assert.False(field.IsOpen);

            // Esc from the keys closes it with nothing changed.
            stage.Open(field);
            stage.Key(PhysicalKey.ArrowRight);
            stage.Key(PhysicalKey.Escape);
            Assert.False(field.IsOpen);
            Assert.Equal(ColourPalette.Presets[BrightYellow + 16].Code, line.Colour);
        });
    }

    [Fact]
    public void A_drawings_colour_is_chosen_from_the_same_picker()
    {
        OnThePlatform("colour-drawing", stage =>
        {
            stage.Click(stage.Workspace.ToolButton(DrawingKind.Segment));
            stage.Click(stage.InPlot(0.30, 0.30));
            stage.Move(stage.InPlot(0.55, 0.45));
            stage.Click(stage.InPlot(0.55, 0.45));
            stage.Click(stage.Workspace.CursorButton);
            stage.Click(stage.InPlot(0.425, 0.375));
            Assert.Equal(1, stage.Session.Drawings.SelectedCount);
            Assert.Equal("Segment", stage.Workspace.PropertiesSubject);
            Assert.Equal(new[] { "Kind", "Colour" }, stage.Labels());

            ColourField field = stage.ColourFieldOf("Colour");
            Assert.Equal(DrawingSet.DefaultColour, field.Colour);

            stage.Click(stage.Open(field).Cells[Blue]);

            Assert.Equal("#2981E7", stage.Session.Drawings.Placements()[0].Colour);
            Assert.Equal("#2981E7", field.Colour);
            Assert.False(field.IsOpen);
            Assert.Equal(1, stage.Session.Drawings.SelectedCount);
            Assert.True(stage.Pixels(stage.PricePlot(), "#2981E7") > 50, "the segment is not drawn blue");
            stage.Shot("blue-segment");
        });
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(1024, 640)]
    [InlineData(800, 600)]
    public void The_picker_opens_whole_inside_a_window_of_any_size_and_beside_its_field(int width, int height)
    {
        OnThePlatform($"colour-picker-{width}x{height}", stage =>
        {
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            ColourField field = stage.ColourFieldOf("Colour");
            Assert.True(stage.Client.Contains(stage.Placed(field)), "the colour field is not in sight");

            ColourPicker picker = stage.Open(field);

            Rect placed = stage.Placed(picker);
            Assert.True(stage.Client.Contains(placed), $"the picker at {placed} is not whole inside {stage.Client}");
            Assert.False(placed.Intersects(stage.Placed(field)), "the picker covers the field it belongs to");
            Assert.All(picker.Cells, cell => Assert.True(placed.Contains(stage.Placed(cell))));
            Assert.True(placed.Contains(stage.Placed(picker.Custom)));
            Assert.True(placed.Contains(stage.Placed(picker.Apply)));
            stage.Shot("picker-over-rsi");

            // A colour of the row that reads on every scheme, by a click.
            ColourCell teal = picker.Cells[(ColourPalette.RowForEveryScheme * ColourPalette.Columns) + 4];
            stage.Click(teal);
            Assert.Equal("Teal", teal.Colour.Name);
            Assert.Equal(teal.Colour.Code, stage.Session.Indicators[0].Outputs[0].Colour);
            Assert.True(stage.Pixels(stage.IndicatorPlot(0), teal.Colour.Code) > 50);
        }, width, height);
    }

    [Theory]
    [InlineData(1280, 760)]
    [InlineData(800, 600)]
    public void The_settings_of_MACDEXT_are_named_and_its_long_title_is_cut_and_not_scrolled(int width, int height)
    {
        OnThePlatform($"macdext-{width}x{height}", stage =>
        {
            ListBox list = stage.Workspace.IndicatorList;
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "Rsi");
            IndicatorPickerDriver.Add(stage.Window, stage.Workspace, "MacdExt");

            Assert.Equal("MACD with controllable MA type", stage.Workspace.PropertiesSubject);
            Assert.Equal(
                new[]
                {
                    "Fast period", "Fast MA type", "Slow period", "Slow MA type", "Signal period", "Signal MA type",
                    "MACD colour", "MACD signal colour", "MACD hist colour",
                },
                stage.Labels());
            Assert.Equal(3, stage.Rows().Count(row => row.Editor is NumericUpDown));
            Assert.Equal(3, stage.Rows().Count(row => row.Editor is ComboBox));
            Assert.Equal(3, stage.Rows().Count(row => row.Editor is ColourField));

            // The row of the list: its title in full is too wide for the
            // column, so it is cut with an ellipsis on one line.
            const string whole = "MACDEXT (10, Ema, 20, Ema, 12, Ema)";
            Assert.Equal(whole, list.Items[1]!.ToString());
            TextBlock Title(int row) => list.ContainerFromIndex(row)!.GetVisualDescendants().OfType<TextBlock>().First();
            TextBlock title = Title(1);
            Assert.Equal(whole, title.Text);
            Assert.True(title.TextLayout.TextLines.Count == 1, "the title runs over more than one line");
            Assert.True(title.TextLayout.TextLines[0].HasCollapsed, "the title is not cut with an ellipsis");
            Assert.False(Title(0).TextLayout.TextLines[0].HasCollapsed, "RSI (14) is cut though there is room for it");
            Assert.Equal(list.ContainerFromIndex(0)!.Bounds.Height, list.ContainerFromIndex(1)!.Bounds.Height);

            // Nothing of the list is wider than the list: there is no
            // scroll bar under it, and the remove mark is in sight.
            ScrollViewer scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroller.Extent.Width <= scroller.Viewport.Width, $"the rows are {scroller.Extent.Width} wide in {scroller.Viewport.Width}");
            Assert.DoesNotContain(
                list.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>(),
                bar => bar.Orientation == Avalonia.Layout.Orientation.Horizontal && bar.IsEffectivelyVisible && bar.Bounds.Height > 0);
            Rect listPlaced = stage.Placed(list);
            Button remove = list.ContainerFromIndex(1)!.GetVisualDescendants().OfType<Button>().Single();
            Assert.True(listPlaced.Contains(stage.Placed(remove)), "the remove mark of the long row is out of sight");

            // The tooltip has the title whole, and the indicator's full name.
            Assert.Equal(whole + "\nMACD with controllable MA type", ToolTip.GetTip(title));
            Assert.Equal("RSI (14)\nRelative Strength Index", ToolTip.GetTip(Title(0)));
            stage.Shot("macdext-properties");

            // The rows that do not fit are a turn of the wheel away: the
            // first is in sight to begin with, and the last is reached.
            ScrollViewer surface = stage.Workspace.PropertyRows.GetVisualAncestors().OfType<ScrollViewer>().First();
            Control first = stage.Workspace.PropertyRows.Children[0];
            Control last = stage.Workspace.PropertyRows.Children[^1];
            Assert.True(stage.Placed(surface).Contains(stage.Placed(first)), "the first setting is not in sight");
            Assert.False(stage.Placed(surface).Contains(stage.Placed(last)), "all nine rows fit: the wheel is not needed here");
            Point overLabels = new(stage.Placed(surface).X + 30, stage.Placed(surface).Center.Y);
            for (int turn = 0; turn < 12; turn++)
            {
                stage.WheelDown(overLabels);
            }

            Assert.True(stage.Placed(surface).Contains(stage.Placed(last)), "the wheel does not reach the last setting");
            Assert.Equal("MACD hist colour", stage.Labels()[^1]);
            stage.Shot("macdext-last-rows");

            // A setting changed rewords the row and its tooltip with it.
            NumericUpDown fast = (NumericUpDown)stage.Rows()[0].Editor;
            fast.Value = 9;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("MACDEXT (9, Ema, 20, Ema, 12, Ema)", Title(1).Text);
            Assert.Equal("MACDEXT (9, Ema, 20, Ema, 12, Ema)\nMACD with controllable MA type", ToolTip.GetTip(Title(1)));
        }, width, height);
    }

    [Fact]
    public void The_rows_of_the_property_surface_say_what_each_setting_is()
    {
        OnThePlatform("setting-names", stage =>
        {
            string[] Settings(string indicator)
            {
                IndicatorPickerDriver.Add(stage.Window, stage.Workspace, indicator);
                return stage.Rows().Where(row => row.Editor is not ColourField).Select(row => row.Label).ToArray();
            }

            Assert.Equal(new[] { "Fast period", "Slow period", "Signal period" }, Settings("Macd"));
            Assert.Equal(new[] { "Period", "Deviations up", "Deviations down", "MA type" }, Settings("Bbands"));
            stage.Shot("bollinger");
            Assert.Equal(
                new[] { "Fast %K period", "Slow %K period", "Slow %K MA type", "Slow %D period", "Slow %D MA type" },
                Settings("Stoch"));
            stage.Shot("stochastic");
            Assert.Equal(new[] { "Acceleration", "Maximum" }, Settings("Sar"));
            Assert.Equal(new[] { "Fast %K period", "Slow %K period", "Slow %D period" }, Settings("STO"));

            // No row of any of them is numbered where it should be named.
            Assert.DoesNotContain(stage.Labels(), label => label.StartsWith("Parameter", StringComparison.Ordinal));
        });
    }
}
