using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

public class TimeLabelTests
{
    [Theory]
    [InlineData(600f, 100f, true)]
    [InlineData(700f, 100f, true)]
    [InlineData(700.5f, 100f, false)]
    [InlineData(790f, 100f, false)]
    [InlineData(800f, 0f, true)]
    public void A_time_label_fits_when_it_ends_at_or_before_the_plots_right_edge(float tick, float width, bool fits)
    {
        var plot = new PixelRect(58, 5, 742, 400);
        Assert.Equal(800f, plot.Right);
        Assert.Equal(fits, AxisLayout.TimeLabelFits(tick, width, plot));
    }

    [Fact]
    public void The_axis_text_is_eleven_pixels_on_every_scheme()
    {
        foreach (AppearanceScheme scheme in Enum.GetValues<AppearanceScheme>())
        {
            Assert.Equal(11, AppearanceSchemes.AppearanceFor(scheme).AxisLabelFontSize);
        }
    }

    [Fact]
    public void A_time_whose_label_would_run_past_the_plot_is_left_out_and_its_tick_stays()
    {
        int cut = 0;
        int whole = 0;
        AnalysisSession session = DrawingFixture.FittedSession();

        // The fitted view carried right twenty pixels at a time: each of
        // its times comes to the plot's right edge in turn.
        for (int step = 0; step < 40; step++)
        {
            session.DragView(new Pt(20f, 0f), free: true);
            using SKBitmap painted = DrawingFixture.Paint(session, out ChartSurface surface);
            PaneSurface pane = surface.Panes[0];
            using var font = new SKFont(SKTypeface.Default, session.View.Appearance.AxisLabelFontSize);

            foreach (XAxisTick tick in pane.XTicks)
            {
                if (tick.Label.Length == 0 || tick.PixelX < pane.PlotArea.X || tick.PixelX > pane.PlotArea.Right - 4f)
                {
                    continue;
                }

                float end = tick.PixelX + font.MeasureText(tick.Label);
                int ink = Inked(painted, tick.PixelX + 2f, end, tick.TickBottomY + 1f);
                if (end <= pane.PlotArea.Right)
                {
                    whole++;
                    Assert.True(ink > 20, $"step {step}: the time at column {tick.PixelX} fits and is not written");
                }
                else
                {
                    cut++;
                    Assert.True(ink == 0, $"step {step}: the time at column {tick.PixelX} would end at {end}, past {pane.PlotArea.Right}, and {ink} pixels of it are written");

                    // The tick still says where that time is.
                    Assert.NotEqual(
                        painted.GetPixel((int)tick.PixelX, (int)pane.PlotArea.Bottom + 2),
                        painted.GetPixel((int)tick.PixelX + 3, (int)pane.PlotArea.Bottom + 2));
                }
            }
        }

        Assert.True(cut >= 5, $"only {cut} of the steps put a time at the plot's right edge");
        Assert.True(whole >= 100, $"only {whole} times were written whole");
    }

    /// <summary>How many pixels under the axis, between two columns, are not the background's.</summary>
    private static int Inked(SKBitmap painted, float left, float right, float top)
    {
        SKColor background = painted.GetPixel(painted.Width - 1, painted.Height - 1);
        int count = 0;
        for (int y = (int)top; y < painted.Height; y++)
        {
            for (int x = (int)left; x < (int)right && x < painted.Width; x++)
            {
                if (painted.GetPixel(x, y) != background)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
