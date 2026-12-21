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

    /// <summary>The display name of an offered indicator.</summary>
    public static string DisplayNameFor(string name)
    {
        if (EnhancedIndicators.Names.Contains(name, StringComparer.Ordinal))
        {
            return EnhancedIndicators.Create(name).Name;
        }

        return IndicatorCatalog.Get(name).DisplayName;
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
