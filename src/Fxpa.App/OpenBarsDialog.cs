using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Fxpa.Core;
using Fxpa.Core.Data;

namespace Fxpa.App;

/// <summary>
/// Asks what a CSV file's bars are, which the file does not say: the
/// symbol they are of and their period, each guessed from the file and
/// the trader's to change. Open charts them; Cancel and Esc leave
/// everything as it was.
/// </summary>
public sealed class OpenBarsDialog : Window
{
    private readonly ComboBox _symbol = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _period = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _open = new() { Content = "Open", IsDefault = true, MinWidth = Chrome.Em(5) };
    private readonly Button _cancel = new() { Content = "Cancel", IsCancel = true, MinWidth = Chrome.Em(5) };

    public OpenBarsDialog(string path, IReadOnlyList<Bar> bars, IReadOnlyList<Symbol> symbols, Symbol symbol, Interval period)
    {
        Title = "Open bars from " + Path.GetFileName(path);
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _symbol.ItemsSource = symbols;
        _symbol.SelectedItem = symbol;
        _period.ItemsSource = Enum.GetValues<Interval>();
        _period.ItemTemplate = new FuncDataTemplate<Interval>((interval, _) => new TextBlock { Text = Intervals.Label(interval) });
        _period.SelectedItem = period;

        var form = new Grid { Margin = new Thickness(0, Chrome.Em(0.8), 0, 0) };
        form.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        form.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Chrome.Em(9))));
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Place(form, 0, "Symbol", _symbol);
        Place(form, 1, "Period of the bars", _period);

        _open.Click += (_, _) =>
        {
            if (_symbol.SelectedItem is Symbol chosen && _period.SelectedItem is Interval of)
            {
                Chosen = (chosen, of);
            }

            Close();
        };
        _cancel.Click += (_, _) => Close();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = Chrome.Em(0.5),
            Margin = new Thickness(0, Chrome.Em(1), 0, 0),
        };
        buttons.Children.Add(_open);
        buttons.Children.Add(_cancel);

        var body = new StackPanel { Margin = new Thickness(Chrome.Em(1.2)), MinWidth = Chrome.Em(22) };
        body.Children.Add(new TextBlock { Text = Described(bars), Foreground = Chrome.Muted });
        body.Children.Add(form);
        body.Children.Add(new TextBlock
        {
            Text = "The chart shows no period shorter than its bars'.",
            Foreground = Chrome.Muted,
            Margin = new Thickness(0, Chrome.Em(0.6), 0, 0),
        });
        body.Children.Add(buttons);
        Content = body;
    }

    /// <summary>What the trader chose, once Open is chosen; none for Cancel.</summary>
    public (Symbol Symbol, Interval Period)? Chosen { get; private set; }

    public ComboBox SymbolBox => _symbol;

    public ComboBox PeriodBox => _period;

    public Button OpenButton => _open;

    public Button CancelButton => _cancel;

    private static string Described(IReadOnlyList<Bar> bars)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{bars.Count:N0} bars, from {bars[0].Time:yyyy-MM-dd HH:mm} to {bars[^1].Time:yyyy-MM-dd HH:mm}.");

    private static void Place(Grid form, int row, string label, Control box)
    {
        var text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, Chrome.Em(0.2), Chrome.Em(0.8), Chrome.Em(0.2)),
        };
        Grid.SetRow(text, row);
        Grid.SetRow(box, row);
        Grid.SetColumn(box, 1);
        box.Margin = new Thickness(0, Chrome.Em(0.2));
        form.Children.Add(text);
        form.Children.Add(box);
    }
}
