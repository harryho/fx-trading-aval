using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;

namespace Fxpa.Core.Settings;

/// <summary>
/// What the workspace remembers from one run to the next: where its
/// window stood, the charts open in its tabs with what the trader put on
/// them, every other chart the trader put something on, and how the
/// trader had the chart and the panels set. A value
/// here is the one a first run starts with. Orders and replays are not
/// remembered.
/// </summary>
public sealed record WorkspaceSettings
{
    public WindowPlacement Window { get; init; } = WindowPlacement.FirstRun;

    public Symbol Symbol { get; init; } = Symbol.GBPUSD;

    public Interval Period { get; init; } = Interval.MIN1;

    public AppearanceScheme Scheme { get; init; } = AppearanceScheme.DarkNatural;

    public bool Crosshair { get; init; }

    public bool DataBox { get; init; } = true;

    public bool ChartShift { get; init; } = true;

    public bool LimitView { get; init; } = true;

    /// <summary>The whole orders the tabs under the chart show.</summary>
    public int OrderRows { get; init; } = OrderRowsSplit.LeastRows;

    public int SideWidth { get; init; } = SideColumnSplit.OwnWidth;

    /// <summary>The side column's sections the trader has shut, by name.</summary>
    public IReadOnlyList<string> Shut { get; init; } = System.Array.Empty<string>();

    /// <summary>The replay's speed, in bars a second.</summary>
    public int ReplaySpeed { get; init; } = SessionReplay.Speeds[0];

    /// <summary>The ticket's lots as the trader left them written.</summary>
    public string Lots { get; init; } = DefaultLots;

    public const string DefaultLots = "0.10";

    /// <summary>
    /// The charts open, in their tabs' order; none in a file from before
    /// the tabs, whose symbol and period are then the one chart.
    /// </summary>
    public IReadOnlyList<ChartSettings> Charts { get; init; } = System.Array.Empty<ChartSettings>();

    /// <summary>Which of the charts is shown, from nought.</summary>
    public int ActiveChart { get; init; }

    /// <summary>
    /// The charts in no tab that hold what the trader put on them: a
    /// symbol changed in the box, or a chart closed, keeps its work.
    /// </summary>
    public IReadOnlyList<ChartSettings> KeptCharts { get; init; } = System.Array.Empty<ChartSettings>();

    public bool Equals(WorkspaceSettings? other)
        => other is not null
           && Window == other.Window
           && Symbol == other.Symbol
           && Period == other.Period
           && Scheme == other.Scheme
           && Crosshair == other.Crosshair
           && DataBox == other.DataBox
           && ChartShift == other.ChartShift
           && LimitView == other.LimitView
           && OrderRows == other.OrderRows
           && SideWidth == other.SideWidth
           && System.Linq.Enumerable.SequenceEqual(Shut, other.Shut)
           && ReplaySpeed == other.ReplaySpeed
           && Lots == other.Lots
           && System.Linq.Enumerable.SequenceEqual(Charts, other.Charts)
           && ActiveChart == other.ActiveChart
           && System.Linq.Enumerable.SequenceEqual(KeptCharts, other.KeptCharts);

    public override int GetHashCode()
        => System.HashCode.Combine(Window, Symbol, Period, Scheme, OrderRows, SideWidth, ReplaySpeed, Lots);
}

/// <summary>
/// One chart as the trader left it: its symbol and period, the file its
/// bars were read from, if any, the indicators on it with their settings,
/// colours and pane heights, and the drawings on it.
/// </summary>
public sealed record ChartSettings(Symbol Symbol, Interval Period)
{
    /// <summary>The file the bars were read from; none for the bundled history.</summary>
    public string? File { get; init; }

    /// <summary>The period of the file's bars.</summary>
    public Interval FilePeriod { get; init; } = Interval.MIN1;

    public IReadOnlyList<IndicatorSettings> Indicators { get; init; } = System.Array.Empty<IndicatorSettings>();

    public IReadOnlyList<DrawingSettings> Drawings { get; init; } = System.Array.Empty<DrawingSettings>();

    /// <summary>
    /// Whether the trader put anything on the chart: an indicator, a
    /// drawing, a file's bars or a period of their own.
    /// </summary>
    public bool HoldsWork => Indicators.Count > 0 || Drawings.Count > 0 || File is not null || Period != Interval.MIN1;

    public bool Equals(ChartSettings? other)
        => other is not null
           && Symbol == other.Symbol
           && Period == other.Period
           && File == other.File
           && FilePeriod == other.FilePeriod
           && System.Linq.Enumerable.SequenceEqual(Indicators, other.Indicators)
           && System.Linq.Enumerable.SequenceEqual(Drawings, other.Drawings);

    public override int GetHashCode() => System.HashCode.Combine(Symbol, Period, File, Indicators.Count, Drawings.Count);
}

/// <summary>
/// One indicator on a chart: the name the picker offers it by, each
/// setting by its label - a number, or a moving average's type by name -
/// each line's colour by the line's name, and the share of the chart its
/// pane was given by hand, if it was.
/// </summary>
public sealed record IndicatorSettings(string Name)
{
    public IReadOnlyList<KeyValuePair<string, IndicatorSetting>> Settings { get; init; }
        = System.Array.Empty<KeyValuePair<string, IndicatorSetting>>();

    public IReadOnlyList<KeyValuePair<string, string>> Colours { get; init; } = System.Array.Empty<KeyValuePair<string, string>>();

    public double? PaneShare { get; init; }

    public bool Equals(IndicatorSettings? other)
        => other is not null
           && Name == other.Name
           && System.Linq.Enumerable.SequenceEqual(Settings, other.Settings)
           && System.Linq.Enumerable.SequenceEqual(Colours, other.Colours)
           && PaneShare == other.PaneShare;

    public override int GetHashCode() => System.HashCode.Combine(Name, Settings.Count, Colours.Count, PaneShare);
}

/// <summary>A setting's value: a number, or the name of a choice.</summary>
public readonly record struct IndicatorSetting(double? Number, string? Choice)
{
    public static IndicatorSetting Of(double number) => new(number, null);

    public static IndicatorSetting Named(string choice) => new(null, choice);
}

/// <summary>One drawing on a chart: its kind, its colour, its wording and its points.</summary>
public sealed record DrawingSettings(Drawings.DrawingKind Kind, string Colour, string Text, IReadOnlyList<Drawings.DrawingAnchor> Points)
{
    public bool Equals(DrawingSettings? other)
        => other is not null
           && Kind == other.Kind
           && Colour == other.Colour
           && Text == other.Text
           && System.Linq.Enumerable.SequenceEqual(Points, other.Points);

    public override int GetHashCode() => System.HashCode.Combine(Kind, Colour, Text, Points.Count);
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
