using System.Collections.Generic;
using Dv = Fxpa.Core.Data.Bar.DataValueSourceEnum;

namespace Fxpa.Core.Indicators
{
    /// <summary>
    /// What each catalogue function consumes and produces. The rewrite
    /// carries no signature and reflects nothing, so the table is plain
    /// data, transcribed from the managed library's own parameter names.
    /// </summary>
    public static class CatalogSignatures
    {
        private enum PriceShape
        {
            Close,
            OpenClose,
            HighLow,
            HighLowClose,
            HighLowCloseVolume,
            OpenHighLowClose,
            CloseVolume,
        }

        private static readonly Dictionary<string, PriceShape> Shapes = new(System.StringComparer.Ordinal)
        {
            ["Acos"] = PriceShape.Close,
            ["Ad"] = PriceShape.HighLowCloseVolume,
            ["Add"] = PriceShape.OpenClose,
            ["AdOsc"] = PriceShape.HighLowCloseVolume,
            ["Adx"] = PriceShape.HighLowClose,
            ["Adxr"] = PriceShape.HighLowClose,
            ["Apo"] = PriceShape.Close,
            ["Aroon"] = PriceShape.HighLow,
            ["AroonOsc"] = PriceShape.HighLow,
            ["Asin"] = PriceShape.Close,
            ["Atan"] = PriceShape.Close,
            ["Atr"] = PriceShape.HighLowClose,
            ["AvgPrice"] = PriceShape.OpenHighLowClose,
            ["Bbands"] = PriceShape.Close,
            ["Beta"] = PriceShape.OpenClose,
            ["Bop"] = PriceShape.OpenHighLowClose,
            ["Cci"] = PriceShape.HighLowClose,
            ["Ceil"] = PriceShape.Close,
            ["Cmo"] = PriceShape.Close,
            ["Correl"] = PriceShape.OpenClose,
            ["Cos"] = PriceShape.Close,
            ["Cosh"] = PriceShape.Close,
            ["Dema"] = PriceShape.Close,
            ["Div"] = PriceShape.OpenClose,
            ["Dx"] = PriceShape.HighLowClose,
            ["Ema"] = PriceShape.Close,
            ["Exp"] = PriceShape.Close,
            ["Floor"] = PriceShape.Close,
            ["HtDcPeriod"] = PriceShape.Close,
            ["HtDcPhase"] = PriceShape.Close,
            ["HtPhasor"] = PriceShape.Close,
            ["HtSine"] = PriceShape.Close,
            ["HtTrendline"] = PriceShape.Close,
            ["HtTrendMode"] = PriceShape.Close,
            ["Kama"] = PriceShape.Close,
            ["LinearReg"] = PriceShape.Close,
            ["LinearRegAngle"] = PriceShape.Close,
            ["LinearRegIntercept"] = PriceShape.Close,
            ["LinearRegSlope"] = PriceShape.Close,
            ["Ln"] = PriceShape.Close,
            ["Log10"] = PriceShape.Close,
            ["Macd"] = PriceShape.Close,
            ["MacdExt"] = PriceShape.Close,
            ["MacdFix"] = PriceShape.Close,
            ["Mama"] = PriceShape.Close,
            ["Max"] = PriceShape.Close,
            ["MaxIndex"] = PriceShape.Close,
            ["MedPrice"] = PriceShape.HighLow,
            ["Mfi"] = PriceShape.HighLowCloseVolume,
            ["MidPoint"] = PriceShape.Close,
            ["MidPrice"] = PriceShape.HighLow,
            ["Min"] = PriceShape.Close,
            ["MinIndex"] = PriceShape.Close,
            ["MinMax"] = PriceShape.Close,
            ["MinMaxIndex"] = PriceShape.Close,
            ["MinusDI"] = PriceShape.HighLowClose,
            ["MinusDM"] = PriceShape.HighLow,
            ["Mom"] = PriceShape.Close,
            ["MovingAverage"] = PriceShape.Close,
            ["Mult"] = PriceShape.OpenClose,
            ["Natr"] = PriceShape.HighLowClose,
            ["Obv"] = PriceShape.CloseVolume,
            ["PlusDI"] = PriceShape.HighLowClose,
            ["PlusDM"] = PriceShape.HighLow,
            ["Ppo"] = PriceShape.Close,
            ["Roc"] = PriceShape.Close,
            ["RocP"] = PriceShape.Close,
            ["RocR"] = PriceShape.Close,
            ["RocR100"] = PriceShape.Close,
            ["Rsi"] = PriceShape.Close,
            ["Sar"] = PriceShape.HighLow,
            ["SarExt"] = PriceShape.HighLow,
            ["Sin"] = PriceShape.Close,
            ["Sinh"] = PriceShape.Close,
            ["Sma"] = PriceShape.Close,
            ["Sqrt"] = PriceShape.Close,
            ["StdDev"] = PriceShape.Close,
            ["Stoch"] = PriceShape.HighLowClose,
            ["StochF"] = PriceShape.HighLowClose,
            ["StochRsi"] = PriceShape.Close,
            ["Sub"] = PriceShape.OpenClose,
            ["Sum"] = PriceShape.Close,
            ["T3"] = PriceShape.Close,
            ["Tan"] = PriceShape.Close,
            ["Tanh"] = PriceShape.Close,
            ["Tema"] = PriceShape.Close,
            ["Trima"] = PriceShape.Close,
            ["Trix"] = PriceShape.Close,
            ["TrueRange"] = PriceShape.HighLowClose,
            ["Tsf"] = PriceShape.Close,
            ["TypPrice"] = PriceShape.HighLowClose,
            ["UltOsc"] = PriceShape.HighLowClose,
            ["Variance"] = PriceShape.Close,
            ["WclPrice"] = PriceShape.HighLowClose,
            ["WillR"] = PriceShape.HighLowClose,
            ["Wma"] = PriceShape.Close,
        };

        private static readonly Dictionary<string, string[]> OutputNames = new(System.StringComparer.Ordinal)
        {
            ["Aroon"] = new[] { "outAroonDown", "outAroonUp" },
            ["Bbands"] = new[] { "outRealUpperBand", "outRealMiddleBand", "outRealLowerBand" },
            ["HtPhasor"] = new[] { "outInPhase", "outQuadrature" },
            ["HtSine"] = new[] { "outSine", "outLeadSine" },
            ["HtTrendMode"] = new[] { "outInteger" },
            ["Macd"] = new[] { "outMACD", "outMACDSignal", "outMACDHist" },
            ["MacdExt"] = new[] { "outMACD", "outMACDSignal", "outMACDHist" },
            ["MacdFix"] = new[] { "outMACD", "outMACDSignal", "outMACDHist" },
            ["Mama"] = new[] { "outMAMA", "outFAMA" },
            ["MaxIndex"] = new[] { "outInteger" },
            ["MinIndex"] = new[] { "outInteger" },
            ["MinMax"] = new[] { "outMin", "outMax" },
            ["MinMaxIndex"] = new[] { "outMinIdx", "outMaxIdx" },
            ["Stoch"] = new[] { "outSlowK", "outSlowD" },
            ["StochF"] = new[] { "outFastK", "outFastD" },
            ["StochRsi"] = new[] { "outFastK", "outFastD" },
        };

        /// <summary>
        /// The price series the function reads, in the order its signature
        /// names them.
        /// </summary>
        public static Dv[] InputsFor(string function) => Expand(Shapes[function]);

        /// <summary>
        /// The names of the result sets the function produces.
        /// </summary>
        public static string[] OutputsFor(string function)
            => OutputNames.TryGetValue(function, out string[]? names)
                ? (string[])names.Clone()
                : new[] { "outReal" };

        private static Dv[] Expand(PriceShape shape) => shape switch
        {
            PriceShape.OpenClose => new[] { Dv.Open, Dv.Close },
            PriceShape.HighLow => new[] { Dv.High, Dv.Low },
            PriceShape.HighLowClose => new[] { Dv.High, Dv.Low, Dv.Close },
            PriceShape.HighLowCloseVolume => new[] { Dv.High, Dv.Low, Dv.Close, Dv.Volume },
            PriceShape.OpenHighLowClose => new[] { Dv.Open, Dv.High, Dv.Low, Dv.Close },
            PriceShape.CloseVolume => new[] { Dv.Close, Dv.Volume },
            _ => new[] { Dv.Close },
        };
    }
}
