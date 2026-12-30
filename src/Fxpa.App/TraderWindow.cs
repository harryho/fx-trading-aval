using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Fxpa.Core.Settings;

namespace Fxpa.App;

/// <summary>
/// The trader's window. On a first run it opens maximised, as the
/// source's main form does, and centred when restored; after that it
/// opens where it was closed. It cannot be made smaller than the tool
/// row and the chart can be read in. Given a settings store, it writes
/// the workspace's choices and its own placement there as it closes.
/// </summary>
public sealed class TraderWindow : Window
{
    public const double RestoredWidth = WindowPlacement.RestoredWidth;
    public const double RestoredHeight = WindowPlacement.RestoredHeight;
    public const double SmallestWidth = WindowPlacement.SmallestWidth;
    public const double SmallestHeight = WindowPlacement.SmallestHeight;

    private readonly WorkspaceControl _workspace;
    private readonly SettingsStore? _store;
    private WorkspaceSettings _settings;
    private Size _restoredSize;
    private PixelPoint? _restoredPlace;
    private Size? _sizeSeen;
    private PixelPoint? _placeSeen;
    private bool _keepOwed;

    public TraderWindow(WorkspaceControl workspace)
        : this(workspace, null, new WorkspaceSettings())
    {
    }

    public TraderWindow(WorkspaceControl workspace, SettingsStore? store, WorkspaceSettings settings)
    {
        _workspace = workspace;
        _store = store;
        _settings = settings;

        if (store is not null)
        {
            workspace.HostFacts.Add(new KeyValuePair<string, string>("settings file", store.FilePath));
            foreach (string note in store.Notes)
            {
                workspace.HostFacts.Add(new KeyValuePair<string, string>("settings", note));
            }
        }

        Title = "FXPA";
        MinWidth = SmallestWidth;
        MinHeight = SmallestHeight;
        Content = workspace;

        WindowPlacement placement = settings.Window.OnScreens(ScreenAreas());
        Width = placement.Width;
        Height = placement.Height;
        _restoredSize = new Size(placement.Width, placement.Height);
        if (placement.X is { } x && placement.Y is { } y)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(x, y);
            _restoredPlace = Position;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        WindowState = placement.Maximised ? WindowState.Maximized : WindowState.Normal;

        // A maximised window's size and place are the screen's, and a
        // minimised one's place is nowhere, so the ones it goes back to
        // are kept as they change. A backend may report the new size
        // and place before the new state, so they are kept a turn
        // later, when the state they came with is known.
        Resized += (_, e) =>
        {
            _sizeSeen = e.ClientSize;
            KeepLater();
        };
        PositionChanged += (_, e) =>
        {
            _placeSeen = e.Point;
            KeepLater();
        };
        Closing += (_, _) => SaveFailure = Save();
    }

    /// <summary>What the last save could not do, in the trader's words; nothing after a clean one.</summary>
    public string? SaveFailure { get; private set; }

    /// <summary>What the last save left out or left alone, and why, in the trader's words.</summary>
    public IReadOnlyList<string> SaveNotes { get; private set; } = Array.Empty<string>();

    /// <summary>Where the window stands: its state, and the size and the place it has when restored.</summary>
    public WindowPlacement Placement
        => new(
            WindowState == WindowState.Maximized,
            (int)Math.Round(_restoredSize.Width),
            (int)Math.Round(_restoredSize.Height),
            _restoredPlace?.X,
            _restoredPlace?.Y);

    public WorkspaceSettings Remembered => _workspace.Remembered(_settings) with { Window = Placement };

    private void KeepLater()
    {
        if (!_keepOwed)
        {
            _keepOwed = true;
            Dispatcher.UIThread.Post(Keep);
        }
    }

    private void Keep()
    {
        _keepOwed = false;
        if (WindowState == WindowState.Normal)
        {
            _restoredSize = _sizeSeen ?? _restoredSize;
            _restoredPlace = _placeSeen ?? _restoredPlace;
        }

        _sizeSeen = null;
        _placeSeen = null;
    }

    private string? Save()
    {
        // A size or a place still waiting for its turn is the window's own by now.
        Keep();
        var notes = new List<string>();
        _settings = _workspace.Remembered(_settings, out string? lots) with { Window = Placement };
        if (lots is not null)
        {
            notes.Add(lots);
        }

        string? failure = _store?.Save(_settings);
        if (_store is { LeftANewerFile: true })
        {
            notes.Add($"The settings were not saved: {_store.FilePath} was written by a newer FXPA and is left as it is.");
        }

        SaveNotes = notes;
        return failure;
    }

    private List<ScreenArea> ScreenAreas()
    {
        var areas = new List<ScreenArea>();
        if (Screens is { } screens)
        {
            foreach (Screen screen in screens.All)
            {
                PixelRect area = screen.WorkingArea;
                areas.Add(new ScreenArea(area.X, area.Y, area.Width, area.Height, screen.Scaling));
            }
        }

        return areas;
    }
}
