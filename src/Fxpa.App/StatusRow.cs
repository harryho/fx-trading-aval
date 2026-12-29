using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Fxpa.App;

/// <summary>
/// The status bar's cells in their row: the failure, the hint, the
/// replay and the session's summary. While a replay is under way and
/// the bar cannot hold the hint whole beside the other two, the summary
/// gives way: the replay's cell carries the bar count, and the symbol
/// and the period stand in the tool row and in the pane's title.
/// </summary>
internal sealed class StatusRow : Grid
{
    private readonly TextBlock _hint;
    private readonly TextBlock _replay;
    private readonly TextBlock _summary;

    public StatusRow(TextBlock failure, TextBlock hint, TextBlock replay, TextBlock summary)
    {
        _hint = hint;
        _replay = replay;
        _summary = summary;

        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        SetColumn(hint, 1);
        SetColumn(replay, 2);
        SetColumn(summary, 3);
        Children.Add(failure);
        Children.Add(hint);
        Children.Add(replay);
        Children.Add(summary);

        // A new sentence can leave its cell as wide as it was - hidden,
        // or cut to the same room - and the row is owed a measure all
        // the same.
        foreach (TextBlock cell in new[] { hint, replay, summary })
        {
            cell.PropertyChanged += (_, change) =>
            {
                if (change.Property == TextBlock.TextProperty)
                {
                    InvalidateMeasure();
                }
            };
        }
    }

    /// <summary>
    /// Gives a failure the larger share of the bar from the hint, and
    /// no room at all while there is none.
    /// </summary>
    public void ShareWithAFailure(bool shown)
    {
        ColumnDefinitions[0].Width = shown ? new GridLength(3, GridUnitType.Star) : GridLength.Auto;
        ColumnDefinitions[1].Width = new GridLength(shown ? 2 : 1, GridUnitType.Star);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _summary.IsVisible = !_replay.IsVisible || HoldsTheHintWhole(constraint.Width);
        return base.MeasureOverride(constraint);
    }

    private bool HoldsTheHintWhole(double bar)
    {
        double room = bar - Across(_replay) - Across(_summary);
        GridLength failure = ColumnDefinitions[0].Width;
        GridLength hint = ColumnDefinitions[1].Width;
        if (failure.IsStar)
        {
            room *= hint.Value / (failure.Value + hint.Value);
        }

        return Across(_hint) <= room;
    }

    /// <summary>
    /// How much of the bar a cell's whole sentence takes. It is read
    /// from the sentence and not from the cell, which measures as
    /// nothing while it is hidden and as what it was cut to while it is
    /// trimmed.
    /// </summary>
    private static double Across(TextBlock cell)
    {
        var sentence = new FormattedText(
            cell.Text ?? string.Empty,
            CultureInfo.CurrentCulture,
            cell.FlowDirection,
            new Typeface(cell.FontFamily, cell.FontStyle, cell.FontWeight),
            cell.FontSize,
            null);
        return Math.Ceiling(sentence.WidthIncludingTrailingWhitespace) + cell.Margin.Left + cell.Margin.Right;
    }
}
