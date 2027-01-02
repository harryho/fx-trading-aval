using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Drawings;
using SkiaSharp;

namespace Fxpa.Render;

/// <summary>
/// Renders the chart surface to an SkiaSharp bitmap with no display
/// attached. Every coordinate comes from the core's drawing model; this
/// class owns the colours, the strokes and the text, and no arithmetic of
/// its own.
/// </summary>
public static class HeadlessChartRenderer
{
    private static readonly SKColor Volume = new(0xDC, 0xDC, 0xDC);

    // The selected look is the source's own: a light grey square on a
    // control point, red on one the pointer landed on, and a red rule
    // under a text.
    private static readonly SKColor Handle = new(0xD3, 0xD3, 0xD3);
    private static readonly SKColor HitHandle = SKColors.Red;

    // A drawing's text stands on a dark plate, so it can be read over the
    // candles and on every scheme.
    private static readonly SKColor TextPlate = new(0x00, 0x00, 0x00, 0x99);
    public const float TextPlateMargin = 3f;

    // How much of the plot's own colour stands behind a pane's title.
    private const byte TitlePlateAlpha = 0xB0;

    /// <summary>
    /// The colour an overlay series is drawn in. The derivation lives in
    /// the core, so the core's session and this painter agree on it.
    /// </summary>
    public static SKColor OverlayColour(string overlayName) => Colour(OverlayColours.For(overlayName));

    /// <summary>
    /// The on-screen size of a string in the drawings' font. The session's
    /// hit rule is given this measurement, so a text is selected exactly
    /// where it is painted.
    /// </summary>
    public static TextExtent MeasureDrawingText(string text)
    {
        using var font = new SKFont(SKTypeface.Default, DrawingText.FontSize);
        return new TextExtent(font.MeasureText(text), font.Metrics.Descent - font.Metrics.Ascent);
    }

    public static SKBitmap Render(IReadOnlyList<Bar> bars, RenderOptions options)
    {
        var bitmap = new SKBitmap(options.Width, options.Height);
        using var canvas = new SKCanvas(bitmap);
        Render(canvas, bars, options);
        return bitmap;
    }

    /// <summary>
    /// Paints the chart: what stays while the pointer moves, and over it
    /// what follows the pointer. A window that keeps the first part
    /// between two moves of the pointer draws these same two parts.
    /// </summary>
    public static ChartSurface Render(SKCanvas canvas, IReadOnlyList<Bar> bars, RenderOptions options)
        => RenderPointer(canvas, RenderStill(canvas, bars, options), bars, options);

    /// <summary>
    /// Paints what stays while the pointer moves: the panes with their
    /// grids, axes, series, drawings and order marks, and the bars
    /// between them. The price pane's times, the titles and the
    /// crosshair are not in it; the surface it answers with is the
    /// geometry they are placed on.
    /// </summary>
    public static ChartSurface RenderStill(SKCanvas canvas, IReadOnlyList<Bar> bars, RenderOptions options)
    {
        SchemePalette palette = options.Palette;

        // The series fill is the area around the plot area. It is a
        // gradient where the scheme carries one.
        if (options.Fills.Series == FillForm.VerticalGradient)
        {
            using SKShader seriesShader = SKShader.CreateLinearGradient(
                new SKPoint(0f, 0f),
                new SKPoint(0f, options.Height),
                new[] { Colour(palette.SeriesFill), SecondStop(Colour(palette.SeriesFill)) },
                null,
                SKShaderTileMode.Clamp);

            using var seriesPaint = new SKPaint { Shader = seriesShader, IsAntialias = false, Style = SKPaintStyle.Fill };
            canvas.DrawRect(new SKRect(0f, 0f, options.Width, options.Height), seriesPaint);
        }
        else
        {
            canvas.Clear(Colour(palette.SeriesFill));
        }

        using var font = new SKFont(SKTypeface.Default, options.FontSize);
        using var titleFont = new SKFont(SKTypeface.Default, PaneTitles.FontSize);
        int sampleWidth = (int)Math.Ceiling(font.MeasureText(AxisLayout.SampleString));

        var request = new ChartSurfaceRequest
        {
            Bars = bars,
            FirstBar = options.FirstBar,
            BarCount = options.BarCount,
            OriginIndex = options.FirstBar,
            PixelWidth = options.Width,
            PixelHeight = options.Height,
            SubPaneHeight = options.SubPaneHeight,
            MeasuredSampleWidth = sampleWidth,
            ShowAxisLabels = true,
            Overlays = options.Overlays,
            Panes = options.Panes,
            ViewZoom = options.ViewZoom,
            ViewPan = options.ViewPan,
            ViewZoomY = options.ViewZoomY,
            ViewPanY = options.ViewPanY,
            Drawings = options.Drawings,
            OrderMarks = options.OrderMarks,
            MeasureDrawingText = MeasureDrawingText,
            Titles = options.Titles,
            MeasureTitleText = text => titleFont.MeasureText(text),
            SplitterHeight = options.SplitterHeight,
        };

        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));

        // The item metrics are the request's, not the pane model's defaults:
        // the panes' series are drawn with this pitch.
        chart.MainPane.ItemWidth = options.BarWidth;
        chart.MainPane.ItemMargin = options.ItemMargin;

        ChartSurface surface = new ChartSurfaceBuilder(chart).Build(request);

        // The plot area carries the scheme's background; the surface's own
        // fill is under it.
        PixelRect plot = surface.Panes[0].PlotArea;
        using var backgroundPaint = new SKPaint
        {
            Color = Colour(palette.BackgroundFill),
            IsAntialias = false,
            Style = SKPaintStyle.Fill,
        };

        using SKShader? backgroundShader = options.Fills.Background == FillForm.VerticalGradient
            ? SKShader.CreateLinearGradient(
                new SKPoint(0f, plot.Y),
                new SKPoint(0f, plot.Bottom),
                new[] { Colour(palette.BackgroundFill), SecondStop(Colour(palette.BackgroundFill)) },
                null,
                SKShaderTileMode.Clamp)
            : null;

        if (backgroundShader is not null)
        {
            backgroundPaint.Shader = backgroundShader;
        }

        canvas.DrawRect(new SKRect(plot.X, plot.Y, plot.Right, plot.Bottom), backgroundPaint);

        using var gridPaint = new SKPaint
        {
            Color = Colour(palette.GridColour),
            StrokeWidth = 1f,
            IsAntialias = false,
            Style = SKPaintStyle.Stroke,
            PathEffect = SKPathEffect.CreateDash(new float[] { 3f, 3f }, 0f),
        };

        // The source's series draw their bars with their own pens, so
        // no scheme role reaches a candle: only whether the plot is a
        // dark one or a light one does. A candle is one colour, its
        // body's fill the same as its outline and its shadows. The
        // source fills every body with one green brush, which gives a
        // rising candle too narrow for an outline the fall's body.
        SKColor rising = Colour(DirectionColours.OnPlot(DirectionColours.Up, palette.BackgroundFill));
        SKColor falling = Colour(DirectionColours.OnPlot(DirectionColours.Down, palette.BackgroundFill));
        using var risingPaint = new SKPaint { Color = rising, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var fallingPaint = new SKPaint { Color = falling, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var risingFill = new SKPaint { Color = rising, IsAntialias = false, Style = SKPaintStyle.Fill };
        using var fallingFill = new SKPaint { Color = falling, IsAntialias = false, Style = SKPaintStyle.Fill };
        using var volumePaint = new SKPaint { Color = Volume, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var labelPaint = new SKPaint { Color = Colour(palette.AxisLabelColour), IsAntialias = true };

        int overlayIndex = -1;
        foreach (PaneSurface pane in surface.Panes)
        {
            overlayIndex++;
            DrawGrid(canvas, pane, gridPaint);
            DrawAxis(canvas, pane, font, labelPaint);
            DrawDrawings(canvas, pane, underSeries: true);
            DrawSeries(canvas, pane, risingPaint, fallingPaint, risingFill, fallingFill, volumePaint);
            DrawOverlay(canvas, pane, overlayIndex, labelPaint);
            DrawDrawings(canvas, pane, underSeries: false);
            DrawOrderMarks(canvas, pane, palette.BackgroundFill);
        }

        // After every pane, so that nothing a pane draws at its edge runs over a bar.
        foreach (PaneSurface pane in surface.Panes)
        {
            DrawSplitter(canvas, pane);
        }

        return surface;
    }

    /// <summary>
    /// Paints what follows the pointer, over the still part and on its
    /// geometry: the price pane's times, which give way to the time's
    /// tag, each pane's title, which reads the pointed bar, and the
    /// crosshair. The surface it answers with carries the titles as
    /// they were fitted and the crosshair as it was drawn.
    /// </summary>
    public static ChartSurface RenderPointer(
        SKCanvas canvas, ChartSurface still, IReadOnlyList<Bar> bars, RenderOptions options)
    {
        SchemePalette palette = options.Palette;
        using var font = new SKFont(SKTypeface.Default, options.FontSize);
        using var titleFont = new SKFont(SKTypeface.Default, PaneTitles.FontSize);
        using var labelPaint = new SKPaint { Color = Colour(palette.AxisLabelColour), IsAntialias = true };

        // Before the times: the time's tag says which of them it stands on.
        CrosshairSurface? crosshair = options.CrosshairAt is { } pointer
            ? CrosshairLayout.Build(
                new CrosshairRequest(still, bars, options.BarWidth + options.ItemMargin, pointer)
                {
                    PriceFormat = options.PriceFormat,
                    AxisFontSize = options.FontSize,
                    Measure = MeasureText,
                })
            : null;

        // A box read for another bar than the crosshair's waits for the next pass.
        DataBoxSurface? box = crosshair is not null && options.DataBox is { } content && content.Bar == crosshair.Bar
            ? DataBoxLayout.Build(
                new DataBoxRequest(still, crosshair, content)
                {
                    LineHeight = titleFont.Metrics.Descent - titleFont.Metrics.Ascent,
                    Measure = text => titleFont.MeasureText(text),
                })
            : null;
        ChartSurface surface = ChartSurfaceBuilder.Retitled(
            still, box is null ? options.Titles : options.DataBox!.Titles, text => titleFont.MeasureText(text));

        for (int i = 0; i < surface.Panes.Count; i++)
        {
            DrawTimes(canvas, surface.Panes[i], font, labelPaint, i == 0 ? crosshair?.TimesLeftOut : null);
        }

        foreach (PaneSurface pane in surface.Panes)
        {
            DrawTitle(canvas, pane, palette);
        }

        if (crosshair is not null)
        {
            DrawCrosshair(canvas, crosshair, palette, options.FontSize);
            surface = surface with { Crosshair = crosshair };
        }

        if (box is not null)
        {
            if (box.Corner != DataBoxCorner.None)
            {
                DrawDataBox(canvas, box, palette, titleFont);
            }

            surface = surface with { DataBox = box };
        }

        return surface;
    }

    private static float MeasureText(string text, float size)
    {
        using var font = new SKFont(SKTypeface.Default, size);
        return font.MeasureText(text);
    }

    private static void DrawGrid(SKCanvas canvas, PaneSurface pane, SKPaint gridPaint)
    {
        foreach (GridLine line in pane.GridLines)
        {
            Pt from = DrawingSpace.ToPixels(pane.Transform, new Pt(line.X1, line.Y1));
            Pt to = DrawingSpace.ToPixels(pane.Transform, new Pt(line.X2, line.Y2));
            canvas.DrawLine(from.X, from.Y, to.X, to.Y, gridPaint);
        }
    }

    /// <summary>The axes' ticks and the price labels. The times are the pointer's part.</summary>
    private static void DrawAxis(SKCanvas canvas, PaneSurface pane, SKFont font, SKPaint labelPaint)
    {
        // The labels are placed with the string's top-left corner on the point;
        // Skia draws from the baseline and the ascent is negative, so the
        // baseline sits one ascent below the point - a text concern, and the
        // only offset the render layer adds.
        float ascent = font.Metrics.Ascent;

        foreach (XAxisTick tick in pane.XTicks)
        {
            canvas.DrawLine(tick.PixelX, pane.PlotArea.Bottom, tick.PixelX, tick.TickBottomY, labelPaint);
        }

        foreach (YAxisLabel label in pane.YLabels)
        {
            canvas.DrawLine(label.TickLeftX, label.LabelY, label.TickRightX, label.LabelY, labelPaint);
            canvas.DrawText(label.Text, label.LabelX, label.LabelY - ascent, SKTextAlign.Left, font, labelPaint);
        }
    }

    private static void DrawTimes(
        SKCanvas canvas, PaneSurface pane, SKFont font, SKPaint labelPaint, IReadOnlyList<int>? timesLeftOut)
    {
        if (!pane.ShowXLabels)
        {
            return;
        }

        float ascent = font.Metrics.Ascent;
        for (int i = 0; i < pane.XTicks.Count; i++)
        {
            XAxisTick tick = pane.XTicks[i];
            if (tick.Label.Length > 0
                && AxisLayout.TimeLabelFits(tick.PixelX, font.MeasureText(tick.Label), pane.PlotArea)
                && !LeftOut(timesLeftOut, i))
            {
                canvas.DrawText(tick.Label, tick.PixelX, tick.LabelY - ascent, SKTextAlign.Left, font, labelPaint);
            }
        }
    }

    private static bool LeftOut(IReadOnlyList<int>? timesLeftOut, int tick)
    {
        if (timesLeftOut is null)
        {
            return false;
        }

        foreach (int leftOut in timesLeftOut)
        {
            if (leftOut == tick)
            {
                return true;
            }
        }

        return false;
    }

    private static void DrawSeries(
        SKCanvas canvas,
        PaneSurface pane,
        SKPaint risingPaint,
        SKPaint fallingPaint,
        SKPaint risingFill,
        SKPaint fallingFill,
        SKPaint volumePaint)
    {
        canvas.Save();
        canvas.ClipRect(
            new SKRect(pane.PlotArea.X, pane.PlotArea.Y, pane.PlotArea.Right, pane.PlotArea.Bottom),
            SKClipOperation.Intersect,
            false);

        foreach (VolumeMark mark in pane.VolumeMarks)
        {
            Pt from = DrawingSpace.ToPixels(pane.Transform, new Pt(mark.X, mark.BottomPrice));
            Pt to = DrawingSpace.ToPixels(pane.Transform, new Pt(mark.X, mark.TopPrice));
            canvas.DrawLine(from.X, from.Y, to.X, to.Y, volumePaint);
        }

        foreach (CandleShape candle in pane.Candles)
        {
            bool rising = candle.Direction == BarDirection.Rising;
            SKPaint outline = rising ? risingPaint : fallingPaint;

            PixelRect body = DrawingSpace.ToPixels(
                pane.Transform,
                new RectF(candle.BodyLeft, candle.BodyAnchorPrice, candle.BodyWidth, candle.BodyHeight));
            var rect = new SKRect(body.X, body.Y, body.Right, body.Bottom);

            if (candle.FillsBody)
            {
                canvas.DrawRect(rect, rising ? risingFill : fallingFill);
            }

            if (candle.DrawsBodyOutline)
            {
                canvas.DrawRect(rect, outline);
            }

            Pt lowerFrom = DrawingSpace.ToPixels(pane.Transform, new Pt(candle.ShadowX, candle.LowerShadowFromPrice));
            Pt lowerTo = DrawingSpace.ToPixels(pane.Transform, new Pt(candle.ShadowX, candle.LowerShadowToPrice));
            canvas.DrawLine(lowerFrom.X, lowerFrom.Y, lowerTo.X, lowerTo.Y, outline);

            Pt upperFrom = DrawingSpace.ToPixels(pane.Transform, new Pt(candle.ShadowX, candle.UpperShadowFromPrice));
            Pt upperTo = DrawingSpace.ToPixels(pane.Transform, new Pt(candle.ShadowX, candle.UpperShadowToPrice));
            canvas.DrawLine(upperFrom.X, upperFrom.Y, upperTo.X, upperTo.Y, outline);

            if (candle.DrawsOpenCloseLine)
            {
                Pt lineFrom = DrawingSpace.ToPixels(pane.Transform, new Pt(candle.BodyLeft, candle.OpenCloseLineY));
                Pt lineTo = DrawingSpace.ToPixels(pane.Transform, new Pt(candle.BodyLeft + candle.BodyWidth, candle.OpenCloseLineY));
                canvas.DrawLine(lineFrom.X, lineFrom.Y, lineTo.X, lineTo.Y, outline);
            }
        }

        canvas.Restore();
    }

    private static void DrawOverlay(SKCanvas canvas, PaneSurface pane, int paneIndex, SKPaint labelPaint)
    {
        if (paneIndex <= 0)
        {
            return;
        }

        canvas.Save();
        canvas.ClipRect(
            new SKRect(pane.PlotArea.X, pane.PlotArea.Y, pane.PlotArea.Right, pane.PlotArea.Bottom),
            SKClipOperation.Intersect,
            false);

        foreach (OverlaySeriesSurface series in pane.OverlaySeries)
        {
            using var overlayPaint = new SKPaint { Color = Colour(series.Colour), StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };

            foreach (LineSegment segment in series.Lines)
            {
                Pt from = DrawingSpace.ToPixels(pane.Transform, new Pt(segment.X1, segment.Y1));
                Pt to = DrawingSpace.ToPixels(pane.Transform, new Pt(segment.X2, segment.Y2));
                canvas.DrawLine(from.X, from.Y, to.X, to.Y, overlayPaint);
            }
        }

        canvas.Restore();
    }

    private static void DrawDrawings(SKCanvas canvas, PaneSurface pane, bool underSeries)
    {
        if (pane.Drawings.Count == 0)
        {
            return;
        }

        using var font = new SKFont(SKTypeface.Default, DrawingText.FontSize);
        float ascent = font.Metrics.Ascent;
        using var dash = SKPathEffect.CreateDash(new float[] { 3f, 3f }, 0f);
        using var handlePaint = new SKPaint { Color = Handle, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var hitPaint = new SKPaint { Color = HitHandle, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var platePaint = new SKPaint { Color = TextPlate, IsAntialias = true, Style = SKPaintStyle.Fill };

        canvas.Save();
        canvas.ClipRect(
            new SKRect(pane.PlotArea.X, pane.PlotArea.Y, pane.PlotArea.Right, pane.PlotArea.Bottom),
            SKClipOperation.Intersect,
            false);

        foreach (DrawingShape shape in pane.Drawings)
        {
            if (shape.UnderSeries != underSeries)
            {
                continue;
            }

            // A drawing's colour is its own: no scheme role reaches it.
            using var strokePaint = new SKPaint { Color = Colour(shape.Colour), StrokeWidth = shape.StrokeWidth, IsAntialias = false, Style = SKPaintStyle.Stroke };
            using var dashedPaint = new SKPaint { Color = Colour(shape.Colour), StrokeWidth = shape.StrokeWidth, IsAntialias = false, Style = SKPaintStyle.Stroke, PathEffect = dash };
            using var textPaint = new SKPaint { Color = Colour(shape.Colour), IsAntialias = true };

            foreach (DrawingStroke stroke in shape.Strokes)
            {
                canvas.DrawLine(stroke.From.X, stroke.From.Y, stroke.To.X, stroke.To.Y, stroke.Dashed ? dashedPaint : strokePaint);
            }

            foreach (DrawingLabel label in shape.Labels)
            {
                if (label.Text.Length == 0)
                {
                    continue;
                }

                canvas.DrawRoundRect(
                    new SKRect(
                        label.Box.X - TextPlateMargin,
                        label.Box.Y - TextPlateMargin / 2f,
                        label.Box.Right + TextPlateMargin,
                        label.Box.Bottom + TextPlateMargin / 2f),
                    TextPlateMargin,
                    TextPlateMargin,
                    platePaint);
                canvas.DrawText(label.Text, label.Box.X, label.Box.Y - ascent, SKTextAlign.Left, font, textPaint);
            }

            if (shape.Underline is not null)
            {
                canvas.DrawLine(
                    shape.Underline.From.X, shape.Underline.From.Y, shape.Underline.To.X, shape.Underline.To.Y, hitPaint);
            }

            foreach (DrawingHandle handle in shape.Handles)
            {
                canvas.DrawRect(
                    new SKRect(handle.Box.X, handle.Box.Y, handle.Box.Right, handle.Box.Bottom),
                    handle.Hit ? hitPaint : handlePaint);
            }
        }

        canvas.Restore();
    }

    /// <summary>
    /// An act that opened an order is a solid arrow, and one that
    /// closed it the arrow's outline alone.
    /// </summary>
    private static void DrawOrderMarks(SKCanvas canvas, PaneSurface pane, string plotBackground)
    {
        if (pane.OrderMarks.Count == 0)
        {
            return;
        }

        canvas.Save();
        canvas.ClipRect(
            new SKRect(pane.PlotArea.X, pane.PlotArea.Y, pane.PlotArea.Right, pane.PlotArea.Bottom),
            SKClipOperation.Intersect,
            false);

        foreach (OrderMarkShape mark in pane.OrderMarks)
        {
            using var path = new SKPath();
            path.MoveTo(mark.Outline[0].X, mark.Outline[0].Y);
            for (int i = 1; i < mark.Outline.Count; i++)
            {
                path.LineTo(mark.Outline[i].X, mark.Outline[i].Y);
            }

            path.Close();
            using var paint = new SKPaint
            {
                Color = Colour(OrderMarkGeometry.ColourOn(mark.Up, plotBackground)),
                StrokeWidth = 1f,
                IsAntialias = false,
                Style = mark.Opening ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Stroke,
            };
            canvas.DrawPath(path, paint);
        }

        canvas.Restore();
    }

    private static void DrawSplitter(SKCanvas canvas, PaneSurface pane)
    {
        if (pane.Splitter is not { } bar)
        {
            return;
        }

        using var fill = new SKPaint { Color = Colour(PaneSplitters.Fill), IsAntialias = false, Style = SKPaintStyle.Fill };
        using var edge = new SKPaint { Color = Colour(PaneSplitters.Edge), IsAntialias = false, Style = SKPaintStyle.Fill };
        canvas.DrawRect(new SKRect(bar.X, bar.Y, bar.Right, bar.Bottom), fill);
        canvas.DrawRect(new SKRect(bar.X, bar.Y, bar.Right, bar.Y + 1f), edge);
        canvas.DrawRect(new SKRect(bar.X, bar.Bottom - 1f, bar.Right, bar.Bottom), edge);
    }

    /// <summary>
    /// The pane's title at its plot's top-left corner, where the source
    /// draws its own, and the close mark at the top-right of a pane that
    /// can be closed. The runs are drawn as the core fitted them to the
    /// title's room, each in its own colour or the scheme's title
    /// colour, over a plate of the plot's colour.
    /// </summary>
    private static void DrawTitle(SKCanvas canvas, PaneSurface pane, SchemePalette palette)
    {
        if (pane.Title is null)
        {
            return;
        }

        using var font = new SKFont(SKTypeface.Default, PaneTitles.FontSize);
        float height = font.Metrics.Descent - font.Metrics.Ascent;
        SKColor background = Colour(palette.BackgroundFill);
        using var platePaint = new SKPaint
        {
            Color = background.WithAlpha(TitlePlateAlpha),
            IsAntialias = false,
            Style = SKPaintStyle.Fill,
        };

        canvas.Save();
        canvas.ClipRect(
            new SKRect(pane.PlotArea.X, pane.PlotArea.Y, pane.PlotArea.Right, pane.PlotArea.Bottom),
            SKClipOperation.Intersect,
            false);

        float width = 0f;
        foreach (PlacedRun run in pane.TitleDrawn)
        {
            width += font.MeasureText(run.Text) + PaneTitles.RunGap;
            if (run.Colour is not null)
            {
                width += PaneTitles.KeyWidth + PaneTitles.KeyGap;
            }
        }

        float left = PaneTitles.RoomLeft(pane.PlotArea);
        float top = pane.PlotArea.Y + PaneTitles.Inset - 1f;
        if (pane.TitleDrawn.Count > 0)
        {
            // The two plates are part clear, so one laid over the other would show.
            float plateRight = Math.Min(left + width, pane.CloseBox?.X ?? pane.PlotArea.Right);
            canvas.DrawRect(
                new SKRect(pane.PlotArea.X + 1f, pane.PlotArea.Y + 1f, plateRight, PaneTitles.Bottom(pane.PlotArea, height)), platePaint);
        }

        using var textPaint = new SKPaint
        {
            Color = Colour(palette.TitleColour),
            IsAntialias = true,
        };

        // Only a first run too long for the room by itself reaches this edge.
        canvas.Save();
        canvas.ClipRect(
            new SKRect(pane.PlotArea.X, pane.PlotArea.Y, PaneTitles.RoomRight(pane.PlotArea, pane.CloseBox), pane.PlotArea.Bottom),
            SKClipOperation.Intersect,
            false);
        foreach (PlacedRun run in pane.TitleDrawn)
        {
            // A line's value is keyed to it by a dash of the line's own
            // colour; the words stay in the title's, which every scheme
            // keeps readable on its background.
            DrawKey(canvas, run, top + height / 2f);
            canvas.DrawText(run.Text, run.TextX, top - font.Metrics.Ascent, SKTextAlign.Left, font, textPaint);
        }

        canvas.Restore();

        if (pane.CloseBox is { } box)
        {
            canvas.DrawRect(new SKRect(box.X, box.Y, box.Right, box.Bottom), platePaint);
            using var markPaint = new SKPaint
            {
                Color = Colour(palette.TitleColour),
                StrokeWidth = 1.5f,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
            };
            const float Arm = 3.5f;
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            canvas.DrawLine(cx - Arm, cy - Arm, cx + Arm, cy + Arm, markPaint);
            canvas.DrawLine(cx - Arm, cy + Arm, cx + Arm, cy - Arm, markPaint);
        }

        canvas.Restore();
    }

    private static void DrawKey(SKCanvas canvas, PlacedRun run, float middle)
    {
        if (run.Colour is not { } keyed)
        {
            return;
        }

        using var keyPaint = new SKPaint
        {
            Color = Colour(keyed),
            IsAntialias = false,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawRect(new SKRect(run.Left, middle - 1.5f, run.Left + PaneTitles.KeyWidth, middle + 1.5f), keyPaint);
    }

    private static void DrawDataBox(SKCanvas canvas, DataBoxSurface box, SchemePalette palette, SKFont font)
    {
        var plate = new SKRect(box.Plate.X, box.Plate.Y, box.Plate.Right, box.Plate.Bottom);
        using var platePaint = new SKPaint
        {
            Color = Colour(palette.BackgroundFill).WithAlpha(DataBoxLayout.PlateAlpha),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        using var edgePaint = new SKPaint
        {
            Color = Colour(palette.GridColour),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
        };
        using var textPaint = new SKPaint { Color = Colour(palette.TitleColour), IsAntialias = true };
        using var rimPaint = new SKPaint
        {
            Color = Colour(palette.BackgroundFill),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = DataBoxLayout.Rim,
            StrokeJoin = SKStrokeJoin.Round,
        };
        canvas.DrawRoundRect(plate, DataBoxLayout.Radius, DataBoxLayout.Radius, platePaint);
        SKRect edge = plate;
        edge.Inflate(-0.5f, -0.5f);
        canvas.DrawRoundRect(edge, DataBoxLayout.Radius, DataBoxLayout.Radius, edgePaint);

        float height = font.Metrics.Descent - font.Metrics.Ascent;
        canvas.Save();
        canvas.ClipRect(plate, SKClipOperation.Intersect, false);
        for (int row = 0; row < box.Rows.Count; row++)
        {
            float top = box.Plate.Y + DataBoxLayout.Padding + (row * box.RowHeight);
            foreach (PlacedRun run in box.Rows[row])
            {
                DrawKey(canvas, run, top + height / 2f);
                canvas.DrawText(run.Text, run.TextX, top - font.Metrics.Ascent, SKTextAlign.Left, font, rimPaint);
                canvas.DrawText(run.Text, run.TextX, top - font.Metrics.Ascent, SKTextAlign.Left, font, textPaint);
            }
        }

        canvas.Restore();
    }

    private static void DrawCrosshair(SKCanvas canvas, CrosshairSurface crosshair, SchemePalette palette, float axisFontSize)
    {
        SKColor ink = Colour(palette.AxisLabelColour);
        using var linePaint = new SKPaint { Color = ink, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        foreach (PixelLine line in crosshair.Lines)
        {
            canvas.DrawLine(line.X1, line.Y1, line.X2, line.Y2, linePaint);
        }

        // A tag's plate is the colour the titles are written in, and
        // its value the colour the axis stands on. The axis's own ink
        // is too pale a plate on the two palest schemes.
        using var platePaint = new SKPaint { Color = Colour(palette.TitleColour), IsAntialias = false, Style = SKPaintStyle.Fill };
        using var tagPaint = new SKPaint { Color = Colour(palette.SeriesFill), IsAntialias = true };
        using var axisFont = new SKFont(SKTypeface.Default, axisFontSize);
        foreach (CrosshairTag? tag in new[] { crosshair.ValueTag, crosshair.TimeTag })
        {
            if (tag is null)
            {
                continue;
            }

            canvas.DrawRect(new SKRect(tag.Plate.X, tag.Plate.Y, tag.Plate.Right, tag.Plate.Bottom), platePaint);
            canvas.DrawText(tag.Text, tag.TextX, tag.TextY - axisFont.Metrics.Ascent, SKTextAlign.Left, axisFont, tagPaint);
        }
    }

    /// <summary>
    /// The gradient's second stop: the role's own colour at seventy per
    /// cent, rounded. The form is the source's; the stops are the
    /// rewrite's own.
    /// </summary>
    private static SKColor SecondStop(SKColor colour) => new(
        (byte)Math.Round(colour.Red * 0.70d),
        (byte)Math.Round(colour.Green * 0.70d),
        (byte)Math.Round(colour.Blue * 0.70d));

    /// <summary>
    /// The colour a palette role carries. The roles are the source's; the
    /// values are the rewrite's own.
    /// </summary>
    private static SKColor Colour(string hex)
    {
        string value = hex.TrimStart('#');
        return new SKColor(
            Convert.ToByte(value.Substring(0, 2), 16),
            Convert.ToByte(value.Substring(2, 2), 16),
            Convert.ToByte(value.Substring(4, 2), 16));
    }
}
