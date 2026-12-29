using System;
using System.Collections.Generic;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The watchlist's prices: a session that holds bars shows its bid and
/// its ask, a session with none shows nothing, and a replay's last move
/// rides the row as the watchlist's own glyph - nought for a rise and
/// one for a fall.
/// </summary>
public class WatchlistPriceTests
{
    private static AnalysisSession Loaded()
    {
        AppConst.InitAppSettings();
        var start = new DateTime(2010, 12, 30, 9, 0, 0);
        var session = new AnalysisSession(Symbol.GBPUSD);
        session.LoadBars(new List<Bar>
        {
            new(start, 1.5000, 1.5000, 1.5000, 1.5000, 0d),
            new(start.AddMinutes(1), 1.5000, 1.5010, 1.4990, 1.5005, 0d),
        });
        return session;
    }

    [Fact]
    public void A_session_with_bars_shows_its_bid_and_ask_and_one_without_shows_nothing()
    {
        IReadOnlyList<PanelRow> rows = new WatchlistModel().Rows(
            new[] { Loaded(), new AnalysisSession(Symbol.USDJPY) });

        Assert.Equal(new[] { "GBPUSD", "1.5005", "1.5007", "" }, rows[0].Cells);
        Assert.Equal(new[] { "USDJPY", "", "", "" }, rows[1].Cells);
        Assert.All(rows, row => Assert.True(row.Glyph < 0));
        Assert.All(rows, row => Assert.False(row.Loss));
    }

    [Fact]
    public void A_replays_last_move_rides_the_row_nought_for_a_rise_and_one_for_a_fall()
    {
        AnalysisSession session = Loaded();
        var model = new WatchlistModel();
        session.Replay.Play();
        Assert.Equal(new[] { "GBPUSD", "1.5000", "1.5002", "" }, model.Rows(new[] { session })[0].Cells);
        Assert.Equal(-1, model.Rows(new[] { session })[0].Glyph);

        var seen = new List<(string Bid, int Glyph)>();
        while (session.Replay.Pulse() > 0)
        {
            PanelRow row = model.Rows(new[] { session })[0];
            seen.Add((row.Cells[1], row.Glyph));
        }

        Assert.Equal(
            new[] { ("1.5000", -1), ("1.4990", 1), ("1.5010", 0), ("1.5005", 1) },
            seen);
    }

    [Fact]
    public void The_editor_prices_its_catalogues_sessions_and_pauses_the_replay_it_leaves()
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(new SessionCatalogue(new[] { Symbol.GBPUSD, Symbol.USDJPY }));
        AnalysisSession session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(DrawingFixture.BundledBars());
        int announced = 0;
        editor.ReplayChanged += _ => announced++;

        Assert.Equal(new[] { "GBPUSD", "1.5592", "1.5594", "" }, editor.Watchlist[0].Cells);
        Assert.Equal(new[] { "USDJPY", "", "", "" }, editor.Watchlist[1].Cells);

        // Play, and a second press pauses.
        Assert.True(editor.ToggleReplay());
        Assert.True(session.Replay.IsPlaying);
        Assert.Equal(1, editor.PulseReplay());
        Assert.False(editor.ToggleReplay());
        Assert.False(session.Replay.IsPlaying);
        Assert.Equal(3, announced);

        Assert.True(editor.StepReplay());
        Assert.True(editor.ChooseReplaySpeed(30));
        Assert.Equal(30, session.Replay.Speed);
        Assert.True(editor.RestartReplay());
        Assert.Equal(2640, session.Bars.Count);

        // Another symbol on the chart: the replay left behind is paused,
        // and the pulse belongs to the session now bound.
        editor.ToggleReplay();
        editor.Bind(Symbol.USDJPY);
        Assert.False(session.Replay.IsPlaying);
        Assert.True(session.Replay.IsActive);
        Assert.Equal(0, editor.PulseReplay());
        Assert.False(editor.ToggleReplay());
        Assert.False(editor.StepReplay());

        editor.Bind(Symbol.GBPUSD);
        editor.StopReplay();
        Assert.False(session.Replay.IsActive);
        Assert.Equal(3300, session.Bars.Count);
    }
}
