using System.Diagnostics;
using Fxpa.Core.Data;

namespace Fxpa.Core.Indicators
{
    // The alias lives inside the namespace: the enclosing namespace also
    // declares a member with this name, which wins a top-level lookup.
    using Core = TicTacTec.TA.Library.Core;

    /// <summary>
    /// Moving Average Convergence/Divergence. Reads the average-price series
    /// — (O+H+L+C)/4 — not close: that is the application's own convention
    /// and what its golden fixtures encode.
    /// </summary>
    public class MACD : Indicator
    {
        private int _fastPeriod = 12;
        private int _slowPeriod = 26;
        private int _signal = 9;

        public MACD()
            : base(true, false, "Moving Average Convergence/Divergence", new[] { "MACD", "MACDHistory", "MACDSignal" })
        {
        }

        public int FastPeriod
        {
            get => _fastPeriod;
            set => _fastPeriod = value;
        }

        public int SlowPeriod
        {
            get => _slowPeriod;
            set => _slowPeriod = value;
        }

        public int Signal
        {
            get => _signal;
            set => _signal = value;
        }

        protected override void OnCalculate(int startingIndex, int indexCount)
        {
            double[] averages = DataProvider.GetDataValues(Bar.DataValueSourceEnum.Average, startingIndex, indexCount);

            double[] macd = new double[averages.Length];
            double[] macdSignal = new double[averages.Length];
            double[] macdHistory = new double[averages.Length];

            int beginIndex, number;
            Core.RetCode code = Core.Macd(0, indexCount - 1, averages,
                FastPeriod, SlowPeriod, Signal,
                out beginIndex, out number, macd, macdSignal, macdHistory);

            Debug.Assert(code == Core.RetCode.Success);

            Results!.SetResultSetValues("MACD", beginIndex, number, macd);
            Results!.SetResultSetValues("MACDHistory", beginIndex, number, macdHistory);
            Results!.SetResultSetValues("MACDSignal", beginIndex, number, macdSignal);
        }
    }
}
