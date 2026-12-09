using System.Linq;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using TicTacTec.TA.Library;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Population contract of the explicit indicator catalogue: exactly the
/// source app's live registrations, carrying the identity, display name,
/// default parameters and price-source bindings the source registered —
/// and none of the registrations the source itself left inactive.
/// </summary>
public class IndicatorCatalogTests
{
    [Fact]
    public void Catalogue_registers_exactly_96_live_entries()
    {
        Assert.Equal(96, IndicatorCatalog.Entries.Count);
        Assert.Equal(96, IndicatorCatalog.Entries.Select(e => e.Function).Distinct().Count());

        Assert.All(IndicatorCatalog.Entries, e =>
        {
            Assert.False(string.IsNullOrEmpty(e.Function));
            Assert.False(string.IsNullOrEmpty(e.DisplayName));
            Assert.NotNull(e.Compute);
            Assert.NotNull(e.Parameters);
        });

        Assert.True(IndicatorCatalog.IsRegistered("Acos"));
        Assert.True(IndicatorCatalog.IsRegistered("Wma"));
    }

    [Fact]
    public void Entries_carry_the_source_default_parameters_and_bindings()
    {
        Assert.Equal("Vector Trigonometric ACos", IndicatorCatalog.Get("Acos").DisplayName);
        Assert.Equal(Bar.DataValueSourceEnum.Close, IndicatorCatalog.Get("Acos").RealInputArraySource);
        Assert.Empty(IndicatorCatalog.Get("Acos").Parameters);

        Assert.Equal("Simple Moving Average", IndicatorCatalog.Get("Sma").DisplayName);
        Assert.Equal(new object[] { 14 }, IndicatorCatalog.Get("Sma").Parameters);

        Assert.Equal("Moving Average Convergence/Divergence", IndicatorCatalog.Get("Macd").DisplayName);
        Assert.Equal(new object[] { 10, 20, 12 }, IndicatorCatalog.Get("Macd").Parameters);

        Assert.Equal("Bollinger Bands", IndicatorCatalog.Get("Bbands").DisplayName);
        Assert.Equal(new object[] { 14, 10d, 10d, Core.MAType.Ema }, IndicatorCatalog.Get("Bbands").Parameters);

        Assert.Equal("Stochastic", IndicatorCatalog.Get("Stoch").DisplayName);
        Assert.Equal(new object[] { 10, 20, Core.MAType.Ema, 22, Core.MAType.Ema }, IndicatorCatalog.Get("Stoch").Parameters);

        Assert.Equal(Bar.DataValueSourceEnum.Open, IndicatorCatalog.Get("Add").RealInputArraySource);
        Assert.Equal(Bar.DataValueSourceEnum.Close, IndicatorCatalog.Get("Add").Real1InputArraySource);

        Assert.Null(IndicatorCatalog.Get("Adx").RealInputArraySource);
        Assert.Equal(new object[] { 14 }, IndicatorCatalog.Get("Adx").Parameters);
    }

    [Fact]
    public void Inactive_source_registrations_are_not_ported()
    {
        Assert.False(IndicatorCatalog.IsRegistered("FxpaRsi"));
        Assert.DoesNotContain(IndicatorCatalog.Entries, e => e.DisplayName == "FXPA Relative Strength Index");
        Assert.False(IndicatorCatalog.IsRegistered("MovingAverageVariablePeriod"));
    }
}
