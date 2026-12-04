using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using SkiaSharp;

namespace Fxpa.Render;

/// <summary>
/// Renders candles, grid and axis labels to an SkiaSharp bitmap with no
/// display attached. Every pixel coordinate comes from the core's
/// ChartTransform; this class owns colours, strokes and label formatting
/// only.
/// </summary>
public static class HeadlessChartRenderer
{
    private const float LeftMargin = 50f;
    private const float TopMargin = 30f;
    private const float BottomMargin = 30f;

    private static readonly SKColor Background = SKColors.White;
    private static readonly SKColor Grid = SKColors.LightGray;
    private static readonly SKColor Label = SKColors.Black;
    private static readonly SKColor UpCandle = new(0, 128, 0);
    private static readonly SKColor DownCandle = new(255, 0, 0);

    public static SKBitmap Render(IReadOnlyList<Bar> bars, RenderOptions options)
    {
        var slice = new List<Bar>();
        for (int i = options.FirstBar; i < options.FirstBar + options.BarCount && i < bars.Count; i++)
        {
            slice.Add(bars[i]);
        }

        float yMin = float.MaxValue;
        float yMax = float.MinValue;
        var highs = new ValueSeries("high", slice.Select(b => (float)b.High).ToArray());
        var lows = new ValueSeries("low", slice.Select(b => (float)b.Low).ToArray());
        ChartScale.GetSingleSeriesMinMax(highs, null, null, ref yMin, ref yMax);
        ChartScale.GetSingleSeriesMinMax(lows, null, null, ref yMin, ref yMax);

        float step = options.BarWidth + options.ItemMargin;
        float yScale = (options.Height - TopMargin - BottomMargin) / (yMax - yMin);
        var transform = new ChartTransform();
        transform.ScaleDrawingSpaceTransform(step, yScale);
        // With the flipped Y (scale -yScale), this translate puts yMax at
        // TopMargin pixels from the top and yMin just above the label strip.
        // Append is required: at the default order the translate composes
        // inside the zoom and its pixel offsets are re-scaled off-canvas.
        transform.TranslateDrawingSpaceTransform(LeftMargin, TopMargin + yMax * yScale, TransformOrder.Append);

        var bitmap = new SKBitmap(options.Width, options.Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(Background);
        using var gridPaint = new SKPaint { Color = Grid, StrokeWidth = 1f, IsAntialias = false };
        using var labelPaint = new SKPaint { Color = Label, IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 12f);

        // Grid: one vertical line + time label every 10 bars.
        for (int i = 0; i < slice.Count; i += 10)
        {
            Pt top = transform.DrawingSpaceToActualSpace(new Pt(i, (float)yMax), true);
            Pt bottom = transform.DrawingSpaceToActualSpace(new Pt(i, (float)yMin), true);
            canvas.DrawLine(top.X, top.Y, bottom.X, bottom.Y, gridPaint);
            canvas.DrawText(slice[i].Time.ToString("dd HH:mm"), top.X - 20f, options.Height - 8f, font, labelPaint);
        }

        // Grid: five horizontal lines + price labels.
        for (int t = 0; t <= 4; t++)
        {
            float price = yMin + (yMax - yMin) * t / 4f;
            Pt left = transform.DrawingSpaceToActualSpace(new Pt(0f, price), true);
            canvas.DrawLine(LeftMargin, left.Y, options.Width - 10f, left.Y, gridPaint);
            canvas.DrawText(price.ToString("0.0000"), 2f, left.Y + 4f, font, labelPaint);
        }

        // Candles: wick high->low, body open->close.
        using var upPaint = new SKPaint { Color = UpCandle, IsAntialias = false };
        using var downPaint = new SKPaint { Color = DownCandle, IsAntialias = false };
        for (int i = 0; i < slice.Count; i++)
        {
            Bar bar = slice[i];
            SKPaint paint = bar.Close >= bar.Open ? upPaint : downPaint;
            Pt high = transform.DrawingSpaceToActualSpace(new Pt(i, (float)bar.High), true);
            Pt low = transform.DrawingSpaceToActualSpace(new Pt(i, (float)bar.Low), true);
            Pt open = transform.DrawingSpaceToActualSpace(new Pt(i, (float)bar.Open), true);
            Pt close = transform.DrawingSpaceToActualSpace(new Pt(i, (float)bar.Close), true);
            canvas.DrawLine(high.X, high.Y, low.X, low.Y, paint);
            float top = Math.Min(open.Y, close.Y);
            canvas.DrawRect(open.X - options.BarWidth / 2f, top, options.BarWidth,
                Math.Abs(close.Y - open.Y), paint);
        }

        return bitmap;
    }
}
