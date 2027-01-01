using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Fxpa.App;

/// <summary>
/// The strip of open charts under the chart, where the source keeps its
/// sessions' buttons: a tab for each, the chart shown marked, and a mark
/// on each that closes it. A click on a tab shows its chart.
/// </summary>
public sealed class ChartTabs : Border
{
    private static readonly IBrush Shown = Brushes.White;

    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    private readonly ScrollViewer _scroll;
    private readonly List<Border> _tabs = new();
    private readonly List<Button> _closes = new();
    private readonly List<TextBlock> _titles = new();
    private string[] _written = Array.Empty<string>();
    private string[] _tipsWritten = Array.Empty<string>();
    private int _active = -1;

    public ChartTabs()
    {
        Background = Chrome.Bar;
        BorderBrush = Chrome.Line;
        BorderThickness = new Thickness(0, 1, 0, 0);
        _scroll = new ScrollViewer
        {
            Content = _row,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Child = _scroll;

        // A tab is brought into view only once it has its place: the
        // first time the strip is laid out, and each time it is made
        // narrower or wider.
        _row.SizeChanged += (_, _) => Dispatcher.UIThread.Post(BringActiveIntoView);
        _scroll.SizeChanged += (_, _) => Dispatcher.UIThread.Post(BringActiveIntoView);
    }

    private void BringActiveIntoView()
    {
        if (_active >= 0 && _active < _tabs.Count)
        {
            _tabs[_active].BringIntoView();
        }
    }

    /// <summary>Raised with a tab's place when the trader clicks it.</summary>
    public event Action<int>? Chosen;

    /// <summary>Raised with a tab's place when the trader clicks its close mark.</summary>
    public event Action<int>? CloseRequested;

    public int Count => _tabs.Count;

    /// <summary>The place of the tab marked as the chart shown, or -1.</summary>
    public int Active => _active;

    public Control Tab(int index) => _tabs[index];

    public Button CloseButton(int index) => _closes[index];

    public string Title(int index) => _titles[index].Text ?? string.Empty;

    /// <summary>
    /// Shows the tabs as the workspace has them. Tabs whose titles have
    /// not changed are kept, so a click on a tab changes only the marks.
    /// </summary>
    public void Show(IReadOnlyList<string> titles, IReadOnlyList<string> tips, int active)
    {
        if (!Same(titles, _written) || !Same(tips, _tipsWritten))
        {
            Rebuild(titles, tips);
        }

        if (active == _active)
        {
            return;
        }

        _active = active;
        for (int i = 0; i < _tabs.Count; i++)
        {
            Mark(i, i == active);
        }

        BringActiveIntoView();
    }

    private static bool Same(IReadOnlyList<string> one, string[] other)
    {
        if (one.Count != other.Length)
        {
            return false;
        }

        for (int i = 0; i < other.Length; i++)
        {
            if (one[i] != other[i])
            {
                return false;
            }
        }

        return true;
    }

    private void Rebuild(IReadOnlyList<string> titles, IReadOnlyList<string> tips)
    {
        _row.Children.Clear();
        _tabs.Clear();
        _closes.Clear();
        _titles.Clear();
        _written = new string[titles.Count];
        _tipsWritten = new string[tips.Count];
        _active = -1;
        for (int i = 0; i < titles.Count; i++)
        {
            _written[i] = titles[i];
            _tipsWritten[i] = tips[i];
            int place = i;
            var title = new TextBlock
            {
                Text = titles[i],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Chrome.Em(0.6), 0, Chrome.Em(0.2), 0),
            };
            var close = new Button
            {
                Width = Chrome.Em(1.4),
                Height = Chrome.Em(1.4),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, Chrome.Em(0.3), 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Focusable = false,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            close.Classes.Add("remove");
            close.Content = ToolIcons.For(close, ToolIcons.Close, ems: 0.7);
            ToolTip.SetTip(close, "Close " + titles[i] + " (Ctrl+F4)");
            close.Click += (_, _) => CloseRequested?.Invoke(place);

            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(title);
            line.Children.Add(close);
            var tab = new Border
            {
                Child = line,
                Height = Chrome.Em(1.8),
                BorderBrush = Chrome.Line,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            ToolTip.SetTip(tab, tips[i]);
            tab.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed)
                {
                    e.Handled = true;
                    Chosen?.Invoke(place);
                }
            };

            _tabs.Add(tab);
            _closes.Add(close);
            _titles.Add(title);
            _row.Children.Add(tab);
            Mark(i, false);
        }
    }

    private void Mark(int index, bool shown)
    {
        Border tab = _tabs[index];
        tab.Background = shown ? Shown : Brushes.Transparent;
        _titles[index].FontWeight = shown ? FontWeight.SemiBold : FontWeight.Normal;
        _titles[index].Foreground = shown ? Chrome.Accent : Chrome.Muted;
    }
}
