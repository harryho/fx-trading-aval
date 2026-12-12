using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Render;
using SkiaSharp;

// The framework's names for these two stay reachable under their
// qualified names; the file's plain names are the rewrite's own.
using RenderOptions = Fxpa.Render.RenderOptions;
using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace Fxpa.App;

/// <summary>
/// The chart control: it hosts the core's view state and maps pointer,
/// wheel and menu events onto the core's rules. Every pixel comes from the
/// render layer's painter; this class does no chart arithmetic of its own.
/// </summary>
public sealed class FxpaChart : Control
{
    private readonly ChartContextMenu _menu;
    private bool _dragging;
    private Point _dragLast;

    public FxpaChart()
    {
        _menu = new ChartContextMenu(View);
        BuildContextMenu();
        DoubleTapped += (_, _) =>
        {
            View.ToggleCrosshair();
            InvalidateVisual();
        };
    }

    public ChartViewState View { get; } = new();

    public IReadOnlyList<Bar>? Bars { get; set; }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerPoint point = e.GetCurrentPoint(this);
        if (point.Properties.IsLeftButtonPressed)
        {
            _dragging = true;
            _dragLast = e.GetPosition(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point position = e.GetPosition(this);
        if (_dragging)
        {
            Vector delta = position - _dragLast;
            bool applyLimit = View.LimitedView
                              && !e.KeyModifiers.HasFlag(KeyModifiers.Control);
            View.Pan(ToPt(delta), applyLimit);
            _dragLast = position;
            InvalidateVisual();
        }
        else if (View.CrosshairVisible && InsidePlotArea(position))
        {
            // The crosshair follows the pointer: the core's inverse rule
            // turns the pointer's pixel into the drawing point the painter
            // draws at.
            View.CrosshairPosition = View.DrawingPointAt(ToPt(position));
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        Point position = e.GetPosition(this);
        if (!InsidePlotArea(position))
        {
            return;
        }

        // The platform's wheel notch is one unit; the handlers' rule was
        // written for a 120-unit notch, so the notch is scaled up first.
        float notch = (float)(e.Delta.Y * 120d);
        // One gesture's delta is bounded so a high-resolution wheel cannot
        // overshoot the factor's ceiling.
        notch = Math.Clamp(notch, -800f, 800f);
        Pt pointer = View.DrawingPointAt(ToPt(position));
        float scale = 1f + notch / 1000f;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)
            && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            // Zoom to the pointer on both axes.
            View.Zoom(pointer, scale);
            View.ZoomVertical(pointer, scale);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            View.Zoom(WindowCorner(), scale);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            // Vertical zoom about the plot area's corner.
            View.ZoomVertical(WindowCorner(), scale);
        }
        else
        {
            View.Pan(new Pt(-notch, 0f), applySpaceLimit: true);
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Bars is null || Bars.Count == 0)
        {
            return;
        }

        int width = (int)Math.Ceiling(Bounds.Width);
        int height = (int)Math.Ceiling(Bounds.Height);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            var options = new RenderOptions
            {
                Width = width,
                Height = height,
                FirstBar = 0,
                BarCount = Bars.Count,
                BarWidth = View.Appearance.ItemWidth,
                ItemMargin = View.Appearance.ItemMargin,
                FontSize = View.Appearance.AxisLabelFontSize,
                ViewZoom = View.ViewZoom,
                ViewPan = View.ViewPan,
                ViewZoomY = View.ViewZoomY,
                ViewPanY = View.ViewPanY,
                CrosshairVisible = View.CrosshairVisible,
                CrosshairPosition = View.CrosshairPosition,
            };
            ChartSurface surface = HeadlessChartRenderer.Render(canvas, Bars, options);

            // The input rules act against the geometry the painter built:
            // the view state syncs from the surface after every pass.
            View.PlotArea = surface.Panes[0].PlotArea;
            View.DisplayLimit = surface.DrawingSpaceDisplayLimit;
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream();
        data.SaveTo(stream);
        stream.Position = 0;
        using var image = new Bitmap(stream);
        context.DrawImage(image, new Rect(0, 0, width, height));
    }

    private void BuildContextMenu()
    {
        var contextMenu = new ContextMenu();
        contextMenu.Opening += (_, _) => SyncCrossHairCheck(contextMenu);

        foreach (string item in _menu.Items())
        {
            if (item == ChartContextMenu.SchemeItem)
            {
                var schemeMenu = new MenuItem { Header = item };
                foreach (string scheme in _menu.SchemeItems())
                {
                    string captured = scheme;
                    var schemeItem = new MenuItem { Header = scheme };
                    schemeItem.Click += (_, _) =>
                    {
                        _menu.ActivateScheme(captured);
                        InvalidateVisual();
                    };
                    schemeMenu.Items.Add(schemeItem);
                }

                contextMenu.Items.Add(schemeMenu);
            }
            else
            {
                string captured = item;
                var menuItem = new MenuItem { Header = item };
                menuItem.Click += (_, _) =>
                {
                    _menu.Activate(captured);
                    InvalidateVisual();
                };
                contextMenu.Items.Add(menuItem);
            }
        }

        ContextMenu = contextMenu;
    }

    private void SyncCrossHairCheck(ContextMenu contextMenu)
    {
        foreach (object? child in contextMenu.Items)
        {
            if (child is MenuItem menuItem
                && menuItem.Header as string == ChartContextMenu.CrossHairItem)
            {
                menuItem.IsChecked = _menu.CrossHairChecked;
            }
        }
    }

    private static Pt ToPt(Vector vector) => new((float)vector.X, (float)vector.Y);

    private static Pt ToPt(Point point) => new((float)point.X, (float)point.Y);

    private bool InsidePlotArea(Point position)
    {
        PixelRect plot = View.PlotArea;
        return position.X >= plot.X && position.X < plot.X + plot.Width
               && position.Y >= plot.Y && position.Y < plot.Y + plot.Height;
    }

    private Pt WindowCorner()
    {
        RectF window = View.DrawingSpaceWindow();
        return new Pt(window.X, window.Top);
    }
}
