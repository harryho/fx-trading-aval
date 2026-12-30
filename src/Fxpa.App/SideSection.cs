using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Fxpa.App;

/// <summary>
/// One headed section of the side column. A click on its heading shuts
/// it to the heading alone, so the sections under it and over it take
/// its room, and a second click opens it; Enter and Space do the same
/// with the keyboard's focus on the heading. The mark at the heading's
/// right points down over an open section and to the right on a shut
/// one.
/// </summary>
public sealed class SideSection : DockPanel
{
    private static readonly Geometry OpenMark = Geometry.Parse("M0,0 L8,0 L4,5 Z");
    private static readonly Geometry ShutMark = Geometry.Parse("M0,0 L5,4 L0,8 Z");

    private readonly Avalonia.Controls.Shapes.Path _mark = new()
    {
        Data = OpenMark,
        Fill = Chrome.Muted,
        Width = 8,
        Height = 8,
        Stretch = Stretch.None,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, Chrome.Em(0.2), 0),
    };

    private readonly Control _body;
    private readonly TextBlock _caption;
    private int? _count;

    public SideSection(string title, Control body)
    {
        Title = title;
        _body = body;
        Heading = Chrome.SectionHeader(title.ToUpperInvariant(), _mark, out _caption);
        Heading.Focusable = true;
        Heading.Cursor = new Cursor(StandardCursorType.Hand);
        Heading.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(Heading).Properties.IsLeftButtonPressed)
            {
                IsOpen = !IsOpen;
                e.Handled = true;
            }
        };
        Heading.KeyDown += (_, e) =>
        {
            if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.Space)
            {
                IsOpen = !IsOpen;
                e.Handled = true;
            }
        };
        SetDock(Heading, Dock.Top);
        Children.Add(Heading);
        Children.Add(body);
        Say();
    }

    /// <summary>The section's name, as the settings file writes it.</summary>
    public string Title { get; }

    public Border Heading { get; }

    public event Action<SideSection>? Toggled;

    /// <summary>
    /// The rows of the section's list, written in the heading: a short
    /// list's scroll bar cannot say how long the list is.
    /// </summary>
    public int? Count
    {
        get => _count;
        set
        {
            if (_count != value)
            {
                _count = value;
                _caption.Text = HeadingText;
            }
        }
    }

    public string HeadingText
        => _count is { } count
            ? Title.ToUpperInvariant() + " · " + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : Title.ToUpperInvariant();

    public bool IsOpen
    {
        get => _body.IsVisible;
        set
        {
            if (_body.IsVisible == value)
            {
                return;
            }

            _body.IsVisible = value;
            Say();
            Toggled?.Invoke(this);
        }
    }

    private void Say()
    {
        _mark.Data = IsOpen ? OpenMark : ShutMark;
        ToolTip.SetTip(Heading, IsOpen ? $"Click to hide the {Title.ToLowerInvariant()}." : $"Click to show the {Title.ToLowerInvariant()}.");
    }
}
