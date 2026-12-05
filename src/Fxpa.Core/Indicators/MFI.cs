using System.Diagnostics;
using Fxpa.Core.Data;

namespace Fxpa.Core.Indicators
{
    // The alias lives inside the namespace: the enclosing namespace also
    // declares a member with this name, which wins a top-level lookup.
    using Core = TicTacTec.TA.Library.Core;

    /// <summary>
    /// Money Flow Index indicator.
    /// </summary>
    public class MFI : Indicator
    {
        private int _timePeriod = 14;

        public MFI()
            : base(true, false, "Money Flow Index", new[] { "MFI" })
        {
        }

        public int TimePeriod
        {
            get => _timePeriod;
            set => _timePeriod = value;
        }

        protected override void OnCalculate(int startingIndex, int indexCount)
        {
            double[] high = DataProvider.GetDataValues(Bar.DataValueSourceEnum.High, startingIndex, indexCount);
            double[] low = DataProvider.GetDataValues(Bar.DataValueSourceEnum.Low, startingIndex, indexCount);
            double[] close = DataProvider.GetDataValues(Bar.DataValueSourceEnum.Close, startingIndex, indexCount);
            double[] volume = DataProvider.GetDataValues(Bar.DataValueSourceEnum.Volume, startingIndex, indexCount);

            double[] result = new double[high.Length];

            int beginIndex, number;

            Core.RetCode code = Core.Mfi(0, indexCount - 1, high, low, close, volume, TimePeriod,
                out beginIndex, out number, result);

            Debug.Assert(code == Core.RetCode.Success);

            Results!.SetResultSetValues("MFI", beginIndex, number, result);
        }
    }
}
