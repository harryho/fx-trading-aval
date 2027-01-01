using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// A view that ends at the newest bar shows the newest bar whole: its
/// high and its low are inside the prices the plot is fitted to. The
/// bar is read from the series itself, not counted back out of the
/// view's own arithmetic.
/// </summary>
public class NewestBarFitTests
{
    private const float Tolerance = 0.00002f;

    private static readonly float[] Zooms = { 0.5f, 0.5f, 2f, 2f, 2f, 0.5f };

    /// <summary>
    /// How many views ended at the newest bar over the chart widths from
    /// 640 to 1,920 and the zooms above, and which of them left the
    /// newest bar outside the plot's prices.
    /// </summary>
    private static (int Ended, List<string> Cut) Sweep(IReadOnlyList<Bar> bars, Interval period, bool chartShift)
    {
        int ended = 0;
        var cut = new List<string>();
        for (int width = 640; width <= 1920; width += 4)
        {
            var session = new AnalysisSession(Symbol.GBPUSD);
            session.LoadBars(bars);
            session.SetPeriod(period);
            session.SetChartShift(chartShift);
            var host = new ChartHostBinding();
            host.Bind(session, 540);
            DrawingFixture.Paint(session, out _, width, 540).Dispose();
            Assert.True(session.ApplyFit(host.Binding!));

            for (int step = 0; step <= Zooms.Length; step++)
            {
                if (step > 0)
                {
                    RectF corner = session.View.DrawingSpaceWindow();
                    session.ZoomView(new Pt(corner.X, corner.Top), Zooms[step - 1]);
                }

                if (!session.View.EndsAtTheLimit)
                {
                    continue;
                }

                ended++;
                RectF window = session.View.DrawingSpaceWindow();
                Bar newest = session.Bars[session.Bars.Count - 1];
                if (newest.High > window.Top + Tolerance || newest.Low < window.Y - Tolerance)
                {
                    cut.Add($"{period} at {width} wide after {step} zooms: the plot shows {window.Y} to {window.Top}, "
                            + $"the newest bar runs {newest.Low} to {newest.High}");
                }
            }
        }

        return (ended, cut);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_view_that_ends_at_the_newest_bar_keeps_that_bar_inside_its_prices(bool chartShift)
    {
        AppConst.InitAppSettings();

        // The daily series' newest bar carries the high of the bars
        // beside it, so a fit that leaves it out cuts it. With the chart
        // shift off the plot's right edge is the newest bar's, which is
        // where the count can round one bar short.
        (int ended, List<string> cut) = Sweep(DrawingFixture.BundledBars(), Interval.DAY1, chartShift);

        Assert.True(ended > 2000, $"only {ended} views ended at the newest bar");
        Assert.True(cut.Count == 0, $"{cut.Count} of {ended} views cut the newest bar; the first: {(cut.Count > 0 ? cut[0] : "")}");
    }

    [Fact]
    public void The_newest_daily_candle_is_whole_after_the_trader_zooms_out_twice()
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl();
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);

            // A window whose chart is 800 columns wide: one of the widths
            // the rounding fell wrong at.
            var window = new Window { Width = 1055, Height = 640, Content = workspace };
            window.Show();
            try
            {
                void Settle()
                {
                    Dispatcher.UIThread.RunJobs();
                    window.CaptureRenderedFrame()?.Dispose();
                }

                void Click(Control control)
                {
                    Point at = control.TranslatePoint(
                        new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
                    window.MouseMove(at);
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseUp(at, MouseButton.Left);
                    Settle();
                }

                Settle();
                Assert.Equal(800d, workspace.Chart.Bounds.Width);

                Click(workspace.PeriodChooser);
                Assert.True(workspace.PeriodChooser.IsDropDownOpen, "the period drop-down did not open");
                Control? daily = workspace.PeriodChooser.ContainerFromIndex(
                    new List<Interval>(WorkspaceEditor.Periods).IndexOf(Interval.DAY1));
                Assert.NotNull(daily);
                Click(daily!);
                Assert.Equal(Interval.DAY1, session.Period);

                Click(workspace.ZoomOutButton);
                Click(workspace.ZoomOutButton);

                Assert.True(session.View.EndsAtTheLimit, "the view does not end at the newest bar");
                RectF shown = session.View.DrawingSpaceWindow();
                Bar newest = session.Bars[session.Bars.Count - 1];
                Assert.True(
                    newest.High <= shown.Top + Tolerance && newest.Low >= shown.Y - Tolerance,
                    $"the plot shows {shown.Y} to {shown.Top} and the newest candle runs {newest.Low} to {newest.High}");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
