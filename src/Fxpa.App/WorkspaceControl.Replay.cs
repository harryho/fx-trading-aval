using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Fxpa.Core.Session;

namespace Fxpa.App;

/// <summary>
/// The replay's controls: three buttons and the speed at the end of the
/// tool row, the Chart menu's Replay items, two keys, a cell of the
/// status bar and the clock that sends the replay its pulses. Every one
/// of them calls the editing surface, and the replay's state is read
/// from the session.
/// </summary>
public sealed partial class WorkspaceControl
{
    private const string PlayTip =
        "Play replay (F5): the history plays again bar by bar, as if live. It starts at the chart's right edge - "
        + "scroll the chart back first to choose where - or at the start of the last day when the chart shows the newest bar.";

    private const string PauseTip = "Pause replay (F5)";

    private readonly Button _replayPlay = new();
    private readonly Button _replayStep = new();
    private readonly Button _replayStop = new();
    private readonly ComboBox _replaySpeeds = new();
    private readonly MenuItem _replayPlayItem = new() { Header = "_Play", InputGesture = new KeyGesture(Key.F5) };
    private readonly MenuItem _replayStepItem = new() { Header = "_Step one bar", InputGesture = new KeyGesture(Key.F6) };
    private readonly MenuItem _replayRestartItem = new() { Header = "_Restart" };
    private readonly MenuItem _replayStopItem = new() { Header = "S_top" };
    private readonly Dictionary<int, MenuItem> _speedItems = new();
    private readonly TextBlock _replayStatus = new();
    private readonly DispatcherTimer _replayTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(1000d / SessionReplay.PulsesPerSecond),
    };

    private bool? _playFace;

    /// <summary>Plays the replay, and pauses it while it is playing.</summary>
    public Button ReplayPlayButton => _replayPlay;

    public Button ReplayStepButton => _replayStep;

    public Button ReplayStopButton => _replayStop;

    public ComboBox ReplaySpeedChooser => _replaySpeeds;

    /// <summary>The replay as the status bar says it, or nothing while none is under way.</summary>
    public string ReplayStatusText => _replayStatus.IsVisible ? _replayStatus.Text ?? string.Empty : string.Empty;

    /// <summary>Whether the clock that sends the pulses is running: it runs exactly while a replay plays.</summary>
    public bool ReplayTimerRunning => _replayTimer.IsEnabled;

    /// <summary>
    /// The time between two of the clock's pulses. The replay's speeds
    /// are true only at the quarter second it starts with; a harness
    /// that sends the pulses itself lengthens it, so the clock adds none
    /// of its own to the count.
    /// </summary>
    public TimeSpan ReplayPulsePeriod
    {
        get => _replayTimer.Interval;
        set => _replayTimer.Interval = value;
    }

    /// <summary>
    /// One pulse of the replay's clock, as the clock itself sends it
    /// four times a second; the answer is how many ticks it played.
    /// </summary>
    public int ReplayPulse() => _editor.PulseReplay();

    private void AddReplayTools(Panel row)
    {
        Dress(_replayPlay, ToolIcons.Play, PlayTip, solid: true);
        _replayPlay.Click += (_, _) => RunReplay(() => _editor.ToggleReplay());
        Dress(_replayStep, ToolIcons.Step, "Step one bar (F6): plays one bar and pauses.", solid: true);
        _replayStep.Click += (_, _) => RunReplay(() => _editor.StepReplay());
        Dress(_replayStop, ToolIcons.Stop, "Stop replay: closes the open orders at the last price and shows the whole history again, where the replay stood.", solid: true);
        _replayStop.Click += (_, _) => RunReplay(_editor.StopReplay);

        _replaySpeeds.ItemsSource = SessionReplay.Speeds;
        _replaySpeeds.ItemTemplate = new FuncDataTemplate<int>(
            (speed, _) => new TextBlock { Text = SessionReplay.SpeedLabel(speed) });
        _replaySpeeds.Width = Chrome.Em(7);
        _replaySpeeds.Margin = new Thickness(Chrome.Em(0.3), 0, 0, 0);
        _replaySpeeds.VerticalAlignment = VerticalAlignment.Center;
        _replaySpeeds.SelectionChanged += (_, _) =>
        {
            if (_replaySpeeds.SelectedItem is int speed && _editor.Session?.Replay.Speed != speed)
            {
                _editor.ChooseReplaySpeed(speed);
            }
        };
        ToolTip.SetTip(_replaySpeeds, "Replay speed");

        row.Children.Add(Chrome.Separator());
        row.Children.Add(_replayPlay);
        row.Children.Add(_replayStep);
        row.Children.Add(_replayStop);
        row.Children.Add(_replaySpeeds);

        _replayTimer.Tick += (_, _) => ReplayPulse();
        _editor.ReplayChanged += _ => OnReplayChanged();
    }

    private MenuItem BuildReplayMenu()
    {
        _replayPlayItem.Click += (_, _) => RunReplay(() => _editor.ToggleReplay());
        _replayStepItem.Click += (_, _) => RunReplay(() => _editor.StepReplay());
        _replayRestartItem.Click += (_, _) => RunReplay(() => _editor.RestartReplay());
        _replayStopItem.Click += (_, _) => RunReplay(_editor.StopReplay);

        var replay = new MenuItem { Header = "_Replay" };
        replay.Items.Add(_replayPlayItem);
        replay.Items.Add(_replayStepItem);
        replay.Items.Add(_replayRestartItem);
        replay.Items.Add(_replayStopItem);
        replay.Items.Add(new Separator());

        // The speeds are items of this submenu and not a submenu of
        // their own: a submenu inside a submenu closes under a pointer
        // that clicks through to it and then rests on an item.
        foreach (int offered in SessionReplay.Speeds)
        {
            var item = new MenuItem { Header = SessionReplay.SpeedLabel(offered), ToggleType = MenuItemToggleType.CheckBox };
            item.Click += (_, _) => _editor.ChooseReplaySpeed(offered);
            _speedItems.Add(offered, item);
            replay.Items.Add(item);
        }

        return replay;
    }

    private void RunReplay(Action command)
    {
        command();

        // The chart's keys go on working after a click on a button.
        _chart.Focus();
    }

    /// <summary>
    /// What follows a replay four times a second: the bar count, the
    /// replay's own controls, the watchlist's prices and the orders,
    /// whose results move with the price. The chart follows the
    /// session's own announcement.
    /// </summary>
    private void OnReplayChanged()
    {
        if (_editor.Session is { } session)
        {
            WriteSummary(session.Snapshot());
        }

        SyncReplay();
        SyncTrading();
        _watchlist.SetRows(_editor.Watchlist);
    }

    private void SyncReplay()
    {
        AnalysisSession? session = _editor.Session;
        SessionReplay? replay = session?.Replay;
        bool bars = session is { Bars.Count: > 0 };
        bool playing = replay is { IsPlaying: true };
        bool active = replay is { IsActive: true };
        bool more = bars && replay is not { AtEnd: true };

        if (_playFace != playing)
        {
            _playFace = playing;
            _replayPlay.Content = ToolIcons.For(_replayPlay, playing ? ToolIcons.Pause : ToolIcons.Play, solid: true);
            ToolTip.SetTip(_replayPlay, playing ? PauseTip : PlayTip);
            _replayPlayItem.Header = playing ? "_Pause" : "_Play";
        }

        _replayPlay.IsEnabled = more;
        _replayPlayItem.IsEnabled = more;
        _replayStep.IsEnabled = more;
        _replayStepItem.IsEnabled = more;
        _replayStop.IsEnabled = active;
        _replayStopItem.IsEnabled = active;
        _replayRestartItem.IsEnabled = active;
        _replaySpeeds.IsEnabled = bars;

        int speed = replay?.Speed ?? SessionReplay.Speeds[0];
        if (_replaySpeeds.SelectedItem is not int chosen || chosen != speed)
        {
            _replaySpeeds.SelectedItem = speed;
        }

        foreach (KeyValuePair<int, MenuItem> item in _speedItems)
        {
            item.Value.IsChecked = item.Key == speed;
        }

        _replayStatus.IsVisible = active;
        _replayStatus.Text = replay?.Status ?? string.Empty;

        if (playing != _replayTimer.IsEnabled)
        {
            if (playing)
            {
                _replayTimer.Start();
            }
            else
            {
                _replayTimer.Stop();
            }
        }
    }
}
