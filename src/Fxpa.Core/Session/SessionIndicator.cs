using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Indicators;

namespace Fxpa.Core.Session;

/// <summary>
/// One result set of an indicator on a session: the values it produced,
/// the identity the overlay is drawn under and the colour it is drawn in.
/// </summary>
public sealed class IndicatorOutput
{
    private double[] _values = [];

    public IndicatorOutput(string name, string identity, double[] values, string colour)
    {
        Name = name;
        Identity = identity;
        Values = values;
        Colour = colour;
    }

    public string Name { get; }

    /// <summary>The identity the overlay is drawn under.</summary>
    public string Identity { get; }

    public double[] Values
    {
        get => _values;
        set
        {
            _values = value;
            Widest = ReadoutText.Widest(value);
        }
    }

    /// <summary>The widest any of the values is written, as a title writes it.</summary>
    public string Widest { get; private set; } = ReadoutText.Missing;

    public string Colour { get; set; }
}

/// <summary>
/// One indicator on a session: the indicator that computes, the result
/// sets it produced, the colour each result set is drawn in and the
/// properties the property surface edits.
/// </summary>
public sealed class SessionIndicator
{
    private readonly AnalysisSession _session;
    private readonly List<IndicatorOutput> _outputs = new();
    private readonly List<IndicatorProperty> _properties = new();

    private readonly int _place;

    /// <summary>
    /// An indicator on a session. Its place is the lowest one no other
    /// indicator of its name on the session holds, so a second one of
    /// a kind takes first colours of its own and not the first one's.
    /// </summary>
    public SessionIndicator(AnalysisSession session, Indicator indicator, int place = 0)
    {
        _session = session;
        _place = place;
        Indicator = indicator;
        Name = indicator.Name;

        RefreshOutputs();
        BuildProperties();
    }

    public Indicator Indicator { get; }

    public string Name { get; }

    /// <summary>Which of the session's indicators of this name it was added as, from nought.</summary>
    public int Place => _place;

    /// <summary>
    /// The indicator as its pane and its row name it: the short name
    /// traders know it by, then its settings as they now stand - "RSI (14)".
    /// </summary>
    public string Title
    {
        get
        {
            List<string> settings = Settings();
            string shortName = IndicatorPicker.ShortNameOf(Indicator);
            return settings.Count == 0 ? shortName : shortName + " (" + string.Join(", ", settings) + ")";
        }
    }

    /// <summary>
    /// The title where a pane has no room for the settings: the short
    /// name, with a mark that says settings are held back - "RSI (…)".
    /// None for an indicator that has no settings to hold back.
    /// </summary>
    public string? BriefTitle
        => Settings().Count == 0 ? null : IndicatorPicker.ShortNameOf(Indicator) + " " + PaneTitles.SettingsHeldBack;

    private List<string> Settings()
    {
        var settings = new List<string>();
        foreach (IndicatorProperty property in _properties)
        {
            if (property.Kind is IndicatorPropertyKind.Number or IndicatorPropertyKind.MovingAverageType)
            {
                settings.Add(System.Convert.ToString(property.Value, System.Globalization.CultureInfo.InvariantCulture)
                    ?? string.Empty);
            }
        }

        return settings;
    }

    public IReadOnlyList<IndicatorOutput> Outputs => _outputs;

    public IReadOnlyList<IndicatorProperty> Properties => _properties;

    /// <summary>
    /// Recomputes the indicator and republishes its values. The colours
    /// are the trader's own and do not move.
    /// </summary>
    public void Recompute()
    {
        Indicator.Calculate();
        RefreshOutputs();
    }

    /// <summary>
    /// Applies one property edit. A period or a moving-average type
    /// changes the indicator's values; a colour changes the colour alone.
    /// </summary>
    public void Apply(IndicatorProperty property, object? value)
    {
        property.Write(value);

        if (property.Kind != IndicatorPropertyKind.Colour)
        {
            Recompute();
        }
    }

    private void RefreshOutputs()
    {
        IndicatorResults? results = Indicator.Results;
        if (results is null)
        {
            return;
        }

        IndicatorResultSet[] sets = results.ResultSets;
        for (int i = 0; i < sets.Length; i++)
        {
            double[] values = Pad(sets[i].Values, _session.Bars.Count);
            if (i < _outputs.Count)
            {
                _outputs[i].Values = values;
                continue;
            }

            string identity = Name + "/" + sets[i].Name;
            _outputs.Add(new IndicatorOutput(sets[i].Name, identity, values, OverlayColours.For(Name, (_place * sets.Length) + i)));
        }
    }

    private void BuildProperties()
    {
        _properties.Clear();

        if (Indicator is CatalogueIndicator entry)
        {
            _properties.AddRange(IndicatorProperties.ForEntry(entry));
        }
        else
        {
            _properties.AddRange(IndicatorProperties.ForEnhanced(Indicator));
        }

        foreach (IndicatorOutput output in _outputs)
        {
            IndicatorOutput captured = output;
            _properties.Add(new IndicatorProperty(
                captured.Name,
                IndicatorPropertyKind.Colour,
                () => captured.Colour,
                written => captured.Colour = written as string ?? captured.Colour));
        }
    }

    /// <summary>
    /// The result set's values on the session's own bars: the warm-up
    /// region is missing, and so is anything the computation did not
    /// reach.
    /// </summary>
    private static double[] Pad(double[] values, int count)
    {
        if (values.Length == count)
        {
            return values;
        }

        var padded = new double[count];
        for (int i = 0; i < count; i++)
        {
            padded[i] = double.NaN;
        }

        for (int i = 0; i < values.Length && i < count; i++)
        {
            padded[i] = values[i];
        }

        return padded;
    }
}
