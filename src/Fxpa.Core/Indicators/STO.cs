using System.Diagnostics;
using Fxpa.Core.Data;

namespace Fxpa.Core.Indicators
{
    // The alias lives inside the namespace: the enclosing namespace also
    // declares a member with this name, which wins a top-level lookup.
    using Core = TicTacTec.TA.Library.Core;

    /// <summary>
    /// Slow Stochastic: SlowD (%D) is a moving average of %K and produces
    /// the trading signals.
    /// </summary>
    public class STO : Indicator
    {
        private int _fastKPeriod = 8;
        private int _slowKPeriod = 5;
        private int _slowDPeriod = 3;
        private Core.MAType _slowKMAType = Core.MAType.Ema;
        private Core.MAType _slowDMAType = Core.MAType.Ema;

        public STO()
            : base(true, false, "Stochastic", new[] { "STOSlowK", "STOSlowD" })
        {
        }

        public int FastKPeriod
        {
            get => _fastKPeriod;
            set => _fastKPeriod = value;
        }

        public int SlowKPeriod
        {
            get => _slowKPeriod;
            set => _slowKPeriod = value;
        }

        public int SlowDPeriod
        {
            get => _slowDPeriod;
            set => _slowDPeriod = value;
        }

        protected override void OnCalculate(int startingIndex, int indexCount)
        {
            double[] high = DataProvider.GetDataValues(Bar.DataValueSourceEnum.High, startingIndex, indexCount);
            double[] low = DataProvider.GetDataValues(Bar.DataValueSourceEnum.Low, startingIndex, indexCount);
            double[] close = DataProvider.GetDataValues(Bar.DataValueSourceEnum.Close, startingIndex, indexCount);

            double[] resultSlowK = new double[high.Length];
            double[] resultSlowD = new double[high.Length];

            int beginIndex, number;

            Core.RetCode code = Core.Stoch(0, indexCount - 1, high, low, close,
                FastKPeriod, SlowKPeriod, _slowKMAType, SlowDPeriod, _slowDMAType,
                out beginIndex, out number, resultSlowK, resultSlowD);

            Debug.Assert(code == Core.RetCode.Success);

            Results!.SetResultSetValues("STOSlowK", beginIndex, number, resultSlowK);
            Results!.SetResultSetValues("STOSlowD", beginIndex, number, resultSlowD);
        }
    }
}
