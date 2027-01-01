using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The open charts as the workspace holds them, with no window: a tab a
/// symbol, the symbol box charting another symbol in the tab shown, the
/// next and the one before round the strip, and a close that never takes
/// the last chart and keeps what a closed chart held for the run.
/// </summary>
public class ChartTabsTests
{
    private static WorkspaceEditor Editor()
    {
        AppConst.InitAppSettings();
        return new WorkspaceEditor(SessionCatalogue.Default());
    }

    [Fact]
    public void A_chart_opened_takes_a_tab_after_the_others_and_one_already_open_is_shown_in_its_own()
    {
        WorkspaceEditor editor = Editor();
        editor.Bind(Symbol.GBPUSD);
        Assert.Equal(new[] { Symbol.GBPUSD }, editor.Tabs);
        Assert.Equal(0, editor.ActiveTab);
        Assert.False(editor.CanCloseTab);

        AnalysisSession euro = editor.OpenTab(Symbol.EURUSD);
        Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, editor.Tabs);
        Assert.Equal(1, editor.ActiveTab);
        Assert.Same(euro, editor.Session);
        Assert.True(editor.CanCloseTab);

        editor.OpenTab(Symbol.GBPUSD);
        Assert.Equal(new[] { Symbol.GBPUSD, Symbol.EURUSD }, editor.Tabs);
        Assert.Equal(0, editor.ActiveTab);
        Assert.Equal(Symbol.GBPUSD, editor.Session!.Symbol);
    }

    [Fact]
    public void The_symbol_box_charts_another_symbol_in_the_tab_shown_and_one_with_a_tab_of_its_own_there()
    {
        WorkspaceEditor editor = Editor();
        editor.Bind(Symbol.GBPUSD);
        editor.OpenTab(Symbol.EURUSD);
        editor.ShowTab(0);

        editor.Bind(Symbol.USDCHF);
        Assert.Equal(new[] { Symbol.USDCHF, Symbol.EURUSD }, editor.Tabs);
        Assert.Equal(0, editor.ActiveTab);

        editor.Bind(Symbol.EURUSD);
        Assert.Equal(new[] { Symbol.USDCHF, Symbol.EURUSD }, editor.Tabs);
        Assert.Equal(1, editor.ActiveTab);
    }

    [Fact]
    public void The_next_tab_and_the_one_before_go_round_the_strip()
    {
        WorkspaceEditor editor = Editor();
        editor.Bind(Symbol.GBPUSD);
        editor.OpenTab(Symbol.EURUSD);
        editor.OpenTab(Symbol.USDJPY);

        editor.ShowNextTab(1);
        Assert.Equal(Symbol.GBPUSD, editor.Session!.Symbol);
        editor.ShowNextTab(-1);
        Assert.Equal(Symbol.USDJPY, editor.Session!.Symbol);
        editor.ShowNextTab(-1);
        Assert.Equal(Symbol.EURUSD, editor.Session!.Symbol);
    }

    [Fact]
    public void A_close_never_takes_the_last_chart_and_the_chart_shown_closed_gives_way_to_its_right_or_else_its_left()
    {
        WorkspaceEditor editor = Editor();
        editor.Bind(Symbol.GBPUSD);
        Assert.False(editor.CloseTab(0));
        Assert.Equal(new[] { Symbol.GBPUSD }, editor.Tabs);

        editor.OpenTab(Symbol.EURUSD);
        editor.OpenTab(Symbol.USDJPY);
        editor.ShowTab(1);

        Assert.True(editor.CloseTab(1));
        Assert.Equal(new[] { Symbol.GBPUSD, Symbol.USDJPY }, editor.Tabs);
        Assert.Equal(Symbol.USDJPY, editor.Session!.Symbol);

        Assert.True(editor.CloseTab(1));
        Assert.Equal(Symbol.GBPUSD, editor.Session!.Symbol);
        Assert.False(editor.CanCloseTab);

        // A tab not shown closes and leaves the chart shown alone.
        editor.OpenTab(Symbol.EURUSD);
        editor.OpenTab(Symbol.USDJPY);
        editor.ShowTab(0);
        Assert.True(editor.CloseTab(1));
        Assert.Equal(Symbol.GBPUSD, editor.Session!.Symbol);
        Assert.Equal(new[] { Symbol.GBPUSD, Symbol.USDJPY }, editor.Tabs);
        Assert.Equal(0, editor.ActiveTab);
    }

    [Fact]
    public void A_chart_closed_keeps_its_indicators_its_drawings_and_its_period_for_the_run_and_its_replay_is_paused()
    {
        WorkspaceEditor editor = Editor();
        editor.Bind(Symbol.GBPUSD);
        AnalysisSession euro = editor.OpenTab(Symbol.EURUSD);
        euro.LoadBars(DrawingFixture.MinuteBars(120));
        euro.View.PlotArea = DrawingFixture.Plot;
        euro.View.DisplayLimit = new RectF(0f, 1.0f, 800f, 0.4f);
        DrawingFixture.Build(euro, DrawingKind.HorizontalLine, DrawingFixture.Pixel(10f, 1.2f));
        editor.ChoosePeriod(Interval.MIN5);
        editor.Add(IndicatorPicker.Create("Rsi"));
        Assert.True(euro.Replay.Play());

        Assert.True(editor.CloseTab(1));
        Assert.False(euro.Replay.IsPlaying);

        Assert.Same(euro, editor.OpenTab(Symbol.EURUSD));
        Assert.Equal(Interval.MIN5, euro.Period);
        Assert.Single(euro.Indicators);
        Assert.Equal(1, euro.Drawings.Count);
        Assert.Equal("EURUSD · M5", editor.TabTitle(1));
    }

    [Fact]
    public void A_tabs_title_is_its_symbol_and_the_period_its_chart_shows()
    {
        WorkspaceEditor editor = Editor();
        editor.Bind(Symbol.GBPUSD);
        Assert.Equal("GBPUSD · M1", editor.TabTitle(0));
        editor.ChoosePeriod(Interval.MIN60);
        Assert.Equal("GBPUSD · H1", editor.TabTitle(0));
    }
}
