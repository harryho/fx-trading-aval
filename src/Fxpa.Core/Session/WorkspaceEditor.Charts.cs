using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Settings;

namespace Fxpa.Core.Session;

/// <summary>
/// The charts remembered from one run to the next. A chart a settings
/// file left is opened in its tab and its content held until it is first
/// shown, when its bars are there to compute on; one never shown is
/// remembered as it was read. A chart in no tab is remembered too where
/// the trader put something on it, and is held until its symbol is
/// shown again: a symbol changed in the box loses no work.
/// </summary>
public sealed partial class WorkspaceEditor
{
    private readonly Dictionary<Symbol, ChartSettings> _held = new();
    private readonly Dictionary<Symbol, (string File, Interval Period)> _filesAway = new();

    /// <summary>
    /// Opens the charts a settings file left in their tabs, and shows the
    /// one that was shown; none where the file has no charts. The charts
    /// it keeps in no tab are held for when their symbols are shown.
    /// </summary>
    public AnalysisSession? Reopen(WorkspaceSettings settings)
    {
        _held.Clear();
        _filesAway.Clear();
        foreach (ChartSettings chart in settings.KeptCharts)
        {
            _held[chart.Symbol] = chart;
        }

        if (settings.Charts.Count == 0)
        {
            return null;
        }

        _tabs.Clear();
        foreach (ChartSettings chart in settings.Charts)
        {
            if (!_tabs.Contains(chart.Symbol))
            {
                _tabs.Add(chart.Symbol);
                _held[chart.Symbol] = chart;
            }
        }

        return Show(_tabs[Math.Clamp(settings.ActiveChart, 0, _tabs.Count - 1)]);
    }

    /// <summary>What a chart is held to take when it is first shown; none once it has taken it.</summary>
    public ChartSettings? Held(Symbol symbol) => _held.GetValueOrDefault(symbol);

    /// <summary>
    /// Remembers the file a chart's bars were to be read from when it
    /// could not be read: the chart charts the symbol's history, and the
    /// file is tried again at the next start, until another is opened
    /// for the symbol or its tab is closed.
    /// </summary>
    public void KeepFileAway(Symbol symbol, string file, Interval period) => _filesAway[symbol] = (file, period);

    /// <summary>The file a chart's bars could not be read from, kept for the next start; none where there is none.</summary>
    public string? FileAway(Symbol symbol) => _filesAway.TryGetValue(symbol, out (string File, Interval Period) away) ? away.File : null;

    /// <summary>The file a tab's chart is fed from, or is to be fed from when it is first shown; none for the bundled history.</summary>
    public string? TabFile(int index)
        => _held.TryGetValue(_tabs[index], out ChartSettings? held) ? held.File : _catalogue.For(_tabs[index]).FeedFile;

    /// <summary>
    /// Lets the file a chart was fed from, or was held to be, go: the
    /// chart is owed its history the next time it is shown.
    /// </summary>
    private void LetTheFileGo(Symbol symbol)
    {
        _catalogue.For(symbol).ForgetFile();
        _filesAway.Remove(symbol);
        if (_held.TryGetValue(symbol, out ChartSettings? held) && held.File is not null)
        {
            _held[symbol] = held with { File = null, FilePeriod = Interval.MIN1 };
        }
    }

    /// <summary>
    /// Puts a held chart's content on its session, once its bars are
    /// loaded: its period, its indicators with their settings, colours
    /// and pane heights, and its drawings. The answer says, in the
    /// trader's words, what could not be put back and was left out.
    /// </summary>
    public IReadOnlyList<string> Unpack(AnalysisSession session)
    {
        if (!_held.Remove(session.Symbol, out ChartSettings? chart))
        {
            return Array.Empty<string>();
        }

        var notes = new List<string>();
        if (session.Period != chart.Period)
        {
            if (session.Shows(chart.Period))
            {
                session.SetPeriod(chart.Period);
            }
            else
            {
                notes.Add($"{chart.Symbol}'s chart was at {Intervals.Label(chart.Period)}, shorter than its bars', so it shows {Intervals.Label(session.Period)}.");
            }
        }

        foreach (IndicatorSettings indicator in chart.Indicators)
        {
            Unpack(session, indicator, notes);
        }

        foreach (DrawingSettings drawing in chart.Drawings)
        {
            if (session.Drawings.Restore(drawing.Kind, drawing.Colour, drawing.Text, drawing.Points) is null)
            {
                notes.Add($"A {DrawingKinds.Name(drawing.Kind).ToLowerInvariant()} on {chart.Symbol}'s chart could not be put back, so it was left out.");
            }
        }

        if (ReferenceEquals(session, _session))
        {
            _selected = -1;
            RaiseChanged();
        }

        return notes;
    }

    private static void Unpack(AnalysisSession session, IndicatorSettings saved, List<string> notes)
    {
        Indicator indicator = IndicatorPicker.Create(saved.Name);
        string named = IndicatorPicker.ShortNameFor(saved.Name) + " on " + session.Symbol + "'s chart";
        IReadOnlyList<IndicatorProperty> settings = IndicatorPicker.SettingsOf(indicator);
        foreach (KeyValuePair<string, IndicatorSetting> setting in saved.Settings)
        {
            if (!Write(settings, setting.Key, setting.Value))
            {
                notes.Add($"{named} has no setting \"{setting.Key}\" that takes the value saved, so it keeps its first one.");
            }
        }

        SessionIndicator added;
        try
        {
            added = session.AddIndicator(indicator);
        }
        catch (Exception failure)
        {
            notes.Add($"{named} could not be computed with its saved settings ({failure.Message}), so it was left out.");
            return;
        }

        foreach (KeyValuePair<string, string> colour in saved.Colours)
        {
            IndicatorProperty? line = Find(added.Properties, colour.Key, IndicatorPropertyKind.Colour);
            if (line is null)
            {
                notes.Add($"{named} has no line \"{colour.Key}\", so its colour was left out.");
                continue;
            }

            line.Write(colour.Value);
        }

        if (saved.PaneShare is { } share)
        {
            session.SetPaneShare(added, share);
        }
    }

    private static bool Write(IReadOnlyList<IndicatorProperty> settings, string label, IndicatorSetting value)
    {
        if (value.Number is { } number && Find(settings, label, IndicatorPropertyKind.Number) is { } box)
        {
            try
            {
                box.Write(number);
                return true;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        if (value.Choice is { } choice && Find(settings, label, IndicatorPropertyKind.MovingAverageType) is { } list)
        {
            foreach (object offered in list.Choices)
            {
                if (offered.ToString() == choice)
                {
                    list.Write(offered);
                    return true;
                }
            }
        }

        return false;
    }

    private static IndicatorProperty? Find(IReadOnlyList<IndicatorProperty> properties, string label, IndicatorPropertyKind kind)
    {
        foreach (IndicatorProperty property in properties)
        {
            if (property.Kind == kind && property.Label == label)
            {
                return property;
            }
        }

        return null;
    }

    private ChartSettings[] RememberedCharts()
    {
        var charts = new ChartSettings[_tabs.Count];
        for (int i = 0; i < _tabs.Count; i++)
        {
            charts[i] = RememberedChart(_tabs[i]);
        }

        return charts;
    }

    /// <summary>The charts in no tab that hold the trader's work, in the catalogue's order.</summary>
    private ChartSettings[] KeptCharts()
    {
        var kept = new List<ChartSettings>();
        foreach (AnalysisSession session in _catalogue.Sessions)
        {
            if (!_tabs.Contains(session.Symbol) && RememberedChart(session.Symbol) is { HoldsWork: true } chart)
            {
                kept.Add(chart);
            }
        }

        foreach (ChartSettings held in _held.Values)
        {
            if (!_tabs.Contains(held.Symbol) && !kept.Exists(chart => chart.Symbol == held.Symbol) && held.HoldsWork)
            {
                kept.Add(held);
            }
        }

        return kept.ToArray();
    }

    private ChartSettings RememberedChart(Symbol symbol)
    {
        if (_held.TryGetValue(symbol, out ChartSettings? held))
        {
            return held;
        }

        ChartSettings chart = Remembered(_catalogue.For(symbol));
        return chart.File is null && _filesAway.TryGetValue(symbol, out (string File, Interval Period) away)
            ? chart with { File = away.File, FilePeriod = away.Period }
            : chart;
    }

    private static ChartSettings Remembered(AnalysisSession session)
    {
        var indicators = new List<IndicatorSettings>(session.Indicators.Count);
        foreach (SessionIndicator indicator in session.Indicators)
        {
            var settings = new List<KeyValuePair<string, IndicatorSetting>>();
            var colours = new List<KeyValuePair<string, string>>();
            foreach (IndicatorProperty property in indicator.Properties)
            {
                switch (property.Kind)
                {
                    case IndicatorPropertyKind.Number:
                        settings.Add(new(property.Label, IndicatorSetting.Of(Convert.ToDouble(property.Value, CultureInfo.InvariantCulture))));
                        break;
                    case IndicatorPropertyKind.MovingAverageType:
                        settings.Add(new(property.Label, IndicatorSetting.Named(property.Value?.ToString() ?? string.Empty)));
                        break;
                    case IndicatorPropertyKind.Colour:
                        colours.Add(new(property.Label, property.Value as string ?? string.Empty));
                        break;
                }
            }

            indicators.Add(new IndicatorSettings(IndicatorPicker.NameOf(indicator.Indicator))
            {
                Settings = settings,
                Colours = colours,
                PaneShare = session.PaneShareOf(indicator),
            });
        }

        var drawings = new List<DrawingSettings>(session.Drawings.Count);
        foreach (Drawing drawing in session.Drawings.Items)
        {
            drawings.Add(new DrawingSettings(drawing.Kind, drawing.Colour, drawing.Text, [.. drawing.Anchors]));
        }

        return new ChartSettings(session.Symbol, session.Period)
        {
            File = session.FeedFile,
            FilePeriod = session.FeedPeriod,
            Indicators = indicators,
            Drawings = drawings,
        };
    }
}
