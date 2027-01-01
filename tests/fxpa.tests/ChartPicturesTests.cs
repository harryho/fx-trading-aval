using System;
using System.Collections.Generic;
using System.Linq;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The window paints the chart as two recorded pictures: the part that
/// stays while the pointer moves, kept from frame to frame, and the
/// part that follows the pointer. Played one over the other they are
/// the painter's one pass to the pixel, whichever pointer the kept
/// part was first recorded under.
/// </summary>
public class ChartPicturesTests
{
    public static IEnumerable<object[]> Scenes()
    {
        foreach (string scene in new[] { "bare", "panes", "drawings", "orders", "light", "gradient" })
        {
            foreach (string pointer in new[] { "none", "price", "pane", "times", "between" })
            {
                yield return new object[] { scene, pointer, 1024, 640 };
            }
        }

        yield return new object[] { "panes", "price", 1280, 760 };
        yield return new object[] { "panes", "times", 2540, 1300 };
        yield return new object[] { "drawings", "pane", 2540, 1300 };
    }

    private static AnalysisSession Session(string scene, int height)
    {
        AnalysisSession session = DrawingFixture.FittedSession();
        if (scene != "bare")
        {
            session.AddIndicator(IndicatorPicker.Create("Rsi"));
            session.AddIndicator(IndicatorPicker.Create("MACD"));
        }

        if (scene == "light")
        {
            session.View.SetAppearanceScheme(AppearanceScheme.LightNatural);
        }

        DrawingFixture.Paint(session, out _, height: height).Dispose();
        if (scene == "drawings")
        {
            PixelRect plot = session.View.PlotArea;
            DrawingFixture.Build(
                session, DrawingKind.HorizontalLine, new Pt(plot.X + plot.Width * 0.5f, plot.Y + plot.Height * 0.3f));
            DrawingFixture.Build(
                session,
                DrawingKind.Segment,
                new Pt(plot.X + plot.Width * 0.2f, plot.Y + plot.Height * 0.7f),
                new Pt(plot.X + plot.Width * 0.8f, plot.Y + plot.Height * 0.2f));
            DrawingFixture.Text(
                session, new Pt(plot.X + plot.Width * 0.6f, plot.Y + plot.Height * 0.6f), "a note under the pointer");
        }

        return session;
    }

    private static RenderOptions Options(AnalysisSession session, string scene, int width, int height, Pt? pointer)
    {
        ChartViewState view = session.View;
        SessionBinding binding = session.Bind(height);
        return new RenderOptions
        {
            Width = width,
            Height = height,
            FirstBar = 0,
            BarCount = binding.Bars.Count,
            BarWidth = view.Appearance.ItemWidth,
            ItemMargin = view.Appearance.ItemMargin,
            FontSize = view.Appearance.AxisLabelFontSize,
            Palette = view.Appearance.Palette,
            Fills = scene == "gradient"
                ? new FillForms(FillForm.VerticalGradient, FillForm.VerticalGradient)
                : new FillForms(FillForm.Flat, FillForm.Flat),
            Overlays = binding.Overlays,
            Panes = binding.Panes,
            ViewZoom = view.ViewZoom,
            ViewPan = view.ViewPan,
            ViewZoomY = view.ViewZoomY,
            ViewPanY = view.ViewPanY,
            CrosshairAt = pointer,
            PriceFormat = AppConst.MessageFormatFor(session.Symbol),
            Drawings = session.Drawings.Placements(),
            OrderMarks = scene == "orders"
                ? new[]
                {
                    new OrderMark(20, Up: true, Opening: true),
                    new OrderMark(20, Up: false, Opening: true),
                    new OrderMark(61, Up: true, Opening: false),
                }
                : Array.Empty<OrderMark>(),
            Titles = session.PaneTitles(),
            SplitterHeight = PaneSplitters.Height,
        };
    }

    /// <summary>A pointer's pixel by its name, on the geometry the scene was last painted with.</summary>
    private static Pt? Pointer(string name, ChartSurface surface)
    {
        PixelRect price = surface.Panes[0].PlotArea;
        PixelRect last = surface.Panes[surface.Panes.Count - 1].PlotArea;
        return name switch
        {
            "price" => new Pt(price.X + price.Width * 0.37f, price.Y + price.Height * 0.41f),
            "pane" => new Pt(last.X + last.Width * 0.72f, last.Y + last.Height * 0.5f),

            // On the time axis: the time's tag stands on the times and they give way to it.
            "times" => new Pt(price.X + price.Width * 0.5f, price.Bottom + 6f),
            "between" => new Pt(price.X + price.Width * 0.25f, price.Bottom + 16f),
            _ => null,
        };
    }

    /// <summary>The scene with the titles reading the bar under the pointer, as the window has them.</summary>
    private static RenderOptions Pointed(AnalysisSession session, string scene, string pointer, int width, int height)
    {
        using SKBitmap first = HeadlessChartRenderer.Render(
            session.Bind(height).Bars, Options(session, scene, width, height, null));
        ChartSurface surface;
        using (var bitmap = new SKBitmap(width, height))
        using (var canvas = new SKCanvas(bitmap))
        {
            surface = HeadlessChartRenderer.Render(canvas, session.Bind(height).Bars, Options(session, scene, width, height, null));
        }

        session.SyncView(surface.Panes[0].PlotArea, surface.DrawingSpaceDisplayLimit);
        Pt? at = Pointer(pointer, surface);
        session.View.CrosshairVisible = at is not null;
        session.PointAt(at is { } pixel && CrosshairLayout.Stands(surface, pixel) ? pixel : null);
        return Options(session, scene, width, height, at);
    }

    private static SKBitmap Played(SKPicture still, SKPicture pointer, int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        ChartPictures.Play(canvas, still, pointer);
        return bitmap;
    }

    private static int PixelsThatDiffer(SKBitmap one, SKBitmap other)
    {
        ReadOnlySpan<byte> a = one.GetPixelSpan();
        ReadOnlySpan<byte> b = other.GetPixelSpan();
        Assert.Equal(a.Length, b.Length);
        int differ = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            if (!a.Slice(i, 4).SequenceEqual(b.Slice(i, 4)))
            {
                differ++;
            }
        }

        return differ;
    }

    [Theory]
    [MemberData(nameof(Scenes))]
    public void The_two_pictures_played_one_over_the_other_are_the_painters_one_pass_to_the_pixel(
        string scene, string pointer, int width, int height)
    {
        AnalysisSession session = Session(scene, height);
        RenderOptions options = Pointed(session, scene, pointer, width, height);
        IReadOnlyList<Fxpa.Core.Data.Bar> bars = session.Bind(height).Bars;

        ChartSurface onePassSurface;
        using var onePass = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(onePass))
        {
            onePassSurface = HeadlessChartRenderer.Render(canvas, bars, options);
        }

        using SKPicture still = ChartPictures.RecordStill(bars, options, out ChartSurface geometry);
        using SKPicture over = ChartPictures.RecordPointer(geometry, bars, options, out ChartSurface surface);
        using SKBitmap played = Played(still, over, width, height);

        Assert.Equal(0, PixelsThatDiffer(onePass, played));

        // The scene is the one its name says: a crosshair where a pointer was asked for.
        Assert.Equal(pointer != "none", onePassSurface.Crosshair is not null);
        Assert.Equal(onePassSurface.Crosshair?.Pixel, surface.Crosshair?.Pixel);
        Assert.Equal(onePassSurface.Crosshair?.TimeTag?.Text, surface.Crosshair?.TimeTag?.Text);
        Assert.Equal(onePassSurface.Crosshair?.ValueTag?.Text, surface.Crosshair?.ValueTag?.Text);
        Assert.Equal(onePassSurface.Panes.Count, surface.Panes.Count);
        for (int i = 0; i < surface.Panes.Count; i++)
        {
            Assert.Equal(onePassSurface.Panes[i].TitleDrawn, surface.Panes[i].TitleDrawn);
            Assert.Equal(onePassSurface.Panes[i].CloseBox, surface.Panes[i].CloseBox);
        }
    }

    [Theory]
    [InlineData("panes", "price", "pane")]
    [InlineData("panes", "times", "price")]
    [InlineData("drawings", "pane", "times")]
    [InlineData("orders", "price", "none")]
    [InlineData("gradient", "none", "between")]
    public void The_still_part_kept_from_one_pointer_and_played_under_another_is_the_one_pass_of_the_other(
        string scene, string first, string then)
    {
        const int width = 1280;
        const int height = 760;
        AnalysisSession session = Session(scene, height);
        IReadOnlyList<Fxpa.Core.Data.Bar> bars = session.Bind(height).Bars;

        RenderOptions before = Pointed(session, scene, first, width, height);
        using SKPicture still = ChartPictures.RecordStill(bars, before, out ChartSurface geometry);

        RenderOptions after = Pointed(session, scene, then, width, height);

        // The two pointers read two bars, or the kept part would be put to no test.
        Assert.NotEqual(
            string.Join("|", before.Titles.Select(title => title.Text)),
            string.Join("|", after.Titles.Select(title => title.Text)));

        using SKPicture over = ChartPictures.RecordPointer(
            geometry, bars, before with { CrosshairAt = after.CrosshairAt, Titles = after.Titles }, out _);
        using SKBitmap played = Played(still, over, width, height);
        using SKBitmap onePass = HeadlessChartRenderer.Render(bars, after);

        Assert.Equal(0, PixelsThatDiffer(onePass, played));
    }

    [Fact]
    public void The_pictures_keep_to_the_charts_own_rectangle_wherever_on_a_wider_canvas_they_are_played()
    {
        const int width = 800;
        const int height = 500;
        const int left = 37;
        const int top = 23;
        AnalysisSession session = Session("panes", height);
        RenderOptions options = Pointed(session, "panes", "price", width, height);
        IReadOnlyList<Fxpa.Core.Data.Bar> bars = session.Bind(height).Bars;

        using SKBitmap onePass = HeadlessChartRenderer.Render(bars, options);
        using SKPicture still = ChartPictures.RecordStill(bars, options, out ChartSurface geometry);
        using SKPicture over = ChartPictures.RecordPointer(geometry, bars, options, out _);

        using var window = new SKBitmap(width + 100, height + 80);
        using (var canvas = new SKCanvas(window))
        {
            canvas.Clear(SKColors.Magenta);
            canvas.Translate(left, top);
            ChartPictures.Play(canvas, still, over);

            // The canvas is handed back as it was taken.
            Assert.Equal(left, canvas.TotalMatrix.TransX);
            Assert.True(canvas.LocalClipBounds.Width > width);
        }

        int outside = 0;
        int differ = 0;
        for (int y = 0; y < window.Height; y++)
        {
            for (int x = 0; x < window.Width; x++)
            {
                bool inside = x >= left && x < left + width && y >= top && y < top + height;
                if (!inside)
                {
                    outside += window.GetPixel(x, y) == SKColors.Magenta ? 0 : 1;
                }
                else if (window.GetPixel(x, y) != onePass.GetPixel(x - left, y - top))
                {
                    differ++;
                }
            }
        }

        Assert.Equal(0, outside);
        Assert.Equal(0, differ);
    }

    [Fact]
    public void A_surface_given_other_titles_is_the_surface_built_with_them_and_builds_no_pane_again()
    {
        const int width = 1280;
        const int height = 760;
        AnalysisSession session = Session("panes", height);
        IReadOnlyList<Fxpa.Core.Data.Bar> bars = session.Bind(height).Bars;
        RenderOptions before = Pointed(session, "panes", "none", width, height);
        RenderOptions after = Pointed(session, "panes", "price", width, height);

        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        ChartSurface built = HeadlessChartRenderer.RenderStill(canvas, bars, before);
        ChartSurface wanted = HeadlessChartRenderer.RenderStill(canvas, bars, after);

        using var font = new SKFont(SKTypeface.Default, PaneTitles.FontSize);
        ChartSurface retitled = ChartSurfaceBuilder.Retitled(built, after.Titles, text => font.MeasureText(text));

        Assert.Equal(3, retitled.Panes.Count);
        Assert.NotEqual(built.Panes[0].TitleDrawn, wanted.Panes[0].TitleDrawn);
        for (int i = 0; i < retitled.Panes.Count; i++)
        {
            Assert.Same(wanted.Panes[i].Title, after.Titles.Single(title => title.PaneKey == wanted.Panes[i].Key));
            Assert.Same(wanted.Panes[i].Title, retitled.Panes[i].Title);
            Assert.Equal(wanted.Panes[i].TitleDrawn, retitled.Panes[i].TitleDrawn);
            Assert.Equal(wanted.Panes[i].CloseBox, retitled.Panes[i].CloseBox);
            Assert.Equal(i > 0, retitled.Panes[i].CloseBox is not null);
            Assert.Same(built.Panes[i].Candles, retitled.Panes[i].Candles);
            Assert.Same(built.Panes[i].OverlaySeries, retitled.Panes[i].OverlaySeries);
            Assert.Same(built.Panes[i].Transform, retitled.Panes[i].Transform);
        }

        // The price pane has no close mark, whatever its title says of itself.
        var closable = after.Titles.Select(title => title with { Closable = true }).ToList();
        ChartSurface marked = ChartSurfaceBuilder.Retitled(built, closable, text => font.MeasureText(text));
        Assert.Null(marked.Panes[0].CloseBox);
        Assert.NotNull(marked.Panes[1].CloseBox);
    }

    [Fact]
    public void A_shared_picture_goes_when_its_last_holder_lets_it_go_and_not_before()
    {
        using var recorder = new SKPictureRecorder();
        recorder.BeginRecording(new SKRect(0, 0, 10, 10)).Clear(SKColors.Red);
        SKPicture picture = recorder.EndRecording();

        // The chart holds it, and two frames drawn from it hold it too.
        var shared = new SharedPicture(picture);
        Assert.Same(shared, shared.Hold());
        shared.Hold();

        shared.Release();
        shared.Release();
        Assert.NotEqual(IntPtr.Zero, picture.Handle);
        using (var bitmap = new SKBitmap(10, 10))
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.DrawPicture(shared.Picture);
            Assert.Equal(SKColors.Red, bitmap.GetPixel(5, 5));
        }

        shared.Release();
        Assert.Equal(IntPtr.Zero, picture.Handle);
    }
}
