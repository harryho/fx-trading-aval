using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The workspace's chart: the size it asks for, the binding it draws and
/// the pixels that binding reaches. Every rule is driven headlessly: the
/// chart is measured and rendered on the framework's own headless
/// platform, with no display attached. Each fact hands its work to the
/// platform's own thread, which serialises every fact that touches the
/// controls.
/// </summary>
public class WorkspaceChartTests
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

    private static int ColourIndex(WorkspaceControl control)
    {
        IReadOnlyList<IndicatorProperty> properties = control.Editor.Properties;
        for (int i = 0; i < properties.Count; i++)
        {
            if (properties[i].Kind == IndicatorPropertyKind.Colour)
            {
                return i;
            }
        }

        return -1;
    }

    private static HashSet<string> ChartColours(RenderTargetBitmap target, Visual chart, Visual root)
    {
        var colours = new HashSet<string>(StringComparer.Ordinal);
        using var stream = new MemoryStream();
        target.Save(stream, new PngBitmapEncoderOptions());
        stream.Position = 0;

        using var bitmap = SKBitmap.Decode(stream);
        Point? origin = chart.TranslatePoint(new Point(0, 0), root);
        Assert.NotNull(origin);

        int left = Math.Max(0, (int)origin!.Value.X);
        int top = Math.Max(0, (int)origin.Value.Y);
        int right = Math.Min(bitmap.Width, (int)(origin.Value.X + chart.Bounds.Width));
        int bottom = Math.Min(bitmap.Height, (int)(origin.Value.Y + chart.Bounds.Height));
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                SKColor pixel = bitmap.GetPixel(x, y);
                colours.Add($"#{pixel.Red:X2}{pixel.Green:X2}{pixel.Blue:X2}");
            }
        }

        return colours;
    }

    [Fact]
    public void The_chart_measures_a_size_in_the_workspaces_shape()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out _);

            var window = new Window { Width = 640, Height = 480, Content = control };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            // The chart asks for room, and the workspace gives it the room
            // the controls leave.
            Assert.True(control.Chart.DesiredSize.Height > 0,
                $"the chart asks for no height: {control.Chart.DesiredSize}");
            Assert.True(control.Chart.Bounds.Height > 0,
                $"the chart is laid out at no height: {control.Chart.Bounds}");
            Assert.True(control.Chart.Bounds.Height > control.Chart.DesiredSize.Height,
                $"the chart is laid out no taller than it asks for: {control.Chart.Bounds} of {control.Chart.DesiredSize}");
        });
    }

    [Fact]
    public void The_chart_host_binding_follows_the_sessions_indicator_set()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var session = new AnalysisSession(Symbol.GBPUSD);
            session.LoadBars(MinuteBars(120));

            var host = new ChartHostBinding();
            host.Bind(session, 480);

            session.AddIndicator(IndicatorPicker.Create("Sma"));

            // The host's binding is the session's current state: the
            // indicator that joined is in it.
            Assert.NotNull(host.Binding);
            Assert.Single(host.Binding!.Overlays);
            Assert.Single(host.Binding.Panes);
        });
    }

    [Fact]
    public void The_charts_binding_holds_the_sessions_overlays_and_panes()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out _);

            control.Editor.Add(IndicatorPicker.Create("Sma"));
            control.Editor.Add(IndicatorPicker.Create("MovingAverage"));

            Assert.Equal(2, control.Chart.Binding?.Overlays.Count);
            Assert.Equal(2, control.Chart.Binding?.Panes.Count);

            // The re-colour reaches the binding the chart draws.
            int colour = ColourIndex(control);
            control.Editor.WriteProperty(colour, "#FF00FE");

            Assert.Contains(control.Chart.Binding!.Overlays, overlay => overlay.Colour == "#FF00FE");

            // A removed indicator leaves no series behind.
            control.Editor.RemoveSelected();

            Assert.Equal(1, control.Chart.Binding?.Overlays.Count);
            Assert.Equal(1, control.Chart.Binding?.Panes.Count);
        });
    }

    [Fact]
    public void The_charts_pixels_carry_the_session_and_the_edited_colour()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceControl control = Workspace(out _);
            control.Editor.Add(IndicatorPicker.Create("MovingAverage"));

            var window = new Window { Width = 640, Height = 480, Content = control };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            int colour = ColourIndex(control);
            control.Editor.WriteProperty(colour, "#FF00FE");
            Dispatcher.UIThread.RunJobs();

            using var target = new RenderTargetBitmap(new PixelSize(640, 480), new Vector(96, 96));
            target.Render(window);

            HashSet<string> colours = ChartColours(target, control.Chart, window);

            // The rising candle's outline is the render layer's own colour,
            // and the overlay's colour is the one the workspace wrote.
            Assert.True(colours.Contains(DirectionColours.Up.Line),
                $"the candle's outline is not among the chart's pixels: {string.Join(" ", colours.OrderBy(c => c))}");
            Assert.True(colours.Contains("#FF00FE"),
                $"the edited colour is not among the chart's pixels: {string.Join(" ", colours.OrderBy(c => c))}");
        });
    }
}
