using System;
using System.Collections.Generic;
using System.IO;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;

namespace fxpa.tests;

/// <summary>
/// The drawing contracts' shared ground: a session under a view whose
/// mapping can be worked by hand.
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
    /// A double-click as the host delivers it: two presses on one pixel,
    /// the second counted two, then the double-click itself.
    /// </summary>
    public static void DoubleClick(AnalysisSession session, Pt pixel, bool keepSelection = false)
    {
        session.Drawings.PointerPressed(pixel, 1);
        session.Drawings.PointerReleased();
        session.Drawings.PointerPressed(pixel, 2);
        session.Drawings.PointerReleased();
        session.Drawings.DoubleClicked(pixel, keepSelection);
    }
}
