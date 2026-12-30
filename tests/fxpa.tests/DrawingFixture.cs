using System;
using System.Collections.Generic;
using System.IO;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;

namespace fxpa.tests;

/// <summary>
/// The drawing contracts' shared ground: a session under a view whose
/// mapping can be worked by hand, and the chart host's own paint pass
/// without the host.
/// </summary>
internal static class DrawingFixture
{
    /// <summary>
    /// The hand-set view: a plot area 800 by 400 at (40, 10), prices 1.0
    /// to 1.4 over its height and one bar slot every 8 pixels - so a
    /// pixel is one thousandth of a price unit down and an eighth of a
    /// slot across, the chart's own lopsided scale.
    /// </summary>
    public static readonly PixelRect Plot = new(40f, 10f, 800f, 400f);

    public static List<Bar> MinuteBars(int count)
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

    /// <summary>The bundled history's last day starts at its 2,641st bar and holds 660.</summary>
    public const int BundledLastDayStart = 2640;

    public static List<Bar> BundledBars()
    {
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out List<Bar> bars);
        return bars;
    }

    public static AnalysisSession Session() => Session(MinuteBars(120));

    public static AnalysisSession Session(IReadOnlyList<Bar> bars)
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(bars);
        session.View.PlotArea = Plot;
        session.View.DisplayLimit = new RectF(0f, 1.0f, 800f, 0.4f);
        return session;
    }

    /// <summary>The pixel of a bar slot and a price under the hand-set view.</summary>
    public static Pt Pixel(float slot, float price)
        => new(Plot.X + slot * 8f, Plot.Y + (1.4f - price) * 1000f);

    /// <summary>Arms the tool and presses each pixel once.</summary>
    public static Drawing Build(AnalysisSession session, DrawingKind kind, params Pt[] pixels)
    {
        if (!session.Drawings.Arm(kind))
        {
            throw new InvalidOperationException("the tool did not arm");
        }

        foreach (Pt pixel in pixels)
        {
            session.Drawings.PointerPressed(pixel, 1);
            session.Drawings.PointerReleased();
        }

        return session.Drawings.Items[session.Drawings.Count - 1];
    }

    /// <summary>
    /// Arms the text tool, places its point and hands over the wording,
    /// as the host's text field does.
    /// </summary>
    public static Drawing Text(AnalysisSession session, Pt anchor, string wording)
    {
        if (!session.Drawings.Arm(DrawingKind.Text))
        {
            throw new InvalidOperationException("the tool did not arm");
        }

        session.Drawings.PointerPressed(anchor, 1);
        session.Drawings.PointerReleased();
        session.Drawings.CommitText(wording);
        return session.Drawings.Items[session.Drawings.Count - 1];
    }

    /// <summary>A click as the host delivers it: a press and its release on one pixel.</summary>
    public static PressOutcome Click(AnalysisSession session, Pt pixel, bool keepSelection = false)
    {
        PressOutcome outcome = session.Drawings.PointerPressed(pixel, 1, keepSelection);
        session.Drawings.PointerReleased();
        return outcome;
    }

    /// <summary>
    /// A double-click as the host delivers it: two presses on one pixel,
    /// the second counted two, then the double-click itself.
    /// </summary>
    public static void DoubleClick(AnalysisSession session, Pt pixel)
    {
        session.Drawings.PointerPressed(pixel, 1);
        session.Drawings.PointerReleased();
        session.Drawings.PointerPressed(pixel, 2);
        session.Drawings.PointerReleased();
        session.Drawings.DoubleClicked(pixel);
    }

    /// <summary>
    /// One paint pass as the chart host runs it: the session's bars and
    /// drawings through the painter, and the view synced from the
    /// geometry the painter built.
    /// </summary>
    public static SKBitmap Paint(AnalysisSession session, out ChartSurface surface, int width = 1024, int height = 640)
    {
        ChartViewState view = session.View;
        SessionBinding binding = session.Bind(height);
        var options = new RenderOptions
        {
            Width = width,
            Height = height,
            FirstBar = 0,
            BarCount = binding.Bars.Count,
            BarWidth = view.Appearance.ItemWidth,
            ItemMargin = view.Appearance.ItemMargin,
            FontSize = view.Appearance.AxisLabelFontSize,
            Palette = view.Appearance.Palette,
            Overlays = binding.Overlays,
            Panes = binding.Panes,
            ViewZoom = view.ViewZoom,
            ViewPan = view.ViewPan,
            ViewZoomY = view.ViewZoomY,
            ViewPanY = view.ViewPanY,
            Drawings = session.Drawings.Placements(),
            OrderMarks = session.OrderMarks(),
        };

        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        surface = HeadlessChartRenderer.Render(canvas, binding.Bars, options);
        session.SyncView(surface.Panes[0].PlotArea, surface.DrawingSpaceDisplayLimit);
        return bitmap;
    }

    /// <summary>
    /// A session on a hundred bars of the bundled history, painted once
    /// and fitted, as the workspace shows it when it opens.
    /// </summary>
    public static AnalysisSession FittedSession()
    {
        AppConst.InitAppSettings();
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(BundledBars().GetRange(1000, 100));
        session.Drawings.MeasureText = HeadlessChartRenderer.MeasureDrawingText;
        Paint(session, out _).Dispose();
        session.View.FitToScreen(horizontal: true, vertical: true);
        Paint(session, out _).Dispose();
        return session;
    }

    public static string Hex(SKColor colour) => $"#{colour.Red:X2}{colour.Green:X2}{colour.Blue:X2}";

    /// <summary>How many pixels of the rectangle carry exactly that colour.</summary>
    public static int Count(SKBitmap bitmap, string hex, float left, float top, float right, float bottom)
    {
        int count = 0;
        for (int y = Math.Max(0, (int)top); y < Math.Min(bitmap.Height, (int)Math.Ceiling(bottom)); y++)
        {
            for (int x = Math.Max(0, (int)left); x < Math.Min(bitmap.Width, (int)Math.Ceiling(right)); x++)
            {
                if (Hex(bitmap.GetPixel(x, y)) == hex)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
