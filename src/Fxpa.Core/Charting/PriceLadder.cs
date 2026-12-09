using System;

namespace Fxpa.Core.Charting;

/// <summary>
/// The price ladder: the automatic spacing of the horizontal grid lines
/// and of the price labels. The input is the display limit's height
/// divided by ten.
/// </summary>
public static class PriceLadder
{
    public static float ComputeLabelSpacing(float displayLimitHeight)
    {
        double temp = displayLimitHeight / 10d;
        double power = 0;

        if (temp < 1d)
        {
            while (temp > 0d && temp < 0.1d)
            {
                temp *= 10d;
                power++;
            }
        }
        else
        {
            while (temp >= 10d)
            {
                temp /= 10d;
                power--;
            }
        }

        if (temp < (0.2d + 0.5d) / 2d)
        {
            temp = 0.2d;
        }
        else if (temp < (0.5d + 1d) / 2d)
        {
            temp = 0.5d;
        }
        else if (temp <= 1.5d)
        {
            temp = 1d;
        }
        else if (temp <= 3d)
        {
            temp = 2d;
        }
        else if (temp <= 7d)
        {
            temp = 5d;
        }
        else
        {
            temp = 10d;
        }

        float spacing = (float)temp * (float)Math.Pow(10d, -power);
        return spacing * 0.5f;
    }
}
