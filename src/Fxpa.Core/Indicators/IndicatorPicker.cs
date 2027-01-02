using System;
using System.Collections.Generic;
using System.Linq;

namespace Fxpa.Core.Indicators;

/// <summary>
/// The indicator picker: every indicator the rewrite can compute. The
/// source's picker holds ninety-seven names, of which the last is a
/// null-returning stub and the five enhanced indicators are compiled but
/// never registered, so its own picker cannot reach them; the rewrite
/// offers them all, and every offered name produces an indicator.
/// </summary>
public static class IndicatorPicker
{
    private static readonly string[] All = Build();

    /// <summary>The names the picker offers, in order.</summary>
    public static IReadOnlyList<string> Names => All;

    /// <summary>
    /// The indicator the name stands for. The picker never offers a name
    /// that produces nothing.
    /// </summary>
    public static Indicator Create(string name)
    {
        if (EnhancedIndicators.Names.Contains(name, StringComparer.Ordinal))
        {
            return EnhancedIndicators.Create(name);
        }

        return new CatalogueIndicator(IndicatorCatalog.Get(name));
    }

    /// <summary>Whether the picker offers an indicator of the name.</summary>
    public static bool Offers(string? name) => name is not null && Array.IndexOf(All, name) >= 0;

    /// <summary>The name the picker offers an indicator it made by.</summary>
    public static string NameOf(Indicator indicator) => indicator switch
    {
        CatalogueIndicator catalogue => catalogue.Entry.Function,
        ATR => "ATR",
        EMA => "EMA",
        MACD => "MACD",
        MFI => "MFI",
        STO => "STO",
        _ => indicator.Name,
    };

    /// <summary>
    /// The properties an indicator the picker made offers before it is
    /// computed: its settings, written straight into it.
    /// </summary>
    public static IReadOnlyList<IndicatorProperty> SettingsOf(Indicator indicator)
        => indicator is CatalogueIndicator entry ? IndicatorProperties.ForEntry(entry) : IndicatorProperties.ForEnhanced(indicator);

    /// <summary>The display name of an offered indicator.</summary>
    public static string DisplayNameFor(string name)
    {
        if (EnhancedIndicators.Names.Contains(name, StringComparer.Ordinal))
        {
            return EnhancedIndicators.Create(name).Name;
        }

        return IndicatorCatalog.Get(name).DisplayName;
    }

    /// <summary>
    /// The short name traders know an offered indicator by: the
    /// catalogue's function name in capitals, "RSI" for "Rsi". The general
    /// moving average is "MA", and the five enhanced indicators say they
    /// are the app's own.
    /// </summary>
    public static string ShortNameFor(string name)
    {
        if (EnhancedIndicators.Names.Contains(name, StringComparer.Ordinal))
        {
            return OwnMark + name;
        }

        return name == "MovingAverage" ? "MA" : name.ToUpperInvariant();
    }

    /// <summary>What an enhanced indicator's short name starts with.</summary>
    public const string OwnMark = "FXPA ";

    /// <summary>
    /// The short name without the app's own mark - "MACD" for the
    /// enhanced MACD - where the name is read beside its pane's title.
    /// </summary>
    public static string BareNameOf(Indicator indicator)
    {
        string name = ShortNameOf(indicator);
        return name.StartsWith(OwnMark, StringComparison.Ordinal) ? name.Substring(OwnMark.Length) : name;
    }

    /// <summary>The short name of an indicator the picker made.</summary>
    public static string ShortNameOf(Indicator indicator) => indicator switch
    {
        CatalogueIndicator catalogue => ShortNameFor(catalogue.Entry.Function),
        ATR => ShortNameFor("ATR"),
        EMA => ShortNameFor("EMA"),
        MACD => ShortNameFor("MACD"),
        MFI => ShortNameFor("MFI"),
        STO => ShortNameFor("STO"),
        _ => indicator.Name,
    };

    /// <summary>
    /// The row the picker shows for an offered name: the full name, then
    /// the short one - "Relative Strength Index (RSI)".
    /// </summary>
    public static string LabelFor(string name) => DisplayNameFor(name) + " (" + ShortNameFor(name) + ")";

    /// <summary>
    /// The offered names whose row holds every word of the query, in the
    /// rows' alphabetical order. Letter case does not count, and an empty
    /// query offers them all.
    /// </summary>
    public static IReadOnlyList<string> Search(string? query)
    {
        string[] words = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<string>();
        foreach (string name in All)
        {
            string label = LabelFor(name);
            if (words.All(word => label.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add(name);
            }
        }

        found.Sort((a, b) => string.Compare(LabelFor(a), LabelFor(b), StringComparison.OrdinalIgnoreCase));
        return found;
    }

    private static string[] Build()
    {
        var names = new List<string>();
        foreach (CatalogEntry entry in IndicatorCatalog.Entries.OrderBy(entry => entry.Function, StringComparer.Ordinal))
        {
            names.Add(entry.Function);
        }

        names.AddRange(EnhancedIndicators.Names);
        return names.ToArray();
    }
}
