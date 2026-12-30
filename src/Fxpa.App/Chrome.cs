using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The look the workspace's own controls share: one text size every other
/// size is a multiple of, and the few colours of the chrome.
/// </summary>
internal static class Chrome
{
    /// <summary>
    /// The text size of every control: a quarter larger than the
    /// framework's twelve. Sizes elsewhere are multiples of it, so this
    /// one number scales the whole chrome.
    /// </summary>
    public const double FontSize = 15;

    public static readonly IBrush Bar = new SolidColorBrush(Color.Parse("#F1F1F1"));
    public static readonly IBrush Line = new SolidColorBrush(Color.Parse("#C4C4C4"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#666666"));
    public static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#1565C0"));
    public static readonly IBrush Warning = new SolidColorBrush(Color.Parse("#B3261E"));

    /// <summary>A rise, a buy and a gain, as a word or a glyph on the chrome.</summary>
    public static readonly IBrush Up = new SolidColorBrush(Color.Parse(DirectionColours.Up.Solid));

    /// <summary>A fall, a sell and a loss.</summary>
    public static readonly IBrush Down = new SolidColorBrush(Color.Parse(DirectionColours.Down.Solid));

    public static double Em(double multiple) => FontSize * multiple;

    /// <summary>A table that leaves columns out for its rows' bar counts this width.</summary>
    public const double ScrollBarWidth = 10;

    public const double ScrollThumbWidth = 6;

    /// <summary>The shortest a scroll bar's thumb is drawn, so that it can be seen and held on a short bar.</summary>
    public const double ScrollThumbLeast = 12;

    /// <summary>The colour a result is written in: a gain's, a loss's, or none of its own.</summary>
    public static IBrush? Toned(FigureTone tone) => tone switch
    {
        FigureTone.Gain => Up,
        FigureTone.Loss => Down,
        _ => null,
    };

    /// <summary>A section's heading in the side column.</summary>
    public static Border SectionHeader(string caption, Control? aside = null) => SectionHeader(caption, aside, out _);

    public static Border SectionHeader(string caption, Control? aside, out TextBlock written)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        written = new TextBlock
        {
            Text = caption,
            FontSize = Em(0.8),
            FontWeight = FontWeight.Bold,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(written);
        if (aside is not null)
        {
            Grid.SetColumn(aside, 1);
            row.Children.Add(aside);
        }

        return new Border
        {
            Background = Bar,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(Em(0.5), Em(0.2)),
            Child = row,
        };
    }

    /// <summary>A thin upright rule between two groups of a tool row.</summary>
    public static Rectangle Separator() => new()
    {
        Width = 1,
        Fill = Line,
        Margin = new Thickness(Em(0.35), Em(0.2)),
        VerticalAlignment = VerticalAlignment.Stretch,
    };
}
