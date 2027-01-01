using System.Threading;
using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Fxpa.Render;
using SkiaSharp;

namespace Fxpa.App;

/// <summary>
/// One frame of the chart, drawn straight onto the window's own
/// canvas: the still part, which it shares with the frames before and
/// after it, and the pointer's part, which is its own.
/// </summary>
internal sealed class ChartFrame : ICustomDrawOperation
{
    private readonly SharedPicture _still;
    private readonly SKPicture _pointer;
    private int _gone;

    public ChartFrame(Rect bounds, SharedPicture still, SKPicture pointer)
    {
        Bounds = bounds;
        _still = still;
        _pointer = pointer;
    }

    public Rect Bounds { get; }

    // The whole of the chart takes the pointer, as the one image it used to be did.
    public bool HitTest(Point p) => Bounds.Contains(p);

    public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);

    public void Render(ImmediateDrawingContext context)
    {
        if (Volatile.Read(ref _gone) != 0
            || context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } skia)
        {
            return;
        }

        using ISkiaSharpApiLease lease = skia.Lease();
        ChartPictures.Play(lease.SkCanvas, _still.Picture, _pointer);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _gone, 1) == 0)
        {
            _still.Release();
            _pointer.Dispose();
        }
    }
}
