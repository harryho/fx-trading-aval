using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using SkiaSharp;
using Xunit;

// The framework's name for this one stays reachable under its qualified
// name; the file's plain name is the rewrite's own.
using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace fxpa.tests;

/// <summary>
/// The trader's view of the price chart, on the real control with the
/// bundled history and events delivered to the shown window: the first
/// view and the view after a period change end at the newest bar with no
/// empty plot beside it or under it, the prices follow the bars as the
/// view is panned, the menu's "Fit screen" brings the opening view back,
/// the time labels and the grid stand clear at every period, a window
/// that changes size keeps the same bars in view, the price plot keeps
/// its half of the chart however many indicators are added, and every
/// pane's price labels and grid lines keep their room as they are. A
/// zoom keeps the newest bar at the plot's right edge wherever the view
/// ends there and leaves no plot empty beside it anywhere, and a window
/// too narrow for its bars keeps the prices on the bars it still shows.
/// </summary>
public class WorkspaceViewTests
{
    private sealed class Stage
    {
        public Stage(Window window, WorkspaceControl workspace, AnalysisSession session)
        {
            Window = window;
            Workspace = workspace;
            Session = session;
        }

        public Window Window { get; }

        public WorkspaceControl Workspace { get; }

        public AnalysisSession Session { get; }

        public FxpaChart Chart => Workspace.Chart;

        public ChartViewState View => Session.View;

        /// <summary>
        /// Runs the pending layout and the platform's own render pass, and
        /// hands back the frame the window then shows: what the trader
        /// sees, not a fresh paint.
        /// </summary>
        public SKBitmap Shown()
        {
            Dispatcher.UIThread.RunJobs();
            using WriteableBitmap? frame = Window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            return Decode(frame!);
        }

        /// <summary>
        /// The window painted afresh, as its next repaint would paint it.
        /// A frame shown that differs from this one was painted before
        /// the view settled.
        /// </summary>
        public SKBitmap Repainted()
        {
            var size = new PixelSize((int)Window.ClientSize.Width, (int)Window.ClientSize.Height);
            using var target = new RenderTargetBitmap(size, new Vector(96, 96));
            target.Render(Window);
            return Decode(target);
        }

        private static SKBitmap Decode(Bitmap frame)
        {
            using var stream = new MemoryStream();
            frame.Save(stream);
            stream.Position = 0;
            return SKBitmap.Decode(stream);
        }

        public Point Centre(Control control)
            => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

        /// <summary>A window point inside the price plot, by fractions of its size.</summary>
        public Point InPlot(double across, double down)
        {
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            PixelRect plot = View.PlotArea;
            return new Point(
                Math.Round(origin.X + plot.X + plot.Width * across),
                Math.Round(origin.Y + plot.Y + plot.Height * down));
        }

        public void Click(Point at)
        {
            Window.MouseDown(at, MouseButton.Left);
            Window.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>
        /// Chooses a period as the trader does: a click on the drop-down,
        /// then a click on the period's row in the list it opens.
        /// </summary>
        public void ChoosePeriod(Interval period)
        {
            ComboBox chooser = Workspace.PeriodChooser;
            Click(Centre(chooser));
            Assert.True(chooser.IsDropDownOpen, "the period drop-down did not open");

            int row = new List<Interval>(WorkspaceEditor.Periods).IndexOf(period);
            Control? item = chooser.ContainerFromIndex(row);
            Assert.NotNull(item);
            Click(Centre(item!));
        }

        /// <summary>
        /// Adds an indicator as the trader does: through the picker.
        /// </summary>
        public void AddIndicator(string type) => IndicatorPickerDriver.Add(Window, Workspace, type);

        public void Drag(Point from, Point to)
        {
            Window.MouseDown(from, MouseButton.Left);
            Window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
            Window.MouseMove(to);
            Window.MouseUp(to, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>
        /// Wheel notches over the plot, half way across it unless told
        /// where. A notch down pans toward the older bars; with Shift
        /// held a notch zooms the prices, with Control held it zooms
        /// across, and with both it zooms both ways about the pointer.
        /// </summary>
        public void Wheel(int notches, RawInputModifiers modifiers = RawInputModifiers.None, double across = 0.5)
        {
            Point over = InPlot(across, 0.5);
            for (int i = 0; i < Math.Abs(notches); i++)
            {
                Window.MouseWheel(over, new Vector(0, Math.Sign(notches)), modifiers);
            }

            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>
        /// The plot's prices are those of the bars it shows: the range the
        /// display limit's rule gives the bars from the one at the plot's
        /// left edge up to, not including, the one at its right edge.
        /// </summary>
        public void AssertPricesAreTheBarsInView(string where)
        {
            RectF window = View.DrawingSpaceWindow();
            RectF limit = View.DisplayLimit;
            int first = (int)(Math.Max(window.X, limit.X) / View.Pitch);
            int end = (int)(Math.Min(window.Right, limit.Right) / View.Pitch);
            Assert.True(end > first, $"{where}: no bar is in view");

            float low = float.MaxValue;
            float high = float.MinValue;
            var run = Session.Bars.Skip(first).Take(end - first).ToList();
            ChartScale.GetSingleSeriesMinMax(
                new ValueSeries("high", run.Select(bar => (float)bar.High).ToArray()), null, null, ref low, ref high);
            ChartScale.GetSingleSeriesMinMax(
                new ValueSeries("low", run.Select(bar => (float)bar.Low).ToArray()), null, null, ref low, ref high);
            Assert.True(
                Math.Abs(window.Y - low) < 0.00002f && Math.Abs(window.Top - high) < 0.00002f,
                $"{where}: the plot shows {window.Y} to {window.Top} and the bars in view range from {low} to {high}");
        }

        /// <summary>
        /// Chooses an item of the chart's own menu as the trader does: a
        /// right click on the plot, then a click on the item.
        /// </summary>
        public void ChooseFromMenu(string item)
        {
            Point onThePlot = InPlot(0.5, 0.5);
            Window.MouseDown(onThePlot, MouseButton.Right);
            Window.MouseUp(onThePlot, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Chart.ContextMenu is { IsOpen: true }, "the chart's menu did not open");

            MenuItem? entry = Chart.ContextMenu!.Items.OfType<MenuItem>()
                .FirstOrDefault(candidate => candidate.Header as string == item);
            Assert.NotNull(entry);
            Window.MouseMove(Centre(entry!));
            Click(Centre(entry!));
        }

        /// <summary>
        /// The view is fitted and can be read: the series ends the chart
        /// shift's room short of the plot's right edge, no time label
        /// runs into the next, and the grid's lines keep their distance. The labels and the lines are
        /// the ones the painter builds for the control's own view.
        /// </summary>
        public void AssertReadable(string where)
        {
            PixelRect plot = View.PlotArea;
            Assert.True(
                Math.Abs(EndOfTheSeries() - EndOfTheView()) <= 0.5f,
                $"{where}: the series ends at column {EndOfTheSeries()} and the plot at {plot.Right}");

            using SKBitmap painted = DrawingFixture.Paint(
                Session, out ChartSurface surface, (int)Math.Ceiling(Chart.Bounds.Width), (int)Math.Ceiling(Chart.Bounds.Height));
            PaneSurface pane = surface.Panes[0];
            using var font = new SKFont(SKTypeface.Default, View.Appearance.AxisLabelFontSize);

            List<XAxisTick> ticks = pane.XTicks.OrderBy(tick => tick.PixelX).ToList();
            Assert.True(ticks.Count > 0, $"{where}: the time axis carries no label");
            for (int i = 1; i < ticks.Count; i++)
            {
                float room = ticks[i].PixelX - ticks[i - 1].PixelX;
                float width = font.MeasureText(ticks[i - 1].Label);
                Assert.True(
                    room >= width,
                    $"{where}: the label '{ticks[i - 1].Label}' is {width} pixels wide and the next one starts {room} pixels after it");
            }

            // The source's rule keeps the vertical lines more than forty
            // pixels apart at any scale; the horizontal ones are the price
            // ladder's, twenty or so to a plot.
            List<float> columns = pane.GridLines.Where(line => line.X1 == line.X2)
                .Select(line => line.X1 * View.ViewZoom).OrderBy(x => x).ToList();
            for (int i = 1; i < columns.Count; i++)
            {
                Assert.True(
                    columns[i] - columns[i - 1] >= 40f,
                    $"{where}: two vertical grid lines are {columns[i] - columns[i - 1]} pixels apart");
            }

            List<float> rows = pane.GridLines.Where(line => line.Y1 == line.Y2)
                .Select(line => line.Y1 * View.ViewZoomY * View.PriceScale).OrderBy(y => y).ToList();
            for (int i = 1; i < rows.Count; i++)
            {
                Assert.True(
                    rows[i] - rows[i - 1] >= 16f,
                    $"{where}: two horizontal grid lines are {rows[i] - rows[i - 1]} pixels apart");
            }
        }

        /// <summary>
        /// In every pane, two neighbouring price labels and two
        /// neighbouring horizontal grid lines stand at least twelve pixels
        /// apart. The labels and the lines are the ones the painter builds
        /// for the control's own view.
        /// </summary>
        public void AssertLaddersHaveRoom(string where)
        {
            using SKBitmap painted = DrawingFixture.Paint(
                Session, out ChartSurface surface, (int)Math.Ceiling(Chart.Bounds.Width), (int)Math.Ceiling(Chart.Bounds.Height));
            for (int index = 0; index < surface.Panes.Count; index++)
            {
                PaneSurface pane = surface.Panes[index];
                List<float> labels = pane.YLabels.Select(label => label.LabelY).OrderBy(y => y).ToList();
                for (int i = 1; i < labels.Count; i++)
                {
                    Assert.True(
                        labels[i] - labels[i - 1] >= 11.99f,
                        $"{where}: in pane {index} two price labels are {labels[i] - labels[i - 1]} pixels apart");
                }

                float rowsToAUnit = Math.Abs(pane.Transform.DrawingSpaceTransform.Elements[3]);
                List<float> rows = pane.GridLines.Where(line => line.Y1 == line.Y2)
                    .Select(line => line.Y1 * rowsToAUnit).OrderBy(y => y).ToList();
                for (int i = 1; i < rows.Count; i++)
                {
                    Assert.True(
                        rows[i] - rows[i - 1] >= 11.99f,
                        $"{where}: in pane {index} two horizontal grid lines are {rows[i] - rows[i - 1]} pixels apart");
                }
            }
        }

        /// <summary>The pixel column the series' own end is drawn at.</summary>
        public float EndOfTheSeries()
            => View.PixelAt(new Pt(View.DisplayLimit.Right, View.DisplayLimit.Y)).X;

        /// <summary>The pixel column the series' own start is drawn at.</summary>
        public float StartOfTheSeries()
            => View.PixelAt(new Pt(View.DisplayLimit.X, View.DisplayLimit.Y)).X;

        /// <summary>
        /// The column a view at its end draws the series' end at: the
        /// plot's right edge, less the room the chart shift keeps there.
        /// </summary>
        public float EndOfTheView() => View.PlotArea.Right - View.EndRoom;

        /// <summary>
        /// The series' end is drawn where a view at its end draws it: no
        /// more of the plot is left empty right of the newest bar than
        /// the chart shift's room, and no bar lies beyond it.
        /// </summary>
        public void AssertEndsAtTheNewestBar(string where)
        {
            float edge = EndOfTheView();
            Assert.True(
                Math.Abs(EndOfTheSeries() - edge) <= 0.5f,
                $"{where}: the series ends at column {EndOfTheSeries()} and the plot at {edge}");
        }

        /// <summary>
        /// How many pixels of the price plot, between two of its columns
        /// and within a band of its height given by fractions from the
        /// top, are a candle's. The painter draws a candle in these two
        /// colours, unblended, and nothing else in a plot with no drawing
        /// on it.
        /// </summary>
        public int CandlePixels(SKBitmap frame, float fromColumn, float toColumn, float fromDown = 0f, float toDown = 1f)
        {
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            PixelRect plot = View.PlotArea;
            int count = 0;
            for (int y = (int)(origin.Y + plot.Y + plot.Height * fromDown); y < (int)(origin.Y + plot.Y + plot.Height * toDown); y++)
            {
                for (int x = (int)Math.Floor(origin.X + fromColumn); x < (int)Math.Ceiling(origin.X + toColumn); x++)
                {
                    SKColor pixel = frame.GetPixel(x, y);
                    string hex = $"#{pixel.Red:X2}{pixel.Green:X2}{pixel.Blue:X2}";
                    if (hex == DirectionColours.Up.Line || hex == DirectionColours.Down.Line)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        /// <summary>Whether two frames show the same chart, pixel for pixel.</summary>
        public bool SameChart(SKBitmap one, SKBitmap other)
        {
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            for (int y = (int)origin.Y; y < (int)(origin.Y + Chart.Bounds.Height); y++)
            {
                for (int x = (int)origin.X; x < (int)(origin.X + Chart.Bounds.Width); x++)
                {
                    if (one.GetPixel(x, y) != other.GetPixel(x, y))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    /// <summary>
    /// The workspace on the bundled history, shown in a window of the
    /// given size and not yet painted.
    /// </summary>
    private static void OnThePlatform(int width, int height, Action<Stage> work)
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
                work(new Stage(window, workspace, session));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void The_first_view_ends_at_the_newest_bar_and_the_first_frame_already_shows_it()
    {
        OnThePlatform(1024, 640, stage =>
        {
            using SKBitmap shown = stage.Shown();
            PixelRect plot = stage.View.PlotArea;

            // The bundled history has more bars than the plot has pixels,
            // so the fit stops at one pixel per bar - and the bars in view
            // are the newest, not the oldest.
            Assert.Equal(3300, stage.Session.Bars.Count);
            Assert.Equal(1f / stage.View.Pitch, stage.View.ViewZoom, 5);

            // The newest bar stands the chart shift's room short of the
            // plot's right edge, and the room is empty.
            float end = stage.EndOfTheView();
            Assert.Equal(48f, plot.Right - end);
            Assert.InRange(stage.EndOfTheSeries(), end - 0.5f, end + 0.5f);
            Assert.Equal(0, stage.CandlePixels(shown, end + 1f, plot.Right));
            Assert.True(stage.StartOfTheSeries() < plot.X, "the oldest bars are not the ones that gave way");

            // The prices are scaled to those bars, not to the whole
            // series: they reach into the plot's top quarter and into its
            // bottom quarter.
            Assert.True(
                stage.View.DrawingSpaceWindow().Height < stage.View.DisplayLimit.Height,
                "the prices in view are the whole series' range");
            Assert.True(stage.CandlePixels(shown, plot.X, plot.Right, 0f, 0.25f) > 0, "no bar reaches the plot's top quarter");
            Assert.True(stage.CandlePixels(shown, plot.X, plot.Right, 0.75f, 1f) > 0, "no bar reaches the plot's bottom quarter");

            // The frame the trader is shown first is that view's own: the
            // newest bar is drawn in the last two columns before the
            // room, and a fresh paint would change nothing.
            Assert.True(stage.CandlePixels(shown, end - 2f, end) > 0, "no bar is drawn at the view's end");
            using SKBitmap repainted = stage.Repainted();
            Assert.True(stage.SameChart(shown, repainted), "the first frame shown was painted before the fit");
        });
    }

    [Fact]
    public void A_period_chosen_from_the_drop_down_fits_the_view_again()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();

            stage.ChoosePeriod(Interval.MIN60);
            using SKBitmap hourly = stage.Shown();
            PixelRect plot = stage.View.PlotArea;

            // At eight pixels a bar the hourly series is narrower than the
            // plot: left as it was drawn, it would end short of the edge.
            Assert.Equal(Interval.MIN60, stage.Session.Period);
            Assert.True(stage.View.DisplayLimit.Width < plot.Width, "the hourly series is not narrower than the plot");

            // Fitted, it fills the plot from its left edge to the chart
            // shift's room, and the newest bar is drawn in the last
            // bar-width before the room.
            float end = stage.EndOfTheView();
            Assert.InRange(stage.StartOfTheSeries(), plot.X - 0.5f, plot.X + 0.5f);
            Assert.InRange(stage.EndOfTheSeries(), end - 0.5f, end + 0.5f);
            float barWidth = stage.View.ViewZoom * stage.View.Pitch;
            Assert.True(stage.CandlePixels(hourly, end - barWidth, end) > 0, "no bar is drawn at the view's end");
            Assert.Equal(0, stage.CandlePixels(hourly, end + 1f, plot.Right));
            using SKBitmap repainted = stage.Repainted();
            Assert.True(stage.SameChart(hourly, repainted), "the frame shown after the period change was painted before the fit");

            // Back on the minutes the bars outnumber the pixels again, and
            // the view ends at the newest of them.
            stage.ChoosePeriod(Interval.MIN1);
            stage.Shown().Dispose();
            Assert.Equal(3300, stage.Session.Bars.Count);
            Assert.Equal(1f / stage.View.Pitch, stage.View.ViewZoom, 5);
            Assert.InRange(stage.EndOfTheSeries(), end - 0.5f, end + 0.5f);
        });
    }

    [Fact]
    public void At_every_period_in_every_window_the_view_is_fitted_and_its_labels_and_grid_stand_clear()
    {
        // The smallest window the trader's can be made, the restored one
        // and a maximised one.
        foreach ((int width, int height) in new[] { (800, 600), (1024, 640), (1920, 1040) })
        {
            OnThePlatform(width, height, stage =>
            {
                stage.Shown().Dispose();
                stage.AssertReadable($"{width} wide, on opening");

                // The other seven periods in turn, and then the minutes
                // again: nine views to a window.
                var periods = new List<Interval>(WorkspaceEditor.Periods);
                foreach (Interval period in periods.Skip(1).Append(periods[0]))
                {
                    stage.ChoosePeriod(period);
                    stage.Shown().Dispose();
                    Assert.Equal(period, stage.Session.Period);
                    stage.AssertReadable($"{width} wide, at {period}");
                }
            });
        }
    }

    [Fact]
    public void Fit_screen_on_the_charts_menu_brings_back_the_opening_view()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();
            ChartViewState view = stage.View;
            (float Zoom, float Pan, float ZoomY, float PanY) opening =
                (view.ViewZoom, view.ViewPan, view.ViewZoomY, view.ViewPanY);

            // Away from it: twice as close, by the menu, and then a drag.
            stage.ChooseFromMenu(ChartContextMenu.ZoomInItem);
            stage.Drag(stage.InPlot(0.30, 0.40), stage.InPlot(0.60, 0.55));
            stage.Shown().Dispose();
            Assert.NotEqual(opening.Zoom, view.ViewZoom);

            stage.ChooseFromMenu(ChartContextMenu.FitScreenItem);
            using SKBitmap shown = stage.Shown();

            Assert.Equal(opening.Zoom, view.ViewZoom, 5);
            Assert.Equal(opening.Pan, view.ViewPan, 2);
            Assert.Equal(opening.ZoomY, view.ViewZoomY, 4);
            Assert.Equal(opening.PanY, view.ViewPanY, 1);
            using SKBitmap repainted = stage.Repainted();
            Assert.True(stage.SameChart(shown, repainted), "the frame shown after Fit screen was painted before the fit");
        });
    }

    [Fact]
    public void A_window_that_changes_size_keeps_the_same_bars_in_view_up_to_the_newest()
    {
        OnThePlatform(640, 480, stage =>
        {
            stage.Shown().Dispose();
            RectF small = stage.View.DrawingSpaceWindow();
            float smallPlot = stage.View.PlotArea.Width;

            stage.Window.Width = 1024;
            stage.Window.Height = 640;
            using SKBitmap grown = stage.Shown();
            PixelRect plot = stage.View.PlotArea;
            RectF wide = stage.View.DrawingSpaceWindow();

            // The plot grew, and the bars it showed are bars it shows
            // still, spread wider, the newest of them where a view at
            // its end has it. The room there is so many pixels whatever
            // the plot's width, so the wider plot takes in a few older
            // bars as well: a tenth as many again, and no more.
            Assert.True(plot.Width > smallPlot * 2, "the plot did not grow with the window");
            Assert.InRange(stage.EndOfTheSeries(), stage.EndOfTheView() - 0.5f, stage.EndOfTheView() + 0.5f);
            Assert.True(wide.X <= small.X + 1f, "the wider plot lost bars the narrower one showed");
            Assert.True(small.X - wide.X < small.Width * 0.1f, "the wider plot shows far more bars than the narrower one did");
            using SKBitmap repainted = stage.Repainted();
            Assert.True(stage.SameChart(grown, repainted), "the frame shown after the resize was painted before the view followed");

            // Shrunk again, the same bars are back at one pixel each.
            stage.Window.Width = 640;
            stage.Window.Height = 480;
            stage.Shown().Dispose();
            RectF again = stage.View.DrawingSpaceWindow();
            Assert.Equal(smallPlot, stage.View.PlotArea.Width);
            Assert.Equal(small.X, again.X, 1);
            Assert.Equal(small.Right, again.Right, 1);
        });
    }

    [Fact]
    public void The_prices_follow_the_bars_through_a_wheel_step_and_through_a_drag()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();
            ChartViewState view = stage.View;
            RectF opening = view.DrawingSpaceWindow();

            // Six notches toward the older bars: other bars are in view,
            // and the plot's prices are theirs.
            stage.Wheel(-6);
            using SKBitmap wheeled = stage.Shown();
            stage.AssertPricesAreTheBarsInView("after the wheel");
            RectF afterTheWheel = view.DrawingSpaceWindow();
            Assert.True(afterTheWheel.Right < opening.Right - 1000f, "the wheel did not pan the view toward the older bars");
            using SKBitmap repainted = stage.Repainted();
            Assert.True(stage.SameChart(wheeled, repainted), "the frame shown after the wheel was painted before the prices followed");

            // A drag further back, slanting down the plot: the bars come
            // across with the hand, and the prices are still theirs - the
            // slant moves nothing.
            stage.Drag(stage.InPlot(0.15, 0.30), stage.InPlot(0.85, 0.70));
            stage.Shown().Dispose();
            stage.AssertPricesAreTheBarsInView("after the drag");
            Assert.True(
                view.DrawingSpaceWindow().Right < afterTheWheel.Right - 1000f,
                "the drag did not pan the view toward the older bars");
        });
    }

    [Fact]
    public void The_prices_follow_the_bars_through_the_menus_two_zooms()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();
            ChartViewState view = stage.View;
            float opening = view.ViewZoom;

            // Twice as close: half the bars are in view, and the prices
            // are theirs.
            stage.ChooseFromMenu(ChartContextMenu.ZoomInItem);
            stage.Shown().Dispose();
            stage.AssertPricesAreTheBarsInView("after Zoom In");
            Assert.Equal(opening * 2f, view.ViewZoom, 5);

            // And out again: the bars that come back are inside the
            // plot's prices at once, in the frame the item's click shows.
            stage.ChooseFromMenu(ChartContextMenu.ZoomOutItem);
            using SKBitmap shown = stage.Shown();
            stage.AssertPricesAreTheBarsInView("after Zoom Out");
            Assert.Equal(opening, view.ViewZoom, 5);
            using SKBitmap repainted = stage.Repainted();
            Assert.True(stage.SameChart(shown, repainted), "the frame shown after Zoom Out was painted before the prices followed");
        });
    }

    [Fact]
    public void A_vertical_zoom_by_the_wheel_stays_through_a_pan_until_a_fit()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();
            ChartViewState view = stage.View;
            float before = view.ViewZoomY;

            // Shift and the wheel zoom the prices alone, and no fit takes
            // that back.
            stage.Wheel(2, RawInputModifiers.Shift);
            stage.Shown().Dispose();
            Assert.Equal(before * 1.12f * 1.12f, view.ViewZoomY, 3);

            // A pan keeps the scale the trader fixed; Fit screen does not.
            stage.Wheel(-1);
            stage.Shown().Dispose();
            Assert.Equal(before * 1.12f * 1.12f, view.ViewZoomY, 3);
            stage.Session.FitView();
            stage.Shown().Dispose();
            stage.AssertPricesAreTheBarsInView("after Fit screen");
        });
    }

    [Fact]
    public void With_one_to_five_indicators_every_panes_price_labels_and_grid_lines_keep_their_room()
    {
        foreach ((int width, int height) in new[] { (640, 480), (1024, 640), (1920, 1040) })
        {
            OnThePlatform(width, height, stage =>
            {
                stage.Shown().Dispose();

                // Five indicators of five kinds, each in a pane of its own
                // under the price pane.
                foreach (string name in EnhancedIndicators.Names)
                {
                    stage.Session.AddIndicator(EnhancedIndicators.Create(name));
                    stage.Shown().Dispose();
                    int panes = stage.Chart.Binding!.Panes.Count;
                    stage.AssertLaddersHaveRoom($"{width} wide, {panes} indicators");
                }

                Assert.Equal(5, stage.Chart.Binding!.Panes.Count);
            });
        }
    }

    [Fact]
    public void The_price_plot_keeps_half_the_chart_at_any_indicator_count_and_still_takes_a_drawing()
    {
        OnThePlatform(800, 600, stage =>
        {
            stage.Shown().Dispose();
            int chart = (int)Math.Ceiling(stage.Chart.Bounds.Height);

            for (int count = 1; count <= 12; count++)
            {
                stage.AddIndicator("Adx");
                stage.Shown().Dispose();
                Assert.Equal(count, stage.Chart.Binding!.Panes.Count);

                // The price pane's half of the chart, less the 25 rows its
                // top margin and its time axis take.
                float plot = stage.View.PlotArea.Height;
                Assert.True(
                    plot >= chart - chart / 2 - 25,
                    $"with {count} indicators the price plot is {plot} rows of a chart of {chart}");

                if (count == 5)
                {
                    stage.Click(stage.Centre(stage.Workspace.ToolButton(DrawingKind.Segment)));
                    stage.Click(stage.InPlot(0.30, 0.30));
                    stage.Window.MouseMove(stage.InPlot(0.60, 0.70));
                    stage.Click(stage.InPlot(0.60, 0.70));
                    Assert.Equal(1, stage.Session.Drawings.Count);
                }
            }
        });
    }

    [Fact]
    public void A_zoom_of_a_fitted_view_keeps_the_newest_bar_at_the_plots_right_edge_at_every_period()
    {
        foreach ((int width, int height) in new[] { (1024, 640), (1920, 1040) })
        {
            OnThePlatform(width, height, stage =>
            {
                stage.Shown().Dispose();
                ChartViewState view = stage.View;

                foreach (Interval period in new[] { Interval.MIN15, Interval.MIN60, Interval.DAY1 })
                {
                    string where = $"{width} wide, at {period}";
                    stage.ChoosePeriod(period);
                    stage.Shown().Dispose();
                    PixelRect plot = view.PlotArea;
                    float fitted = view.ViewZoom;
                    float end = stage.EndOfTheView();
                    float middle = plot.X + (end - plot.X) / 2f;

                    // The plot holds the whole series, from its left edge
                    // to the chart shift's room. Zoomed out the series is
                    // half as wide, and it is the right half of that
                    // stretch that it keeps: the empty half is the left.
                    stage.ChooseFromMenu(ChartContextMenu.ZoomOutItem);
                    using SKBitmap zoomedOut = stage.Shown();
                    Assert.Equal(fitted / 2f, view.ViewZoom, 5);
                    stage.AssertEndsAtTheNewestBar($"{where}, after Zoom Out");
                    Assert.InRange(stage.StartOfTheSeries(), middle - 0.5f, middle + 0.5f);
                    Assert.Equal(0, stage.CandlePixels(zoomedOut, plot.X, middle - 1f));
                    Assert.True(
                        stage.CandlePixels(zoomedOut, end - view.ViewZoom * view.Pitch, end) > 0,
                        $"{where}, after Zoom Out: no bar is drawn at the view's end");
                    stage.AssertPricesAreTheBarsInView($"{where}, after Zoom Out");
                    using SKBitmap repainted = stage.Repainted();
                    Assert.True(
                        stage.SameChart(zoomedOut, repainted),
                        $"{where}: the frame shown after Zoom Out was painted before the view settled");

                    // Nothing lies beyond either edge of the plot, so a
                    // wheel notch and a drag are refused - and the series
                    // is where it was after each.
                    stage.Wheel(-1);
                    stage.Shown().Dispose();
                    stage.AssertEndsAtTheNewestBar($"{where}, after a wheel notch");
                    Assert.True(Math.Abs(stage.StartOfTheSeries() - middle) <= 0.5f, $"DEBUG {where} start {stage.StartOfTheSeries()} end {stage.EndOfTheSeries()} plot {plot} live {view.PlotArea} fitted {fitted} zoom {view.ViewZoom} limit {view.DisplayLimit} room {view.EndRoom}");
                    stage.Drag(stage.InPlot(0.30, 0.40), stage.InPlot(0.60, 0.55));
                    stage.Shown().Dispose();
                    stage.AssertEndsAtTheNewestBar($"{where}, after a wheel notch and a drag");
                    Assert.True(Math.Abs(stage.StartOfTheSeries() - middle) <= 0.5f, $"DEBUG {where} start {stage.StartOfTheSeries()} end {stage.EndOfTheSeries()} plot {plot} live {view.PlotArea} fitted {fitted} zoom {view.ViewZoom} limit {view.DisplayLimit} room {view.EndRoom}");

                    // Zoomed in again it fills the plot as it did; and
                    // once more, the plot holds the newer half of its bars.
                    stage.ChooseFromMenu(ChartContextMenu.ZoomInItem);
                    stage.Shown().Dispose();
                    Assert.Equal(fitted, view.ViewZoom, 5);
                    Assert.InRange(stage.StartOfTheSeries(), plot.X - 0.5f, plot.X + 0.5f);
                    stage.AssertEndsAtTheNewestBar($"{where}, zoomed back in");

                    stage.ChooseFromMenu(ChartContextMenu.ZoomInItem);
                    using SKBitmap zoomedIn = stage.Shown();
                    Assert.Equal(fitted * 2f, view.ViewZoom, 4);
                    stage.AssertEndsAtTheNewestBar($"{where}, after Zoom In");
                    Assert.True(
                        stage.CandlePixels(zoomedIn, end - view.ViewZoom * view.Pitch, end) > 0,
                        $"{where}, after Zoom In: no bar is drawn at the plot's right edge");
                    stage.AssertPricesAreTheBarsInView($"{where}, after Zoom In");

                    // The wheel with Control held zooms the same way.
                    stage.Wheel(-2, RawInputModifiers.Control);
                    stage.Shown().Dispose();
                    Assert.Equal(fitted * 2f * 0.88f * 0.88f, view.ViewZoom, 3);
                    stage.AssertEndsAtTheNewestBar($"{where}, after two Control-held notches out");
                    stage.AssertPricesAreTheBarsInView($"{where}, after two Control-held notches out");

                    stage.Wheel(3, RawInputModifiers.Control);
                    stage.Shown().Dispose();
                    stage.AssertEndsAtTheNewestBar($"{where}, after three Control-held notches in");
                    stage.AssertPricesAreTheBarsInView($"{where}, after three Control-held notches in");
                }
            });
        }
    }

    [Fact]
    public void From_the_opening_view_a_zoom_keeps_the_newest_bars_and_among_the_older_ones_it_keeps_the_plots_left_edge()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();
            ChartViewState view = stage.View;
            PixelRect plot = view.PlotArea;
            (float Zoom, float Pan) opening = (view.ViewZoom, view.ViewPan);
            float end = stage.EndOfTheView();

            // The opening view ends at the newest bar, at one pixel a bar.
            // Twice as close, the plot holds the newer half of those bars.
            stage.ChooseFromMenu(ChartContextMenu.ZoomInItem);
            using SKBitmap zoomedIn = stage.Shown();
            Assert.Equal(opening.Zoom * 2f, view.ViewZoom, 5);
            stage.AssertEndsAtTheNewestBar("after Zoom In from the opening view");
            Assert.True(
                stage.CandlePixels(zoomedIn, end - 2f, end) > 0,
                "after Zoom In from the opening view: no bar is drawn at the view's end");

            // Out again is the opening view. Out once more changes nothing:
            // the scale is at its floor of one pixel a bar.
            stage.ChooseFromMenu(ChartContextMenu.ZoomOutItem);
            stage.Shown().Dispose();
            Assert.Equal(opening.Zoom, view.ViewZoom, 5);
            Assert.Equal(opening.Pan, view.ViewPan, 2);
            stage.ChooseFromMenu(ChartContextMenu.ZoomOutItem);
            stage.Shown().Dispose();
            Assert.Equal(opening.Zoom, view.ViewZoom, 5);
            Assert.Equal(opening.Pan, view.ViewPan, 2);

            // Six notches back the view no longer ends at the newest bar,
            // and there a zoom keeps the bar at the plot's left edge, as
            // the Windows app's does.
            stage.Wheel(-6);
            stage.Shown().Dispose();
            float left = view.DrawingSpaceWindow().X;
            Assert.True(stage.EndOfTheSeries() > end + 700f, "the wheel did not leave the newest bars");

            stage.ChooseFromMenu(ChartContextMenu.ZoomInItem);
            stage.Shown().Dispose();
            Assert.Equal(opening.Zoom * 2f, view.ViewZoom, 5);
            Assert.Equal(left, view.DrawingSpaceWindow().X, 1);
            stage.AssertPricesAreTheBarsInView("after Zoom In among the older bars");

            stage.ChooseFromMenu(ChartContextMenu.ZoomOutItem);
            stage.Shown().Dispose();
            Assert.Equal(opening.Zoom, view.ViewZoom, 5);
            Assert.Equal(left, view.DrawingSpaceWindow().X, 1);

            // Sixty bars short of the newest, at two pixels a bar, a zoom
            // out about the left edge would reach far past the series'
            // end. It ends at the newest bar instead.
            stage.ChooseFromMenu(ChartContextMenu.FitScreenItem);
            stage.ChooseFromMenu(ChartContextMenu.ZoomInItem);
            stage.Wheel(-1);
            stage.Shown().Dispose();
            Assert.InRange(stage.EndOfTheSeries(), end + 119.5f, end + 120.5f);

            stage.ChooseFromMenu(ChartContextMenu.ZoomOutItem);
            using SKBitmap shown = stage.Shown();
            Assert.Equal(opening.Zoom, view.ViewZoom, 5);
            stage.AssertEndsAtTheNewestBar("after a Zoom Out that would have passed the newest bar");
            stage.AssertPricesAreTheBarsInView("after a Zoom Out that would have passed the newest bar");
            using SKBitmap repainted = stage.Repainted();
            Assert.True(
                stage.SameChart(shown, repainted),
                "the frame shown after that Zoom Out was painted before the view settled");
        });
    }

    [Fact]
    public void A_zoom_about_the_pointer_keeps_the_bar_under_it_and_leaves_no_plot_empty_beside_the_newest()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();
            stage.ChoosePeriod(Interval.MIN60);
            stage.Shown().Dispose();
            ChartViewState view = stage.View;
            PixelRect plot = view.PlotArea;
            float fitted = view.ViewZoom;

            // The bar a quarter of the way across the fitted hourly view.
            Point origin = stage.Chart.TranslatePoint(new Point(0, 0), stage.Window)!.Value;
            Point pointer = stage.InPlot(0.25, 0.5);
            var onTheChart = new Pt((float)(pointer.X - origin.X), (float)(pointer.Y - origin.Y));
            float under = view.DrawingPointAt(onTheChart).X;

            // Control and Shift zoom about the pointer, where the trader
            // put it: that bar stays under it, and the newest bars move
            // on into the room at the view's end and past the plot's
            // right edge.
            stage.Wheel(1, RawInputModifiers.Control | RawInputModifiers.Shift, 0.25);
            stage.Shown().Dispose();
            Assert.Equal(fitted * 1.12f, view.ViewZoom, 4);
            Assert.Equal(under, view.DrawingPointAt(onTheChart).X, 1);
            Assert.True(stage.EndOfTheSeries() > stage.EndOfTheView() + 50f, "the newest bars did not move on");
            Assert.True(stage.EndOfTheSeries() > plot.Right, "the newest bars did not leave the plot");
            stage.AssertPricesAreTheBarsInView("after a Control-and-Shift notch in");

            // Three notches out about the same point would leave 120
            // columns empty right of the newest bar. The view ends at the
            // newest bar instead.
            stage.Wheel(-3, RawInputModifiers.Control | RawInputModifiers.Shift, 0.25);
            using SKBitmap shown = stage.Shown();
            stage.AssertEndsAtTheNewestBar("after three Control-and-Shift notches out");
            stage.AssertPricesAreTheBarsInView("after three Control-and-Shift notches out");
            using SKBitmap repainted = stage.Repainted();
            Assert.True(
                stage.SameChart(shown, repainted),
                "the frame shown after the notches out was painted before the view settled");
        });
    }

    [Fact]
    public void A_window_made_too_narrow_for_its_bars_keeps_the_prices_on_the_bars_it_still_shows()
    {
        OnThePlatform(1920, 1040, stage =>
        {
            stage.Shown().Dispose();
            ChartViewState view = stage.View;

            // The plot's columns left of the chart shift's room, at a pixel a bar.
            int BarsInView()
            {
                RectF window = view.DrawingSpaceWindow();
                return (int)Math.Round((Math.Min(window.Right, view.DisplayLimit.Right) - window.X) / view.Pitch);
            }

            Assert.Equal(1607f, view.PlotArea.Width);
            Assert.Equal(1607 - 48, BarsInView());

            // Restored, and then smaller still. At one pixel a bar the plot
            // keeps the newest of its bars each time, and the prices are
            // theirs in the very frame the new size shows.
            foreach ((int width, int height, int bars) in new[] { (1024, 640, 711 - 48), (800, 600, 487 - 48) })
            {
                string where = $"made {width} by {height}";
                stage.Window.Width = width;
                stage.Window.Height = height;
                using SKBitmap shown = stage.Shown();
                PixelRect plot = view.PlotArea;

                Assert.Equal(bars, BarsInView());
                stage.AssertEndsAtTheNewestBar(where);
                stage.AssertPricesAreTheBarsInView(where);
                Assert.True(
                    stage.CandlePixels(shown, plot.X, plot.Right, 0.75f, 1f) > 0,
                    $"{where}: no bar reaches the plot's bottom quarter");
                using SKBitmap repainted = stage.Repainted();
                Assert.True(
                    stage.SameChart(shown, repainted),
                    $"{where}: the frame shown was painted before the prices followed");
            }

            // Large again, the plot shows those bars and a few older
            // ones spread wider, under the prices of the bars in view.
            RectF small = view.DrawingSpaceWindow();
            stage.Window.Width = 1920;
            stage.Window.Height = 1040;
            stage.Shown().Dispose();
            RectF large = view.DrawingSpaceWindow();

            Assert.Equal(1607f, view.PlotArea.Width);
            Assert.True(
                Math.Abs(BarsInView() - (487 - 48)) <= 48,
                $"the plot made large again shows {BarsInView()} bars, where the small one showed {487 - 48}");
            stage.AssertEndsAtTheNewestBar("made 1920 by 1040 again");
            stage.AssertPricesAreTheBarsInView("made 1920 by 1040 again");
            Assert.Equal(small.Y, large.Y, 4);
            Assert.Equal(small.Top, large.Top, 4);
        });
    }

    [Fact]
    public void The_prices_follow_the_bars_through_a_zoom_by_the_wheel_with_control_held_and_with_shift_as_well()
    {
        OnThePlatform(1024, 640, stage =>
        {
            stage.Shown().Dispose();
            ChartViewState view = stage.View;

            // Among the older bars, three notches back.
            stage.Wheel(-3);
            stage.Shown().Dispose();
            float zoom = view.ViewZoom;
            RectF wide = view.DrawingSpaceWindow();

            // Three notches with Control held: fewer bars in view, from
            // the same left edge, and the plot's prices are theirs - a
            // narrower range than the wider stretch had.
            stage.Wheel(3, RawInputModifiers.Control);
            using SKBitmap shown = stage.Shown();
            RectF closer = view.DrawingSpaceWindow();
            Assert.Equal(zoom * 1.12f * 1.12f * 1.12f, view.ViewZoom, 4);
            Assert.Equal(wide.X, closer.X, 1);
            stage.AssertPricesAreTheBarsInView("after three Control-held notches in");
            Assert.True(closer.Height < wide.Height, "the prices in view are still the wider stretch's");
            using SKBitmap repainted = stage.Repainted();
            Assert.True(
                stage.SameChart(shown, repainted),
                "the frame shown after the Control-held notches was painted before the prices followed");

            // Three more with Shift held as well zoom both ways about the
            // pointer. The prices' half of that does not last: they are
            // the range of the bars then in view.
            stage.Wheel(3, RawInputModifiers.Control | RawInputModifiers.Shift);
            stage.Shown().Dispose();
            Assert.True(view.DrawingSpaceWindow().Width < closer.Width * 0.75f, "the view was not zoomed across");
            stage.AssertPricesAreTheBarsInView("after three Control-and-Shift notches in");
        });
    }
}
