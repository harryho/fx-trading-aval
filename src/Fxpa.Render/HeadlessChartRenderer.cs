using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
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
    private static readonly SKColor Background = SKColors.White;
    private static readonly SKColor Grid = new(0x69, 0x69, 0x69);
    private static readonly SKColor RisingOutline = SKColors.Red;
    private static readonly SKColor FallingOutline = new(0x32, 0xCD, 0x32);
    private static readonly SKColor BarFill = new(0x00, 0x80, 0x00);
    private static readonly SKColor Volume = new(0xDC, 0xDC, 0xDC);
    private static readonly SKColor Label = SKColors.Black;

    /// <summary>
    /// The colour an overlay series is drawn in. It is derived from the
    /// series' own name, so no number of result sets can collide two of
    /// them the way an index-derived palette wraps.
    /// </summary>
    public static SKColor OverlayColour(string overlayName)
    {
        ulong hash = 14695981039346656037ul;
        foreach (char c in overlayName)
        {
            hash ^= c;
            hash *= 1099511628211ul;
        }

        byte red = (byte)(32 + (hash & 0x7F));
        byte green = (byte)(32 + ((hash >> 7) & 0x7F));
        byte blue = (byte)(32 + ((hash >> 14) & 0x7F));
        return new SKColor(red, green, blue);
    }

    public static SKBitmap Render(IReadOnlyList<Bar> bars, RenderOptions options)
    {
        var bitmap = new SKBitmap(options.Width, options.Height);
        using var canvas = new SKCanvas(bitmap);
        Render(canvas, bars, options);
        return bitmap;
    }

    public static ChartSurface Render(SKCanvas canvas, IReadOnlyList<Bar> bars, RenderOptions options)
    {
        canvas.Clear(Background);

        using var font = new SKFont(SKTypeface.Default, options.FontSize);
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
            ViewZoom = options.ViewZoom,
            ViewPan = options.ViewPan,
            ViewZoomY = options.ViewZoomY,
            ViewPanY = options.ViewPanY,
        };

        var chart = new ChartModel(new ChartPaneModel("main", isMain: true));

        // The item metrics are the request's, not the pane model's defaults:
        // the panes' series are drawn with this pitch.
        chart.MainPane.ItemWidth = options.BarWidth;
        chart.MainPane.ItemMargin = options.ItemMargin;

        ChartSurface surface = new ChartSurfaceBuilder(chart).Build(request);

        using var gridPaint = new SKPaint
        {
            Color = Grid,
            StrokeWidth = 1f,
            IsAntialias = false,
            Style = SKPaintStyle.Stroke,
            PathEffect = SKPathEffect.CreateDash(new float[] { 3f, 3f }, 0f),
        };
        using var risingPaint = new SKPaint { Color = RisingOutline, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var fallingPaint = new SKPaint { Color = FallingOutline, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var fillPaint = new SKPaint { Color = BarFill, IsAntialias = false, Style = SKPaintStyle.Fill };
        using var volumePaint = new SKPaint { Color = Volume, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };
        using var labelPaint = new SKPaint { Color = Label, IsAntialias = true };

        int overlayIndex = -1;
        foreach (PaneSurface pane in surface.Panes)
        {
            overlayIndex++;
            DrawGrid(canvas, pane, gridPaint);
            DrawAxis(canvas, pane, font, labelPaint);
            DrawSeries(canvas, pane, risingPaint, fallingPaint, fillPaint, volumePaint);
            DrawOverlay(canvas, pane, overlayIndex, labelPaint);
        }

        if (options.CrosshairVisible)
        {
            DrawCrosshair(canvas, surface.Panes[0], options.CrosshairPosition);
        }

        return surface;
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
            if (tick.Label.Length > 0)
            {
                canvas.DrawText(tick.Label, tick.PixelX, tick.LabelY - ascent, SKTextAlign.Left, font, labelPaint);
            }
        }

        foreach (YAxisLabel label in pane.YLabels)
        {
            canvas.DrawLine(label.TickLeftX, label.LabelY, label.TickRightX, label.LabelY, labelPaint);
            canvas.DrawText(label.Text, label.LabelX, label.LabelY - ascent, SKTextAlign.Left, font, labelPaint);
        }
    }

    private static void DrawSeries(
        SKCanvas canvas,
        PaneSurface pane,
        SKPaint risingPaint,
        SKPaint fallingPaint,
        SKPaint fillPaint,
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
            SKPaint outline = candle.Direction == BarDirection.Rising ? risingPaint : fallingPaint;

            PixelRect body = DrawingSpace.ToPixels(
                pane.Transform,
                new RectF(candle.BodyLeft, candle.BodyAnchorPrice, candle.BodyWidth, candle.BodyHeight));
            var rect = new SKRect(body.X, body.Y, body.Right, body.Bottom);

            if (candle.FillsBody)
            {
                canvas.DrawRect(rect, fillPaint);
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

        SKColor colour = OverlayColour(pane.Name);
        using var overlayPaint = new SKPaint { Color = colour, StrokeWidth = 1f, IsAntialias = false, Style = SKPaintStyle.Stroke };

        canvas.Save();
        canvas.ClipRect(
            new SKRect(pane.PlotArea.X, pane.PlotArea.Y, pane.PlotArea.Right, pane.PlotArea.Bottom),
            SKClipOperation.Intersect,
            false);

        foreach (LineSegment segment in pane.OverlayLines)
        {
            Pt from = DrawingSpace.ToPixels(pane.Transform, new Pt(segment.X1, segment.Y1));
            Pt to = DrawingSpace.ToPixels(pane.Transform, new Pt(segment.X2, segment.Y2));
            canvas.DrawLine(from.X, from.Y, to.X, to.Y, overlayPaint);
        }

        canvas.Restore();
    }

    private static void DrawCrosshair(SKCanvas canvas, PaneSurface pane, Pt position)
    {
        // The crosshair is drawn from the view state through the same
        // transform the bars take, so it can never disagree with them.
        Pt pixel = DrawingSpace.ToPixels(pane.Transform, position);
        using var crosshairPaint = new SKPaint
        {
            Color = Label,
            StrokeWidth = 1f,
            IsAntialias = false,
            Style = SKPaintStyle.Stroke,
        };
        canvas.DrawLine(pane.PlotArea.X, pixel.Y, pane.PlotArea.Right, pixel.Y, crosshairPaint);
        canvas.DrawLine(pixel.X, pane.PlotArea.Y, pixel.X, pane.PlotArea.Bottom, crosshairPaint);
    }
}
