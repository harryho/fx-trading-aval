using System.Collections.Generic;
using System.Threading;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using SkiaSharp;

namespace Fxpa.Render;

/// <summary>
/// The chart as two recorded pictures, for a window that paints it many
/// times a second. The part that stays while the pointer moves is
/// recorded once and kept; the part that follows the pointer is
/// recorded for every frame and played over it. Played one over the
/// other they are the pixels the painter's one pass gives, and no
/// frame is painted into a bitmap of its own on the way.
/// </summary>
public static class ChartPictures
{
    /// <summary>Records what stays while the pointer moves, and answers with its geometry.</summary>
    public static SKPicture RecordStill(IReadOnlyList<Bar> bars, RenderOptions options, out ChartSurface still)
    {
        using var recorder = new SKPictureRecorder();
        SKCanvas canvas = recorder.BeginRecording(new SKRect(0, 0, options.Width, options.Height));
        still = HeadlessChartRenderer.RenderStill(canvas, bars, options);
        return recorder.EndRecording();
    }

    /// <summary>
    /// Records what follows the pointer, on the still part's geometry,
    /// and answers with the surface as the two parts together draw it.
    /// </summary>
    public static SKPicture RecordPointer(
        ChartSurface still, IReadOnlyList<Bar> bars, RenderOptions options, out ChartSurface surface)
    {
        using var recorder = new SKPictureRecorder();
        SKCanvas canvas = recorder.BeginRecording(new SKRect(0, 0, options.Width, options.Height));
        surface = HeadlessChartRenderer.RenderPointer(canvas, still, bars, options);
        return recorder.EndRecording();
    }

    /// <summary>Plays the still part and the pointer's part over it, at the canvas' origin.</summary>
    public static void Play(SKCanvas canvas, SKPicture still, SKPicture pointer)
    {
        canvas.Save();

        // The still part begins by filling all it is let draw on: the
        // clip is what keeps the fill to the chart.
        canvas.ClipRect(still.CullRect);
        canvas.DrawPicture(still);
        canvas.DrawPicture(pointer);
        canvas.Restore();
    }
}

/// <summary>
/// A recorded picture the chart and the frames drawn from it share.
/// The chart records on the window's thread and the frames are played
/// on the renderer's, so the picture goes when its last holder lets it
/// go, whichever thread that is.
/// </summary>
public sealed class SharedPicture
{
    private int _holders = 1;

    public SharedPicture(SKPicture picture)
    {
        Picture = picture;
    }

    public SKPicture Picture { get; }

    public SharedPicture Hold()
    {
        Interlocked.Increment(ref _holders);
        return this;
    }

    public void Release()
    {
        if (Interlocked.Decrement(ref _holders) == 0)
        {
            Picture.Dispose();
        }
    }
}
