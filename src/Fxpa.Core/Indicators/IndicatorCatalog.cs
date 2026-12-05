using System;
using System.Collections.Generic;
using Fxpa.Core.Data;

namespace Fxpa.Core.Indicators
{
    // The alias lives inside the namespace: the enclosing namespace also
    // declares a member with this name, which wins a top-level lookup.
    using Core = TicTacTec.TA.Library.Core;

    /// <summary>
    /// Binds a catalogue entry to its direct TA-Lib call.
    /// </summary>
    public delegate Core.RetCode CatalogCompute(int startIdx, int endIdx, double[][] inputs,
        object[] parameters, out int outBegIdx, out int outNBElement, double[][] outputs);

    /// <summary>
    /// One catalogue entry: the TA-Lib function identity, display name,
    /// tradeability flags, price-source bindings for the real input arrays
    /// and default parameter values, exactly as the source registers them,
    /// plus the direct call the entry computes through. Nothing here resolves
    /// through a method table or an assembly scan.
    /// </summary>
    public sealed class CatalogEntry
    {
        public CatalogEntry(string function, string displayName, bool? isTradeable, bool? isScaledToQuotes,
            Bar.DataValueSourceEnum? realInputArraySource, Bar.DataValueSourceEnum? real1InputArraySource,
            object[] parameters, CatalogCompute compute)
        {
            Function = function;
            DisplayName = displayName;
            Tradeable = isTradeable;
            ScaledToQuotes = isScaledToQuotes;
            RealInputArraySource = realInputArraySource;
            Real1InputArraySource = real1InputArraySource;
            Parameters = parameters;
            Compute = compute;
        }

        public string Function { get; }

        public string DisplayName { get; }

        public bool? Tradeable { get; }

        public bool? ScaledToQuotes { get; }

        public Bar.DataValueSourceEnum? RealInputArraySource { get; }

        public Bar.DataValueSourceEnum? Real1InputArraySource { get; }

        public object[] Parameters { get; }

        public CatalogCompute Compute { get; }
    }

    /// <summary>
    /// The single home of catalogue identity data and the only resolution
    /// path from a catalogue name to a computed indicator.
    /// </summary>
    public static class IndicatorCatalog
    {
        private static readonly Dictionary<string, CatalogEntry> EntriesByName = new(StringComparer.Ordinal);

        public static IReadOnlyCollection<CatalogEntry> Entries => EntriesByName.Values;

        public static bool IsRegistered(string function) => EntriesByName.ContainsKey(function);

        public static CatalogEntry Get(string function) => EntriesByName[function];

        /// <summary>
        /// Computes a catalogue entry over a whole supplied series, the same
        /// window the source always invoked with. Input arrays pass in the
        /// function's signature order; output arrays are filled in place.
        /// </summary>
        public static Core.RetCode Compute(string function, double[][] inputs, object[] parameters,
            out int outBegIdx, out int outNBElement, double[][] outputs)
        {
            CatalogEntry entry = EntriesByName[function];
            return entry.Compute(0, inputs[0].Length - 1, inputs, parameters,
                out outBegIdx, out outNBElement, outputs);
        }

        internal static void Add(CatalogEntry entry) => EntriesByName.Add(entry.Function, entry);
    }
}
