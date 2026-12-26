using System;
using System.Globalization;

namespace Fxpa.Core.Session;

/// <summary>
/// The cells' text. The source rendered its cells with the machine's
/// current culture; the rewrite pins the invariant culture so one record
/// reads the same on every machine.
/// </summary>
internal static class PanelText
{
    public static string Price(double value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Points(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Time(DateTime value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Signal(int arrow)
    {
        if (arrow == 1)
        {
            return "Up";
        }

        if (arrow == -1)
        {
            return "Dn";
        }

        return "";
    }
}
