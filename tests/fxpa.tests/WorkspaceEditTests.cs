using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using TicTacTec.TA.Library;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The workspace's editing surfaces: the session chooser, the period
/// chooser and the property editor. Every write they make reaches the
/// session model through the model's own path, and the editor acts on the
/// selected indicator rather than on the first one.
/// </summary>
public class WorkspaceEditTests
{
    private static List<Bar> MinuteBars(int count)
    {
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        var bars = new List<Bar>(count);
        for (int i = 0; i < count; i++)
        {
            double open = 1.1000d + i * 0.0010d;
            bars.Add(new Bar(start.AddMinutes(i), open, open + 0.0005d, open - 0.0005d, open + 0.0002d, 0d));
        }

        return bars;
    }

    private static WorkspaceEditor Editor(out AnalysisSession session)
    {
        AppConst.InitAppSettings();
        var editor = new WorkspaceEditor(SessionCatalogue.Default());
        session = editor.Bind(Symbol.GBPUSD);
        session.LoadBars(MinuteBars(120));
        return editor;
    }

    private static IndicatorProperty Property(SessionIndicator indicator, string label)
        => indicator.Properties.Single(property => property.Label == label);

    [Fact]
    public void The_session_chooser_offers_one_session_per_data_bearing_symbol()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var catalogue = SessionCatalogue.Default();
            var editor = new WorkspaceEditor(catalogue);

            Assert.Equal(catalogue.Sessions.Count, editor.Symbols.Count);
            Assert.Equal(12, editor.Symbols.Count);
            Assert.DoesNotContain(Symbol.UNKNOWN, editor.Symbols);
        });
    }

    [Fact]
    public void The_session_chooser_binds_the_catalogues_session_for_the_symbol()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            var catalogue = SessionCatalogue.Default();
            var editor = new WorkspaceEditor(catalogue);

            AnalysisSession bound = editor.Bind(Symbol.GBPUSD);

            Assert.Same(catalogue.For(Symbol.GBPUSD), bound);
            Assert.Same(bound, editor.Session);

            // A switch shows the other session and nothing of this one, and the
            // session the trader left is still there, as it was.
            bound.AddIndicator(new CatalogueIndicator(IndicatorCatalog.Get("Sma")));
            AnalysisSession other = editor.Bind(Symbol.EURUSD);

            Assert.Same(catalogue.For(Symbol.EURUSD), other);
            Assert.Single(bound.Indicators);
            Assert.Empty(other.Indicators);
            Assert.Same(bound, editor.Bind(Symbol.GBPUSD));
        });
    }

    [Fact]
    public void The_period_chooser_offers_the_eight_intervals()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            Assert.Equal(8, WorkspaceEditor.Periods.Count);
            Assert.Equal(Enum.GetValues<Interval>(), WorkspaceEditor.Periods);
        });
    }

    [Fact]
    public void The_period_chooser_re_buckets_the_bars_and_announces_the_change()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);
            var announced = new List<Interval>();
            session.PeriodChanged += (_, interval) => announced.Add(interval);

            editor.ChoosePeriod(Interval.MIN15);

            Assert.Equal(Interval.MIN15, session.Period);
            Assert.Equal(Interval.MIN15, editor.Period);
            Assert.Equal(8, session.Bars.Count);
            Assert.Equal(new[] { Interval.MIN15 }, announced);
        });
    }

    [Fact]
    public void A_period_change_recomputes_the_indicators_over_the_re_bucketed_bars()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);
            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            SessionIndicator movingAverage = session.Indicators[0];

            double[] before = movingAverage.Outputs[0].Values.ToArray();

            editor.ChoosePeriod(Interval.MIN5);

            double[] after = movingAverage.Outputs[0].Values.ToArray();

            // The bars re-bucketed ...
            Assert.Equal(24, session.Bars.Count);

            // ... and the indicator was recomputed over them: its values are
            // the fresh ones over the new bars, not the ones the old bars
            // produced.
            Assert.Equal(24, after.Length);
            Assert.False(before.SequenceEqual(after));
            Assert.False(double.IsNaN(after[after.Length - 1]));

            // The values are exactly a fresh recompute's values.
            movingAverage.Recompute();
            Assert.True(after.SequenceEqual(movingAverage.Outputs[0].Values));
        });
    }

    [Fact]
    public void The_property_editor_offers_the_selected_indicators_properties()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out _);

            Assert.Empty(editor.Properties);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));

            Assert.Equal(3, editor.Properties.Count);
            Assert.Equal(IndicatorPropertyKind.Number, editor.Properties[0].Kind);
            Assert.Equal(IndicatorPropertyKind.MovingAverageType, editor.Properties[1].Kind);
            Assert.Equal(IndicatorPropertyKind.Colour, editor.Properties[2].Kind);

            // The moving-average type offers its own values as the choices.
            Assert.NotEmpty(editor.Properties[1].Choices);
        });
    }

    [Fact]
    public void The_editor_acts_on_the_selected_indicator_and_not_the_first()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("Sma")));

            Assert.Equal(1, editor.SelectedIndex);
            Assert.Same(session.Indicators[1], editor.Selected);

            double[] firstBefore = session.Indicators[0].Outputs[0].Values.ToArray();
            editor.WriteProperty(0, 20);
            double[] firstAfter = session.Indicators[0].Outputs[0].Values.ToArray();

            // The selected indicator took the edit; the first one did not.
            Assert.Equal(20, session.Indicators[1].Properties[0].Value);
            Assert.Equal(14, session.Indicators[0].Properties[0].Value);
            Assert.True(firstBefore.SequenceEqual(firstAfter));
        });
    }

    [Fact]
    public void A_period_edit_changes_the_values()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            SessionIndicator movingAverage = session.Indicators[0];

            double[] before = movingAverage.Outputs[0].Values.ToArray();
            editor.WriteProperty(0, 20);
            double[] after = movingAverage.Outputs[0].Values.ToArray();

            Assert.False(before.SequenceEqual(after));
            Assert.Equal(20, Property(movingAverage, "Parameter 1").Value);
        });
    }

    [Fact]
    public void A_moving_average_type_edit_changes_the_values()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            SessionIndicator movingAverage = session.Indicators[0];

            double[] before = movingAverage.Outputs[0].Values.ToArray();
            editor.WriteProperty(1, Core.MAType.Ema);
            double[] after = movingAverage.Outputs[0].Values.ToArray();

            Assert.False(before.SequenceEqual(after));
            Assert.Equal(Core.MAType.Ema, Property(movingAverage, "MAType").Value);
        });
    }

    [Fact]
    public void A_colour_edit_changes_the_colour_and_not_the_values()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            SessionIndicator movingAverage = session.Indicators[0];

            double[] before = movingAverage.Outputs[0].Values.ToArray();
            editor.WriteProperty(2, "#123456");
            double[] after = movingAverage.Outputs[0].Values.ToArray();

            Assert.Equal("#123456", movingAverage.Outputs[0].Colour);
            Assert.True(before.SequenceEqual(after));
        });
    }

    [Fact]
    public void A_malformed_colour_is_not_written()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            SessionIndicator movingAverage = session.Indicators[0];

            editor.WriteProperty(2, "#12");

            // The painter cannot read a broken colour, so the surface refuses it.
            Assert.Equal(
                OverlayColours.For(movingAverage.Outputs[0].Identity),
                movingAverage.Outputs[0].Colour);
        });
    }

    [Fact]
    public void The_edited_colour_reaches_the_pixels()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            editor.WriteProperty(2, "#FF00FF");

            SessionBinding binding = session.Bind(640);
            var options = new RenderOptions
            {
                Width = 1024,
                Height = 640,
                FirstBar = 0,
                BarCount = binding.Bars.Count,
                Overlays = binding.Overlays,
                Panes = binding.Panes,
            };

            using SKBitmap bitmap = HeadlessChartRenderer.Render(binding.Bars, options);

            var edited = new SKColor(0xFF, 0x00, 0xFF);
            int painted = 0;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y) == edited)
                    {
                        painted++;
                    }
                }
            }

            Assert.True(painted > 0, "the edited colour never reached the pixels");
        });
    }

    [Fact]
    public void The_removal_takes_the_selected_indicator_away()
    {
        HeadlessPlatform.Ensure();

        HeadlessPlatform.Run(() =>
        {
            WorkspaceEditor editor = Editor(out AnalysisSession session);

            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("MovingAverage")));
            editor.Add(new CatalogueIndicator(IndicatorCatalog.Get("Sma")));
            SessionIndicator first = session.Indicators[0];

            Assert.Equal(2, session.Indicators.Count);
            Assert.True(editor.RemoveSelected());

            Assert.Single(session.Indicators);
            Assert.Same(first, session.Indicators[0]);
            Assert.Equal(-1, editor.SelectedIndex);
            Assert.Null(editor.Selected);
            Assert.Empty(editor.Properties);
        });
    }
}
