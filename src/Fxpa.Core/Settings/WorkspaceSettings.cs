using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;

namespace Fxpa.Core.Settings;

/// <summary>
/// What the workspace remembers from one run to the next: where its
/// window stood, what it charted and how the trader had the chart and
/// the panels set. A value here is the one a first run starts with.
/// Orders, replays, indicators and drawings are not remembered.
/// </summary>
public sealed record WorkspaceSettings
{
    public WindowPlacement Window { get; init; } = WindowPlacement.FirstRun;

    public Symbol Symbol { get; init; } = Symbol.GBPUSD;

    public Interval Period { get; init; } = Interval.MIN1;

    public AppearanceScheme Scheme { get; init; } = AppearanceScheme.DarkNatural;

    public bool Crosshair { get; init; }

    public bool ChartShift { get; init; } = true;

    public bool LimitView { get; init; } = true;

    /// <summary>The whole orders the tabs under the chart show.</summary>
    public int OrderRows { get; init; } = OrderRowsSplit.LeastRows;

    /// <summary>The side column's width.</summary>
    public int SideWidth { get; init; } = SideColumnSplit.OwnWidth;

    /// <summary>The side column's sections the trader has shut, by name.</summary>
    public IReadOnlyList<string> Shut { get; init; } = System.Array.Empty<string>();

    /// <summary>The replay's speed, in bars a second.</summary>
    public int ReplaySpeed { get; init; } = SessionReplay.Speeds[0];

    /// <summary>The ticket's lots as the trader left them written.</summary>
    public string Lots { get; init; } = DefaultLots;

    public const string DefaultLots = "0.10";

    public bool Equals(WorkspaceSettings? other)
        => other is not null
           && Window == other.Window
           && Symbol == other.Symbol
           && Period == other.Period
           && Scheme == other.Scheme
           && Crosshair == other.Crosshair
           && ChartShift == other.ChartShift
           && LimitView == other.LimitView
           && OrderRows == other.OrderRows
           && SideWidth == other.SideWidth
           && System.Linq.Enumerable.SequenceEqual(Shut, other.Shut)
           && ReplaySpeed == other.ReplaySpeed
           && Lots == other.Lots;

    public override int GetHashCode()
        => System.HashCode.Combine(Window, Symbol, Period, Scheme, OrderRows, SideWidth, ReplaySpeed, Lots);
}

/// <summary>
/// Where the trader's window stood: maximised or not, and the size and
/// the place it has when it is not. A window never moved has no place,
/// and is centred.
/// </summary>
public readonly record struct WindowPlacement(bool Maximised, int Width, int Height, int? X, int? Y)
{
    public const int RestoredWidth = 1024;
    public const int RestoredHeight = 640;
    public const int SmallestWidth = 800;
    public const int SmallestHeight = 600;

    /// <summary>Maximised, as the source's main form opens; restored, it is 1024 by 640 and centred.</summary>
    public static WindowPlacement FirstRun { get; } = new(true, RestoredWidth, RestoredHeight, null, null);

    /// <summary>
    /// The placement a window can take on the screens there are now. Its
    /// size is held between the smallest the window can be and the
    /// screen it stands on. Its place is kept only while the middle of
    /// its top edge is on a screen, so its title bar can be reached; a
    /// window left on a screen that is gone is centred.
    /// </summary>
    public WindowPlacement OnScreens(IReadOnlyList<ScreenArea> screens)
    {
        if (screens.Count == 0)
        {
            return this with
            {
                Width = System.Math.Max(Width, SmallestWidth),
                Height = System.Math.Max(Height, SmallestHeight),
            };
        }

        ScreenArea? home = null;
        if (X is { } x && Y is { } y)
        {
            foreach (ScreenArea screen in screens)
            {
                if (screen.Holds(x + (int)(Width * screen.Scaling / 2), y))
                {
                    home = screen;
                    break;
                }
            }
        }

        ScreenArea on = home ?? screens[0];
        return new WindowPlacement(
            Maximised,
            System.Math.Clamp(Width, SmallestWidth, System.Math.Max(SmallestWidth, (int)(on.Width / on.Scaling))),
            System.Math.Clamp(Height, SmallestHeight, System.Math.Max(SmallestHeight, (int)(on.Height / on.Scaling))),
            home is null ? null : X,
            home is null ? null : Y);
    }
}

/// <summary>
/// The part of a screen a window can use, in the desktop's pixels, and
/// how many of them the screen gives to one of the window's own units.
/// A window's place is in the desktop's pixels and its size in its own.
/// </summary>
public readonly record struct ScreenArea(int X, int Y, int Width, int Height, double Scaling = 1.0)
{
    public bool Holds(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}
