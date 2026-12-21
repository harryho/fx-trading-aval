using System;
using System.Linq;
using Fxpa.Core.Indicators;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The indicator picker: it offers every indicator the rewrite can
/// compute - the catalogue's ninety-six live registrations and the five
/// enhanced indicators the source compiled but never registered - and it
/// never offers one that computes nothing.
/// </summary>
public class IndicatorPickerTests
{
    [Fact]
    public void The_picker_offers_one_hundred_and_one_indicators()
    {
        Assert.Equal(101, IndicatorPicker.Names.Count);
        Assert.Equal(101, IndicatorPicker.Names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_picker_offers_the_catalogue_and_the_five_enhanced_indicators()
    {
        foreach (CatalogEntry entry in IndicatorCatalog.Entries)
        {
            Assert.Contains(entry.Function, IndicatorPicker.Names);
        }

        foreach (string name in EnhancedIndicators.Names)
        {
            Assert.Contains(name, IndicatorPicker.Names);
        }

        Assert.Equal(96, IndicatorCatalog.Entries.Count);
        Assert.Equal(5, EnhancedIndicators.Names.Length);
    }

    [Fact]
    public void The_picker_never_offers_an_indicator_that_computes_nothing()
    {
        // The source's ninety-seventh name is a null-returning stub that
        // computes nothing; it is not ported, and the picker never offers
        // it.
        Assert.DoesNotContain("FxpaRsi", IndicatorPicker.Names);

        foreach (string name in IndicatorPicker.Names)
        {
            Indicator indicator = IndicatorPicker.Create(name);
            Assert.NotNull(indicator);
            Assert.NotEmpty(indicator.Name);
        }
    }
}
