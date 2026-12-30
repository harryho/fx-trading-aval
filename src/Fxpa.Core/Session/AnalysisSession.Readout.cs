using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;

namespace Fxpa.Core.Session;

/// <summary>
/// What the panes say about themselves: the price pane its symbol, its
/// period and one bar's time, open, high, low and close; an indicator's
/// pane its name, its settings and its values on that bar. The bar is the
/// one the pointer stands over, and the newest while it stands over none.
/// </summary>
public sealed partial class AnalysisSession
{
    /// <summary>The bar the pointer stands over, or none.</summary>
    public int? PointedBar { get; private set; }

    /// <summary>
    /// The bar the titles read: the pointed one, or the newest. A session
    /// with no bars has none.
    /// </summary>
    public int? ReadoutBar => _bars.Count == 0 ? null : PointedBar ?? _bars.Count - 1;

    /// <summary>
    /// Takes the pointer's place on the chart, or none when it has left.
    /// Only its column counts: the panes share the bars' axis, so the
    /// pointer over an indicator's pane points at a bar as well. The
    /// answer is whether the pointed bar changed.
    /// </summary>
    public bool PointAt(Pt? pixel)
    {
        int? pointed = null;
        PixelRect plot = View.PlotArea;
        if (pixel is { } at && at.X >= plot.X && at.X < plot.Right && _bars.Count > 0)
        {
            float across = View.DrawingPointAt(new Pt(at.X, plot.Y)).X;
            int bar = (int)MathF.Floor(across / View.Pitch);
            if (bar >= 0 && bar < _bars.Count)
            {
                pointed = bar;
            }
        }

        if (pointed == PointedBar)
        {
            return false;
        }

        PointedBar = pointed;
        return true;
    }

    /// <summary>
    /// The panes' titles, the price pane's first. A bar count that has
    /// shrunk under the pointed bar reads the newest bar instead.
    /// </summary>
    public IReadOnlyList<PaneTitle> PaneTitles()
    {
        int? bar = ReadoutBar is { } read && read < _bars.Count ? read : _bars.Count > 0 ? _bars.Count - 1 : null;
        var titles = new List<PaneTitle> { PriceTitle(bar) };
        foreach (SessionPane pane in _panes)
        {
            var runs = new List<TitleRun>();
            foreach (SessionIndicator indicator in pane.Indicators)
            {
                runs.Add(new TitleRun(indicator.Title) { Brief = indicator.BriefTitle });
                bool named = indicator.Outputs.Count > 1;
                foreach (IndicatorOutput output in indicator.Outputs)
                {
                    string value = bar is { } at && at < output.Values.Length
                        ? ReadoutText.Value(output.Values[at])
                        : ReadoutText.Missing;
                    runs.Add(named
                        ? new TitleRun(ReadoutText.Words(output.Name) + " " + value, output.Colour) { Brief = value }
                        : new TitleRun(value, output.Colour));
                }
            }

            titles.Add(new PaneTitle(pane.Key, runs, Closable: true));
        }

        return titles;
    }

    private PaneTitle PriceTitle(int? bar)
    {
        var runs = new List<TitleRun> { new(Symbol + " · " + Intervals.Label(Period)) };
        if (bar is { } at)
        {
            Bar read = _bars[at];
            string format = AppConst.MessageFormatFor(Symbol);
            runs.Add(new TitleRun(AxisLayout.FormatShortDateTime(read.Time)));
            runs.Add(new TitleRun("O " + read.Open.ToString(format, CultureInfo.InvariantCulture)));
            runs.Add(new TitleRun("H " + read.High.ToString(format, CultureInfo.InvariantCulture)));
            runs.Add(new TitleRun("L " + read.Low.ToString(format, CultureInfo.InvariantCulture)));
            runs.Add(new TitleRun("C " + read.Close.ToString(format, CultureInfo.InvariantCulture)));
        }

        return new PaneTitle(null, runs);
    }
}
