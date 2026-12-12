using System;
using System.Collections.Generic;
using System.Globalization;
using Fxpa.Core.Data;

namespace Fxpa.Core.Charting;

/// <summary>
/// What the crosshair shows under the pointer: the bar's index, the time
/// label, the price label and the message line.
/// </summary>
public sealed record CrosshairReadout(
    int BarIndex, string TimeText, string PriceText, string MessageText);

/// <summary>
/// The crosshair's readout rule: the bar under the pointer, its time in
/// the short form, the price under the pointer in the symbol's own format,
/// and the bar's open, high, low and close. The source's legacy hand-rolled
/// indicator values are dropped; nothing is read for them.
/// </summary>
public static class CrosshairRules
{
    public static CrosshairReadout ReadoutAt(
        ChartViewState state,
        Pt pointerPixel,
        IReadOnlyList<Bar> slice,
        Symbol symbol,
        IReadOnlyList<DateTime>? barTimes)
    {
        float drawingX = (pointerPixel.X - state.PlotArea.X - state.ViewPan) / state.ViewZoom;
        float drawingY = state.PlotArea.Y + state.PriceScale * state.DisplayLimit.Top
            + state.ViewPanY - pointerPixel.Y;
        drawingY /= state.ViewZoomY * state.PriceScale;

        float pitch = state.ItemWidth + state.ItemMargin;
        int index = (int)(drawingX / pitch);

        string priceText = drawingY.ToString(
            AppConst.PriceFormatFor(symbol), CultureInfo.InvariantCulture);

        string timeText = string.Empty;
        string messageText = string.Empty;
        if (barTimes == null)
        {
            timeText = index.ToString(CultureInfo.InvariantCulture);
            messageText = timeText;
        }
        else if (index >= 0 && index < slice.Count && index < barTimes.Count)
        {
            timeText = AxisLayout.FormatShortDateTime(barTimes[index]);
            messageText = timeText
                + " O " + slice[index].Open.ToString(AppConst.MessageFormatFor(symbol), CultureInfo.InvariantCulture)
                + " C " + slice[index].Close.ToString(AppConst.MessageFormatFor(symbol), CultureInfo.InvariantCulture)
                + " L " + slice[index].Low.ToString(AppConst.MessageFormatFor(symbol), CultureInfo.InvariantCulture)
                + " H " + slice[index].High.ToString(AppConst.MessageFormatFor(symbol), CultureInfo.InvariantCulture);
        }

        return new CrosshairReadout(index, timeText, priceText, messageText);
    }
}
