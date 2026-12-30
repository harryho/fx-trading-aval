using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Fxpa.App;

/// <summary>
/// The status bar's cells in their row: the failure, the hint, the
/// replay and the session's summary. A failure is as wide as its
/// sentence, up to four fifths of the room it shares with the hint,
/// so a short one is never cut for the hint's sake. While a replay is
/// under way and the bar cannot hold the hint whole beside the other
/// cells, the summary gives way: the replay's cell carries the bar
/// count, and the symbol and the period stand in the tool row and in
/// the pane's title.
/// </summary>
internal sealed class StatusRow : Grid
{
    private const double FailureMost = 0.8;

    private readonly TextBlock _failure;
    private readonly TextBlock _hint;
    private readonly TextBlock _replay;
    private readonly TextBlock _summary;

    public StatusRow(TextBlock failure, TextBlock hint, TextBlock replay, TextBlock summary)
    {
        _failure = failure;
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
        foreach (TextBlock cell in new[] { failure, hint, replay, summary })
        {
            cell.PropertyChanged += (_, change) =>
            {
                if (change.Property == TextBlock.TextProperty
                    || (change.Property == IsVisibleProperty && ReferenceEquals(cell, failure)))
                {
                    InvalidateMeasure();
                }
            };
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _summary.IsVisible = !_replay.IsVisible
                             || Across(_hint) <= SharedRoom(constraint.Width, withTheSummary: true) - FailureAcross(constraint.Width, withTheSummary: true);
        if (_failure.IsVisible)
        {
            _failure.MaxWidth = Math.Max(
                0, FailureAcross(constraint.Width, _summary.IsVisible) - _failure.Margin.Left - _failure.Margin.Right);
        }

        return base.MeasureOverride(constraint);
    }

    // What the failure and the hint have between them.
    private double SharedRoom(double bar, bool withTheSummary)
        => bar - (_replay.IsVisible ? Across(_replay) : 0) - (withTheSummary ? Across(_summary) : 0);

    private double FailureAcross(double bar, bool withTheSummary)
        => _failure.IsVisible
            ? Math.Min(Across(_failure), Math.Max(0, SharedRoom(bar, withTheSummary) * FailureMost))
            : 0;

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
