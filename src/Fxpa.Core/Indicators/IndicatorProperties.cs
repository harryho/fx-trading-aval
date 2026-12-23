using System;
using System.Collections.Generic;

namespace Fxpa.Core.Indicators
{
    using System.Linq;

    // The alias lives inside the namespace: the enclosing namespace also
    // declares a member with this name, which wins a top-level lookup.
    using Core = TicTacTec.TA.Library.Core;

    /// <summary>
    /// The property lists the surface offers, bound without reflection. A
    /// catalogue entry's properties come from its parameter vector; an
    /// enhanced indicator's come from its own typed members.
    /// </summary>
    public static class IndicatorProperties
    {
        /// <summary>
        /// The catalogue entry's properties: its numeric parameters, the
        /// moving-average type where the vector carries one, and nothing
        /// else. A numeric parameter is labelled by its position among the
        /// entry's numeric parameters, because the rewrite carries no
        /// signature to name it by; an enum parameter is labelled by its
        /// type's name.
        /// </summary>
        public static IReadOnlyList<IndicatorProperty> ForEntry(CatalogueIndicator indicator)
        {
            var properties = new List<IndicatorProperty>();
            object[] parameters = indicator.Parameters;
            int number = 0;

            for (int i = 0; i < parameters.Length; i++)
            {
                int index = i;
                object? value = parameters[i];

                if (value is Core.MAType)
                {
                    properties.Add(new IndicatorProperty(
                        "MAType",
                        IndicatorPropertyKind.MovingAverageType,
                        () => parameters[index],
                        written => parameters[index] = written ?? parameters[index],
                        Enum.GetValues<Core.MAType>().Cast<object>().ToArray()));
                    continue;
                }

                if (value is int)
                {
                    number++;
                    properties.Add(new IndicatorProperty(
                        "Parameter " + number,
                        IndicatorPropertyKind.Number,
                        () => parameters[index],
                        written => parameters[index] = Convert.ToInt32(written)));
                    continue;
                }

                if (value is double)
                {
                    number++;
                    properties.Add(new IndicatorProperty(
                        "Parameter " + number,
                        IndicatorPropertyKind.Number,
                        () => parameters[index],
                        written => parameters[index] = Convert.ToDouble(written)));
                }
            }

            return properties;
        }

        /// <summary>
        /// The enhanced indicator's own typed properties. They are the
        /// indicator's own members and are named by them.
        /// </summary>
        public static IReadOnlyList<IndicatorProperty> ForEnhanced(Indicator indicator) => indicator switch
        {
            ATR atr => new[]
            {
                Number("TimePeriod", () => atr.TimePeriod, written => atr.TimePeriod = Convert.ToInt32(written)),
            },
            EMA ema => new[]
            {
                Number("TimePeriod", () => ema.TimePeriod, written => ema.TimePeriod = Convert.ToInt32(written)),
            },
            MACD macd => new[]
            {
                Number("FastPeriod", () => macd.FastPeriod, written => macd.FastPeriod = Convert.ToInt32(written)),
                Number("SlowPeriod", () => macd.SlowPeriod, written => macd.SlowPeriod = Convert.ToInt32(written)),
                Number("Signal", () => macd.Signal, written => macd.Signal = Convert.ToInt32(written)),
            },
            MFI mfi => new[]
            {
                Number("TimePeriod", () => mfi.TimePeriod, written => mfi.TimePeriod = Convert.ToInt32(written)),
            },
            STO sto => new[]
            {
                Number("FastKPeriod", () => sto.FastKPeriod, written => sto.FastKPeriod = Convert.ToInt32(written)),
                Number("SlowKPeriod", () => sto.SlowKPeriod, written => sto.SlowKPeriod = Convert.ToInt32(written)),
                Number("SlowDPeriod", () => sto.SlowDPeriod, written => sto.SlowDPeriod = Convert.ToInt32(written)),
            },
            _ => Array.Empty<IndicatorProperty>(),
        };

        private static IndicatorProperty Number(string label, Func<object?> read, Action<object?> write)
            => new IndicatorProperty(label, IndicatorPropertyKind.Number, read, write);
    }
}
