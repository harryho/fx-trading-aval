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
using Fxpa.Core.Drawings;
using Fxpa.Core.Session;
using Fxpa.Render;
using SkiaSharp;

// The framework's names for these two stay reachable under their
// qualified names; the file's plain names are the rewrite's own.
using RenderOptions = Fxpa.Render.RenderOptions;
using PixelRect = Fxpa.Core.Charting.PixelRect;

namespace Fxpa.App;

/// <summary>
/// The chart control: it hosts the core's view state and maps pointer,
/// wheel, key and menu events onto the core's rules. Every pixel comes
/// from the render layer's painter; this class does no chart arithmetic
/// of its own.
/// </summary>
public sealed class FxpaChart : Control
{
    private readonly ChartHostBinding _host = new();
    private ChartContextMenu? _menu;
    private bool _dragging;
    private Point _dragLast;
    private int _boundHeight;

    public FxpaChart()
    {
        // The chart is drawn rather than templated, so it wants room: it
        // asks for the smallest space a chart can be read in.
        MinWidth = 320;
        MinHeight = 240;

        // Escape, Delete and typed text reach the chart only while it
        // holds the keyboard focus.
        Focusable = true;

        _host.Changed += OnHostChanged;
        BuildContextMenu();
        DoubleTapped += (_, e) =>
        {
            AnalysisSession? session = _host.Session;
            if (session is null)
            {
                return;
            }

            // The session decides what the double-click is: a selection,
            // or the crosshair's toggle when it lands on no drawing.
            session.Drawings.DoubleClicked(
                ToPt(e.GetPosition(this)),
                e.KeyModifiers.HasFlag(KeyModifiers.Control));
            InvalidateVisual();
        };
    }

    /// <summary>
    /// The session this control draws. The chart state belongs to the
    /// session, so the control reads and writes the bound session's state
    /// and keeps no copy of its own.
    /// </summary>
    public AnalysisSession? Session
    {
        get => _host.Session;
        set
        {
            if (ReferenceEquals(_host.Session, value))
            {
                return;
            }

            _host.Bind(value, HostHeight());
            if (value is not null)
            {
                // The hit rule measures a text with the painter's own font.
                value.Drawings.MeasureText = HeadlessChartRenderer.MeasureDrawingText;
            }

            _menu = value is null ? null : new ChartContextMenu(value.View, value.FitView);
            BuildContextMenu();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// The binding the control draws: the session's price series, its
    /// indicators' series and the panes they are drawn in.
    /// </summary>
    public SessionBinding? Binding => _host.Binding;

    /// <summary>
    /// Reads the bound session's binding again, so a change the session
    /// does not announce - an edited colour - reaches the pixels. The
    /// binding itself stays in the core's chart host.
    /// </summary>
    public void Refresh()
    {
        _host.Refresh();
        InvalidateVisual();
    }

    private ChartViewState? View => _host.Session?.View;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerPoint point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        // An armed tool or a selected drawing under the pointer takes the
        // press; otherwise it starts the pan.
        PressOutcome outcome = _host.Session is null
            ? PressOutcome.Pan
            : _host.Session.Drawings.PointerPressed(ToPt(e.GetPosition(this)), e.ClickCount);
        if (outcome == PressOutcome.Pan)
        {
            _dragging = true;
            _dragLast = e.GetPosition(this);
        }
        else
        {
            InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        ChartViewState? view = View;
        if (view is null)
        {
            return;
        }

        Point position = e.GetPosition(this);
        DrawingSet? drawings = _host.Session?.Drawings;
        if (drawings is not null)
        {
            if (drawings.ArmedTool is not null)
            {
                // The build needs the keys, so the pointer brings the
                // focus back from whichever control was clicked last.
                Focus();
            }

            if (drawings.PointerMoved(ToPt(position)))
            {
                InvalidateVisual();
            }
        }

        if (_dragging)
        {
            Vector delta = position - _dragLast;
            bool applyLimit = view.LimitedView
                              && !e.KeyModifiers.HasFlag(KeyModifiers.Control);
            view.Pan(ToPt(delta), applyLimit);

            // The prices follow the bars a pan brings into view.
            _host.Session?.FitPrices();
            _dragLast = position;
            InvalidateVisual();
        }
        else if (view.CrosshairVisible && InsidePlotArea(position))
        {
            // The crosshair follows the pointer: the core's inverse rule
            // turns the pointer's pixel into the drawing point the painter
            // draws at.
            view.CrosshairPosition = view.DrawingPointAt(ToPt(position));
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        _host.Session?.Drawings.PointerReleased();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        DrawingKey? key = e.Key switch
        {
            Key.Escape => DrawingKey.Escape,
            Key.Enter => DrawingKey.Enter,
            Key.Back => DrawingKey.Backspace,
            Key.Delete => DrawingKey.Delete,
            _ => null,
        };

        DrawingSet? drawings = _host.Session?.Drawings;
        if (key is null || drawings is null || !drawings.KeyPressed(key.Value))
        {
            return;
        }

        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        DrawingSet? drawings = _host.Session?.Drawings;
        if (drawings is null || e.Text is null || !drawings.TextTyped(e.Text))
        {
            return;
        }

        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ChartViewState? view = View;
        if (view is null)
        {
            return;
        }

        Point position = e.GetPosition(this);
        var modifiers = new GestureModifiers(
            e.KeyModifiers.HasFlag(KeyModifiers.Control),
            e.KeyModifiers.HasFlag(KeyModifiers.Shift));

        WheelDecision decision = WheelDispatch.Decide(
            view,
            (float)e.Delta.Y,
            modifiers,
            ToPt(position));

        if (decision.Action == WheelAction.None)
        {
            return;
        }

        switch (decision.Action)
        {
            case WheelAction.Pan:
                view.Pan(decision.PanVector, applySpaceLimit: true);
                break;
            case WheelAction.ZoomHorizontal:
                view.Zoom(decision.Anchor, decision.Scale);
                break;
            case WheelAction.ZoomVertical:
                view.ZoomVertical(decision.Anchor, decision.Scale);
                break;
            case WheelAction.ZoomBoth:
                view.Zoom(decision.Anchor, decision.Scale);
                view.ZoomVertical(decision.Anchor, decision.Scale);
                break;
        }

        // A step that moved or scaled the view across changed the bars in
        // view, and the prices follow them. A vertical zoom alone is the
        // trader's own and stays until the next such step.
        if (decision.Action != WheelAction.ZoomVertical)
        {
            _host.Session?.FitPrices();
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        int width = (int)Math.Ceiling(Bounds.Width);
        int height = (int)Math.Ceiling(Bounds.Height);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        // The panes' heights follow the host's, so a host that changes
        // size binds again.
        if (_host.Session is not null && _boundHeight != height)
        {
            _boundHeight = height;
            _host.Resize(height);
        }

        SessionBinding? binding = _host.Binding;
        ChartViewState? view = View;
        if (binding is null || view is null || binding.Bars.Count == 0)
        {
            return;
        }

        SKBitmap bitmap = Paint(binding, view, width, height, out bool followed);
        try
        {
            // The view follows a new size, and an owed fit is applied,
            // against the geometry the painter built: a frame painted
            // before either is painted again.
            bool fitted = _host.Session is not null && _host.Session.ApplyFit(binding);
            if (followed || fitted)
            {
                bitmap.Dispose();
                bitmap = Paint(binding, view, width, height, out _);
            }

            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = new MemoryStream();
            data.SaveTo(stream);
            stream.Position = 0;
            using var image = new Bitmap(stream);
            context.DrawImage(image, new Rect(0, 0, width, height));
        }
        finally
        {
            bitmap.Dispose();
        }
    }

    private SKBitmap Paint(SessionBinding binding, ChartViewState view, int width, int height, out bool followed)
    {
        var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            var options = new RenderOptions
            {
                Width = width,
                Height = height,
                FirstBar = 0,
                BarCount = binding.Bars.Count,
                BarWidth = view.Appearance.ItemWidth,
                ItemMargin = view.Appearance.ItemMargin,
                FontSize = view.Appearance.AxisLabelFontSize,
                Palette = view.Appearance.Palette,
                Overlays = binding.Overlays,
                Panes = binding.Panes,
                ViewZoom = view.ViewZoom,
                ViewPan = view.ViewPan,
                ViewZoomY = view.ViewZoomY,
                ViewPanY = view.ViewPanY,
                CrosshairVisible = view.CrosshairVisible,
                CrosshairPosition = view.CrosshairPosition,
                Drawings = _host.Session?.Drawings.Placements() ?? Array.Empty<DrawingPlacement>(),
            };

            ChartSurface surface = HeadlessChartRenderer.Render(canvas, binding.Bars, options);

            // The input rules act against the geometry the painter built:
            // the view state syncs from the surface after every pass.
            followed = view.SyncGeometry(surface.Panes[0].PlotArea, surface.DrawingSpaceDisplayLimit);
        }

        return bitmap;
    }

    private void OnHostChanged(ChartHostBinding host) => InvalidateVisual();

    private int HostHeight() => (int)Math.Ceiling(Bounds.Height);

    private void BuildContextMenu()
    {
        var contextMenu = new ContextMenu();
        contextMenu.Opening += (_, _) => SyncCrossHairCheck(contextMenu);

        ChartContextMenu? menu = _menu;
        if (menu is null)
        {
            ContextMenu = contextMenu;
            return;
        }

        foreach (string item in menu.Items())
        {
            if (item == ChartContextMenu.SchemeItem)
            {
                var schemeMenu = new MenuItem { Header = item };
                foreach (string scheme in menu.SchemeItems())
                {
                    string captured = scheme;
                    var schemeItem = new MenuItem { Header = scheme };
                    schemeItem.Click += (_, _) =>
                    {
                        menu.ActivateScheme(captured);
                        InvalidateVisual();
                    };
                    schemeMenu.Items.Add(schemeItem);
                }

                contextMenu.Items.Add(schemeMenu);
            }
            else
            {
                string captured = item;
                var menuItem = new MenuItem { Header = captured };
                menuItem.Click += (_, _) =>
                {
                    menu.Activate(captured);

                    // The menu's zooms change the bars in view as the
                    // wheel's do, and the prices follow them.
                    if (captured is ChartContextMenu.ZoomInItem or ChartContextMenu.ZoomOutItem)
                    {
                        _host.Session?.FitPrices();
                    }

                    InvalidateVisual();
                };
                contextMenu.Items.Add(menuItem);
            }
        }

        ContextMenu = contextMenu;
    }

    private void SyncCrossHairCheck(ContextMenu contextMenu)
    {
        bool checked_ = _menu?.CrossHairChecked == true;
        foreach (object? child in contextMenu.Items)
        {
            if (child is MenuItem menuItem
                && menuItem.Header as string == ChartContextMenu.CrossHairItem)
            {
                menuItem.IsChecked = checked_;
            }
        }
    }

    private static Pt ToPt(Vector vector) => new((float)vector.X, (float)vector.Y);

    private static Pt ToPt(Point point) => new((float)point.X, (float)point.Y);

    private bool InsidePlotArea(Point position)
    {
        ChartViewState? view = View;
        if (view is null)
        {
            return false;
        }

        PixelRect plot = view.PlotArea;
        return position.X >= plot.X && position.X < plot.X + plot.Width
               && position.Y >= plot.Y && position.Y < plot.Y + plot.Height;
    }
}
