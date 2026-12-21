using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// A session's identity is its symbol: two sessions for the same symbol are
/// the same session, whatever their period or their identity token. The
/// catalogue offers one session per data-bearing symbol; the parse-failure
/// sentinel is not one of them.
/// </summary>
public class SessionIdentityTests
{
    [Fact]
    public void Two_sessions_for_the_same_symbol_are_the_same_session()
    {
        SessionCatalogue catalogue = SessionCatalogue.Default();

        AnalysisSession first = catalogue.For(Symbol.EURUSD);
        AnalysisSession second = catalogue.For(Symbol.EURUSD);

        Assert.Same(first, second);
        Assert.Equal(Symbol.EURUSD, first.Symbol);
    }

    [Fact]
    public void There_is_one_session_per_data_bearing_symbol()
    {
        SessionCatalogue catalogue = SessionCatalogue.Default();

        IReadOnlyList<Symbol> symbols = SessionCatalogue.DataBearingSymbols;
        Assert.Equal(12, symbols.Count);
        Assert.DoesNotContain(Symbol.UNKNOWN, symbols);
        Assert.Equal(symbols.Count, catalogue.Sessions.Count);

        var seen = new HashSet<AnalysisSession>();
        foreach (Symbol symbol in symbols)
        {
            Assert.True(seen.Add(catalogue.For(symbol)),
                $"the catalogue handed out the same session twice for {symbol}");
        }
    }

    [Fact]
    public void The_sentinel_is_not_a_symbol_a_session_is_made_for()
    {
        SessionCatalogue catalogue = SessionCatalogue.Default();

        Assert.Throws<ArgumentException>(() => catalogue.For(Symbol.UNKNOWN));
        Assert.DoesNotContain(catalogue.Sessions, s => s.Symbol == Symbol.UNKNOWN);
    }
}
