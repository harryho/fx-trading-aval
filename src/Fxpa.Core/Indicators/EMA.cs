using System.Diagnostics;
using Fxpa.Core.Data;

namespace Fxpa.Core.Indicators
{
    // The alias lives inside the namespace: the enclosing namespace also
    // declares a member with this name, which wins a top-level lookup.
    using Core = TicTacTec.TA.Library.Core;

    /// <summary>
    /// Exponential Moving Average indicator.
    /// </summary>
    public class EMA : Indicator
    {
        private int _timePeriod = 17;

        public EMA()
            : base(true, true, "Exponential Moving Average", new[] { "EMA" })
        {
        }

        public int TimePeriod
        {
            get => _timePeriod;
            set => _timePeriod = value;
        }

        protected override void OnCalculate(int startingIndex, int indexCount)
        {
            double[] close = DataProvider.GetDataValues(Bar.DataValueSourceEnum.Close, startingIndex, indexCount);

            double[] emaResults = new double[indexCount];

            int beginIndex = 0;
            int numberElements = 0;

            Core.RetCode code = Core.Ema(0, indexCount - 1, close, TimePeriod,
                out beginIndex, out numberElements, emaResults);

            Debug.Assert(code == Core.RetCode.Success);

            Results!.SetResultSetValues("EMA", beginIndex, numberElements, emaResults);
        }
    }
}
