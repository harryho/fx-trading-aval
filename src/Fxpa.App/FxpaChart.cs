using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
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
/// of its own. The one control it owns is the field a text is worded in,
/// shown where the session says the text stands. A session with no bars
/// is not left blank: the chart says there is nothing to draw, and why.
/// </summary>
public sealed class FxpaChart : Control
{
    // The field's own frame and padding: the typed wording starts where
    // the placed text will.
    private const double EntryInset = 5;

    private readonly ChartHostBinding _host = new();
    private readonly TextBox _entry = new()
    {
        IsVisible = false,
        MinWidth = 180,
        Padding = new Thickness(4, 2),
        BorderThickness = new Thickness(1),
        BorderBrush = Brushes.DodgerBlue,
        Background = Brushes.White,
        Foreground = Brushes.Black,
        PlaceholderText = "Type the note, then Enter",
    };

    private ChartContextMenu? _menu;
    private ChartSurface? _surface;
    private StillLayer? _still;
    private bool _wholeAsked;
    private bool _pointerAsked;
    private Cursor? _crosshair;
    private Cursor? _hand;
    private Cursor? _resize;
    private string? _splitting;
    private double _splitGrip;
    private bool _dragging;
    private Point _dragLast;
    private Point? _pointerAt;
    private bool _menuWithheld;
    private int _boundHeight;

    // A paint can ask for one more twice over: the view follows, and then the pointed bar.
    private const int RepaintsAtMost = 3;

    // How far the pointer goes with a button down before the press is a drag and no click.
    private const double DragSlop = 4;

    private Point? _pressedAt;
    private bool _pressDragged;
    private bool _pressBeforeDragged;

    // A press a close mark or a bar between panes took is the frame's,
    // and a pair with such a press in it is no double-click of the chart's.
    private bool _pressOnTheFrame;
    private bool _pressBeforeOnTheFrame;

    public FxpaChart()
    {
        // The chart is drawn rather than templated, so it wants room: it
        // asks for the smallest space a chart can be read in.
        MinWidth = 320;
        MinHeight = 240;

        // Escape and Delete reach the chart only while it holds the
        // keyboard focus.
        Focusable = true;

        VisualChildren.Add(_entry);
        LogicalChildren.Add(_entry);
        _entry.KeyDown += OnEntryKeyDown;
        _entry.LostFocus += (_, _) => CommitEntry();

        _host.Changed += OnHostChanged;
        BuildContextMenu();
        DoubleTapped += (_, e) =>
        {
            AnalysisSession? session = _host.Session;
            if (session is null || !ReferenceEquals(e.Source, this)
                || _pressBeforeDragged || _pressOnTheFrame || _pressBeforeOnTheFrame)
            {
                return;
            }

            // The session decides what the double-click is: the
            // crosshair's toggle, unless it lands on a drawing or belongs
            // to a build.
            session.Drawings.DoubleClicked(ToPt(e.GetPosition(this)));
            Repaint();
            ViewChanged?.Invoke(this);
        };
    }

    /// <summary>
    /// Raised when the trader changes what a menu shows a mark for: the
    /// crosshair, the scheme, or prices zoomed by hand.
    /// </summary>
    public event Action<FxpaChart>? ViewChanged;

    /// <summary>
    /// Raised with a pane's key when the trader presses the pane's close
    /// mark. The chart removes nothing itself.
    /// </summary>
    public event Action<string>? PaneCloseRequested;

    /// <summary>
    /// What the painter last drew: the panes, their titles and their
    /// close marks.
    /// </summary>
    public ChartSurface? Surface => _surface;

    /// <summary>
    /// How many times the part of the chart that stays while the
    /// pointer moves has been painted. A frame that only follows the
    /// pointer leaves the count as it was.
    /// </summary>
    public int StillPaints { get; private set; }

    /// <summary>
    /// Runs one of the chart menu's items, as a click on it does; the
    /// main menu, the tool row and the keys come through here.
    /// </summary>
    public void RunMenu(string item)
    {
        _menu?.Activate(item);
        Repaint();
        ViewChanged?.Invoke(this);
    }

    /// <summary>Changes the scheme, as a click on its menu item does.</summary>
    public void RunScheme(string name)
    {
        _menu?.ActivateScheme(name);
        Repaint();
        ViewChanged?.Invoke(this);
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

            if (_host.Session is { } left)
            {
                left.Drawings.Changed -= OnDrawingsChanged;
            }

            _host.Bind(value, HostHeight());
            if (value is not null)
            {
                // The hit rule measures a text with the painter's own font.
                value.Drawings.MeasureText = HeadlessChartRenderer.MeasureDrawingText;
                value.Drawings.Changed += OnDrawingsChanged;
            }

            _menu = value is null ? null : new ChartContextMenu(value.View, value.FitView, value.ZoomView);
            _surface = null;
            DropStill();
            BuildContextMenu();
            SyncDrawingState();
            Repaint();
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
        Repaint();
    }

    /// <summary>
    /// The field a text is worded in. It is shown, focused, at the point
    /// the text tool was clicked on, and at no other time.
    /// </summary>
    public TextBox TextEntry => _entry;

    /// <summary>The pointer the chart shows where the pointer now is.</summary>
    public DrawingPointer Pointer { get; private set; }

    /// <summary>
    /// Whether the pointer stands on a bar between two panes, or is
    /// dragging one: it then shows the up-and-down arrows.
    /// </summary>
    public bool PointerResizes { get; private set; }

    private ChartViewState? View => _host.Session?.View;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!ReferenceEquals(e.Source, this))
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(this);
        DrawingSet? drawings = _host.Session?.Drawings;
        if (point.Properties.IsRightButtonPressed)
        {
            // A right click with a tool armed puts the tool down; the
            // menu is for the click after it.
            _menuWithheld = drawings is not null && drawings.Disarm();
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        // A press that follows a drag starts a new click: the platform
        // counts two presses on one spot as a pair, and two drags from
        // one spot are not a double-click.
        _pressBeforeDragged = _pressDragged;
        _pressDragged = false;
        _pressedAt = e.GetPosition(this);
        int clicks = _pressBeforeDragged ? 1 : e.ClickCount;
        _pressBeforeOnTheFrame = _pressOnTheFrame;
        _pressOnTheFrame = false;

        if (PaneTitles.CloseAt(_surface, ToPt(e.GetPosition(this))) is { } pane)
        {
            _pressOnTheFrame = true;
            PaneCloseRequested?.Invoke(pane);
            return;
        }

        // A bar between panes is the chart's frame: it takes the press
        // whatever tool is armed. A double-click hands every pane its own
        // height back.
        if (PaneSplitters.At(_surface, ToPt(e.GetPosition(this))) is { } bar)
        {
            _pressOnTheFrame = true;
            if (clicks == 2)
            {
                if (_host.Session?.ResetPaneHeights() == true)
                {
                    _host.Refresh();
                    Repaint();
                }
            }
            else
            {
                // The bar keeps the row of it that was pressed under the
                // pointer, so it does not jump as the drag begins.
                _splitting = bar;
                _splitGrip = e.GetPosition(this).Y - BarTop(bar);
                e.Pointer.Capture(this);
            }

            SyncPointer();
            return;
        }

        // An armed tool or a drawing under the pointer takes the press;
        // otherwise it starts the pan.
        PressOutcome outcome = drawings is null
            ? PressOutcome.Pan
            : drawings.PointerPressed(
                ToPt(e.GetPosition(this)),
                clicks,
                keepSelection: e.KeyModifiers.HasFlag(KeyModifiers.Control),
                keepTool: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        if (outcome == PressOutcome.Pan)
        {
            _dragging = true;
            _dragLast = e.GetPosition(this);
        }
        else
        {
            Repaint();
        }

        SyncPointer();
    }

    // A pointer found over the chart again without a move, as when a menu opened over it closes, reads the bar under it at once.
    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (_pointerAt is null && _pressedAt is null)
        {
            OnPointerMoved(e);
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
        _pointerAt = position;
        if (_pressedAt is { } pressed
            && (Math.Abs(position.X - pressed.X) > DragSlop || Math.Abs(position.Y - pressed.Y) > DragSlop))
        {
            _pressDragged = true;
        }

        if (_splitting is { } bar)
        {
            int row = (int)Math.Round(position.Y - _splitGrip);
            if (_host.Session?.MoveSplitter(bar, row, HostHeight()) == true)
            {
                _host.Refresh();
                Repaint();
            }

            return;
        }

        DrawingSet? drawings = _host.Session?.Drawings;
        if (drawings is not null)
        {
            if (drawings.ArmedTool is not null && !_entry.IsVisible)
            {
                // The build needs Escape, so the pointer brings the focus
                // back from whichever control was clicked last.
                Focus();
            }

            if (drawings.PointerMoved(ToPt(position)))
            {
                Repaint();
            }
        }

        SyncPointer();

        // The titles read the bar the pointer stands over.
        if (!_dragging && _host.Session?.PointAt(UnderTheLine(position)) == true)
        {
            RepaintPointer();
        }

        // A press that wobbles within the slop is a click and drags
        // nothing; past it the drag takes the whole way from the press.
        if (_dragging && _pressDragged)
        {
            bool free = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            _host.Session?.DragView(ToPt(position - _dragLast), free);
            _dragLast = position;
            Repaint();
        }
        else if (view.CrosshairVisible)
        {
            // The crosshair is painted at the pointer's pixel, and goes
            // as the pointer leaves the plots' span.
            RepaintPointer();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerAt = null;
        bool previewGone = _host.Session?.Drawings.PointerLeft() == true;
        _host.Session?.PointAt(null);
        SyncPointer();
        if (previewGone)
        {
            Repaint();
        }
        else
        {
            RepaintPointer();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _splitting = null;
        SyncPointer();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Right && _menuWithheld)
        {
            // The base class opens the context menu on a right button's
            // release it finds unhandled.
            _menuWithheld = false;
            e.Handled = true;
        }

        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }

        _pressedAt = null;

        if (_splitting is not null)
        {
            _splitting = null;
            e.Pointer.Capture(null);
            SyncPointer();
            return;
        }

        _dragging = false;
        _host.Session?.Drawings.PointerReleased();
        SyncPointer();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        DrawingKey? key = e.Key switch
        {
            Key.Escape => DrawingKey.Escape,

            // In the text field Delete is the field's own key.
            Key.Delete when !_entry.IsVisible => DrawingKey.Delete,
            _ => null,
        };

        DrawingSet? drawings = _host.Session?.Drawings;
        if (key is null || drawings is null || !drawings.KeyPressed(key.Value))
        {
            return;
        }

        e.Handled = true;
        Repaint();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var modifiers = new GestureModifiers(
            e.KeyModifiers.HasFlag(KeyModifiers.Control),
            e.KeyModifiers.HasFlag(KeyModifiers.Shift));

        if (_host.Session?.WheelView((float)e.Delta.Y, modifiers, ToPt(e.GetPosition(this))) == true)
        {
            Repaint();
            if (_entry.IsVisible)
            {
                // The field stands on a bar and a price, which have moved.
                InvalidateArrange();
            }

            if (modifiers.Shift)
            {
                ViewChanged?.Invoke(this);
            }
        }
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
        AnalysisSession? session = _host.Session;
        if (binding is null || session is null)
        {
            return;
        }

        if (binding.Bars.Count == 0)
        {
            _surface = null;
            DropStill();
            RenderEmpty(context, session, width, height);
            return;
        }

        // Only a paint that nothing but the pointer asked for keeps the
        // still part: the window's own paints, and every other request,
        // draw the whole chart.
        bool keep = _pointerAsked && !_wholeAsked;
        _pointerAsked = false;
        _wholeAsked = false;

        // The view follows a new size, an owed fit is applied, and the
        // titles are pointed at the bar under a still pointer, against
        // the geometry the painter built: a frame painted before any of
        // them is painted again. By then the still part is the session
        // as it stands, and only a view that has moved since asks for
        // it again.
        bool followed = session.PricesFollowTheBars;
        bool stale = Paint(binding, session, width, height, keep, out SKPicture pointer);
        stale |= session.ApplyFit(binding);
        for (int again = 0; stale && again < RepaintsAtMost; again++)
        {
            pointer.Dispose();
            stale = Paint(binding, session, width, height, keep: true, out pointer);
        }

        if (followed != session.PricesFollowTheBars)
        {
            // The paint let a scale fixed by hand go: the marks that say
            // it is fixed are told after the frame.
            Dispatcher.UIThread.Post(() => ViewChanged?.Invoke(this));
        }

        context.Custom(new ChartFrame(new Rect(0, 0, width, height), _still!.Picture.Hold(), pointer));
    }

    /// <summary>
    /// A session with no bars: the scheme's background, and in the middle
    /// of it what is missing and the failure the session recorded.
    /// </summary>
    private static void RenderEmpty(DrawingContext context, AnalysisSession session, int width, int height)
    {
        SchemePalette palette = session.View.Appearance.Palette;
        context.FillRectangle(new SolidColorBrush(Color.Parse(palette.BackgroundFill)), new Rect(0, 0, width, height));

        WorkspaceFailure? failure = session.Snapshot().LastFailure;
        string message = "No bars to chart for " + session.Symbol
                         + (failure is null ? string.Empty : "\n" + failure.Sentence);
        var text = new FormattedText(
            message,
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            Typeface.Default,
            Chrome.FontSize,
            new SolidColorBrush(Color.Parse(palette.TitleColour)))
        {
            MaxTextWidth = Math.Max(1, width - Chrome.Em(4)),
            TextAlignment = TextAlignment.Center,
        };
        context.DrawText(text, new Point(Chrome.Em(2), Math.Max(0, (height - text.Height) / 2)));
    }

    /// <summary>
    /// One pass of a paint: the still part, kept when the caller lets
    /// it be and nothing it draws has moved, and the pointer's part
    /// over it. The answer is whether the pass left the frame stale.
    /// </summary>
    private bool Paint(
        SessionBinding binding, AnalysisSession session, int width, int height, bool keep, out SKPicture pointer)
    {
        ChartViewState view = session.View;
        var drawn = new StillDrawn(
            session, binding, width, height,
            view.ViewZoom, view.ViewPan, view.ViewZoomY, view.ViewPanY, view.Appearance);

        // The crosshair is where the pointer is: off the chart there is none.
        Pt? crosshairAt = view.CrosshairVisible && _pointerAt is { } pointed ? ToPt(pointed) : null;
        DataBoxContent? box = crosshairAt is null ? null : session.DataBoxContent();
        RenderOptions options;
        if (keep && _still is { } kept && kept.Drawn == drawn)
        {
            options = kept.Options with { CrosshairAt = crosshairAt, Titles = session.PaneTitles(), DataBox = box };
        }
        else
        {
            options = new RenderOptions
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
                CrosshairAt = crosshairAt,

                // One price is read to one number of places: the tag
                // writes what the title's four prices are written to.
                PriceFormat = Fxpa.Core.AppConst.MessageFormatFor(session.Symbol),
                Drawings = session.Drawings.Placements(),
                OrderMarks = session.OrderMarks(),
                Titles = session.PaneTitles(),
                DataBox = box,
                SplitterHeight = PaneSplitters.Height,
            };

            SKPicture picture = ChartPictures.RecordStill(binding.Bars, options, out ChartSurface geometry);
            DropStill();
            _still = new StillLayer(drawn, options, geometry, new SharedPicture(picture));
            StillPaints++;
        }

        pointer = ChartPictures.RecordPointer(_still.Geometry, binding.Bars, options, out ChartSurface surface);
        _surface = surface;

        // The input rules act against the geometry the painter built:
        // the session's view syncs from the surface after every pass.
        bool stale = session.SyncView(surface.Panes[0].PlotArea, surface.DrawingSpaceDisplayLimit);

        // Bars that have moved under a still pointer have put another
        // bar under it, and no pointer event says so.
        if (_pointerAt is { } at)
        {
            stale |= session.PointAt(UnderTheLine(at));
        }

        return stale;
    }

    private void Repaint()
    {
        _wholeAsked = true;
        InvalidateVisual();
    }

    /// <summary>
    /// Asks for a paint of what follows the pointer and nothing else:
    /// the crosshair, its tags, the times they stand on and the titles.
    /// </summary>
    private void RepaintPointer()
    {
        _pointerAsked = true;
        InvalidateVisual();
    }

    private void DropStill()
    {
        _still?.Picture.Release();
        _still = null;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        // Off the window no frame is drawn from the kept picture, and
        // it is not left for the collector to find.
        DropStill();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_entry.IsVisible && _host.Session?.Drawings.TextEntry is { } at)
        {
            // The field stays on the chart however near the edge it was
            // asked for.
            Size size = _entry.DesiredSize;
            double x = Math.Clamp(at.X - EntryInset, 0, Math.Max(0, finalSize.Width - size.Width));
            double y = Math.Clamp(at.Y - EntryInset, 0, Math.Max(0, finalSize.Height - size.Height));
            _entry.Arrange(new Rect(x, y, size.Width, size.Height));
        }

        return finalSize;
    }

    private void OnHostChanged(ChartHostBinding host) => Repaint();

    private void OnDrawingsChanged(DrawingSet drawings)
    {
        SyncDrawingState();
        Repaint();
    }

    /// <summary>
    /// Shows the text field while the session has a text being worded and
    /// hides it when it has none. The keys go with it: to the field when
    /// it opens, and back to the chart when it closes with them.
    /// </summary>
    private void SyncDrawingState()
    {
        bool wording = _host.Session?.Drawings.TextEntry is not null;
        if (wording && !_entry.IsVisible)
        {
            _entry.Text = string.Empty;
            _entry.IsVisible = true;
            InvalidateArrange();
            _entry.Focus();
        }
        else if (!wording && _entry.IsVisible)
        {
            bool heldTheKeys = _entry.IsFocused;
            _entry.IsVisible = false;
            if (heldTheKeys)
            {
                Focus();
            }
        }

        SyncPointer();
    }

    private void OnEntryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        CommitEntry();
        e.Handled = true;
    }

    /// <summary>
    /// Hands the typed wording to the session. Enter does, and so does
    /// the field losing the keys - a click anywhere else - so what was
    /// typed is not thrown away; Escape cancels through the chart's keys.
    /// </summary>
    private void CommitEntry()
    {
        if (_host.Session?.Drawings.CommitText(_entry.Text ?? string.Empty) == true)
        {
            Repaint();
        }
    }

    private void SyncPointer()
    {
        // A pan in progress sweeps over drawings it is not about to pick.
        DrawingSet? drawings = _host.Session?.Drawings;
        bool resizes = _splitting is not null
                       || (!_dragging && _pointerAt is { } at && PaneSplitters.At(_surface, ToPt(at)) is not null);
        DrawingPointer pointer = drawings is null || _pointerAt is null || _dragging || resizes
            ? DrawingPointer.Arrow
            : OverCloseMark() ? DrawingPointer.Hand : drawings.PointerOver(ToPt(_pointerAt.Value));
        if (pointer == Pointer && resizes == PointerResizes)
        {
            return;
        }

        Pointer = pointer;
        PointerResizes = resizes;
        ToolTip.SetTip(this, pointer == DrawingPointer.Hand && OverCloseMark() ? "Remove this indicator" : null);
        Cursor = resizes
            ? _resize ??= new Cursor(StandardCursorType.SizeNorthSouth)
            : pointer switch
            {
                DrawingPointer.Crosshair => _crosshair ??= new Cursor(StandardCursorType.Cross),
                DrawingPointer.Hand => _hand ??= new Cursor(StandardCursorType.Hand),
                _ => null,
            };
    }

    private double BarTop(string paneKey)
    {
        foreach (PaneSurface pane in _surface?.Panes ?? Array.Empty<PaneSurface>())
        {
            if (pane.Key == paneKey && pane.Splitter is { } bar)
            {
                return bar.Y;
            }
        }

        return 0;
    }

    private bool OverCloseMark()
        => _pointerAt is { } at && PaneTitles.CloseAt(_surface, ToPt(at)) is not null;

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
                        Repaint();
                        ViewChanged?.Invoke(this);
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
                    Repaint();
                    ViewChanged?.Invoke(this);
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

    /// <summary>
    /// What the still part was painted from, as far as a paint can
    /// tell by looking. A drawing, an order or a bar that changes is
    /// told to the chart, which then asks for the whole of itself.
    /// </summary>
    private readonly record struct StillDrawn(
        AnalysisSession Session,
        SessionBinding Binding,
        int Width,
        int Height,
        float Zoom,
        float Pan,
        float ZoomY,
        float PanY,
        SchemeAppearance Appearance);

    private sealed record StillLayer(StillDrawn Drawn, RenderOptions Options, ChartSurface Geometry, SharedPicture Picture);

    private static Pt ToPt(Vector vector) => new((float)vector.X, (float)vector.Y);

    private static Pt ToPt(Point point) => new((float)point.X, (float)point.Y);

    /// <summary>
    /// The pointer's pixel while the crosshair's upright line would stand
    /// there, switched on or not: the titles read that line's bar, and
    /// the newest bar everywhere else.
    /// </summary>
    private Pt? UnderTheLine(Point position)
        => _surface is { } surface && CrosshairLayout.Stands(surface, ToPt(position)) ? ToPt(position) : null;
}
