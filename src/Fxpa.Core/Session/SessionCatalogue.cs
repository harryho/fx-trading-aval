using System;
using System.Collections.Generic;

namespace Fxpa.Core.Session;

/// <summary>
/// The sessions the workspace offers: one per data-bearing symbol. The symbol
/// is the key, so two requests for the same symbol hand back the same
/// session - the source's identity rule, which compares the symbol alone.
/// </summary>
public sealed class SessionCatalogue
{
    private readonly Dictionary<Symbol, AnalysisSession> _sessions = new();
    private readonly List<Symbol> _order = new();

    public SessionCatalogue(IEnumerable<Symbol> dataBearingSymbols)
    {
        foreach (Symbol symbol in dataBearingSymbols)
        {
            if (symbol == Symbol.UNKNOWN)
            {
                // The parse-failure sentinel is not a symbol a session is
                // made for.
                continue;
            }

            if (_sessions.ContainsKey(symbol))
            {
                continue;
            }

            _order.Add(symbol);
            _sessions.Add(symbol, new AnalysisSession(symbol));
        }
    }

    /// <summary>
    /// The catalogue the workspace opens with: every symbol of the instrument
    /// catalogue except the parse-failure sentinel.
    /// </summary>
    public static SessionCatalogue Default()
        => new SessionCatalogue(Enum.GetValues<Symbol>());

    /// <summary>The symbols a session is made for.</summary>
    public static IReadOnlyList<Symbol> DataBearingSymbols
    {
        get
        {
            var symbols = new List<Symbol>();
            foreach (Symbol symbol in Enum.GetValues<Symbol>())
            {
                if (symbol != Symbol.UNKNOWN)
                {
                    symbols.Add(symbol);
                }
            }

            return symbols;
        }
    }

    public IReadOnlyList<AnalysisSession> Sessions
    {
        get
        {
            var sessions = new List<AnalysisSession>(_order.Count);
            foreach (Symbol symbol in _order)
            {
                sessions.Add(_sessions[symbol]);
            }

            return sessions;
        }
    }

    /// <summary>
    /// The session for the symbol. The same symbol always hands back the
    /// same session.
    /// </summary>
    public AnalysisSession For(Symbol symbol)
    {
        if (symbol == Symbol.UNKNOWN)
        {
            throw new ArgumentException(
                "the parse-failure sentinel is not a symbol a session is made for",
                nameof(symbol));
        }

        if (!_sessions.TryGetValue(symbol, out AnalysisSession? session))
        {
            session = new AnalysisSession(symbol);
            _sessions.Add(symbol, session);
            _order.Add(symbol);
        }

        return session;
    }
}
