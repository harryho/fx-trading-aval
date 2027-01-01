using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fxpa.App;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Session;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// The shown window as a trader's hands and eyes reach it: clicks, keys
/// and text are delivered to the window as input, and what is read back
/// is what is drawn. One stage for every fact that works the window.
/// Set FXPA_WORKFLOW_SHOTS to a folder to have each step's frame saved
/// there as a picture.
/// </summary>
internal sealed class WindowStage
{
    private readonly string _shots;
    private int _shot;

    public WindowStage(Window window, WorkspaceControl workspace, AnalysisSession session, string shots)
    {
        Window = window;
        Workspace = workspace;
        Session = session;
        _shots = shots;
    }

    public Window Window { get; }

    public WorkspaceControl Workspace { get; }

    public AnalysisSession Session { get; }

    public ReadingPanel Open => Workspace.OrdersPanel;

    public ReadingPanel Closed => Workspace.StatisticsPanel;

    public string Note => Workspace.TradeNoteText;

    /// <summary>The order marks the chart last painted.</summary>
    public IReadOnlyList<OrderMarkShape> Marks => Workspace.Chart.Surface!.Panes[0].OrderMarks;

    /// <summary>How many pixels of the plot lie right of the newest bar's right edge.</summary>
    public float Room
    {
        get
        {
            ChartViewState view = Session.View;
            return view.PlotArea.Right - view.PixelAt(new Pt(Session.Bars.Count * view.Pitch, 0f)).X;
        }
    }

    public FxpaChart Chart => Workspace.Chart;

    /// <summary>A control's place in the window.</summary>
    public Rect Placed(Control control)
        => new(control.TranslatePoint(new Point(0, 0), Window)!.Value, control.Bounds.Size);

    /// <summary>The price plot's place in the window.</summary>
    public Rect Plot
    {
        get
        {
            Fxpa.Core.Charting.PixelRect plot = Session.View.PlotArea;
            Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
            return new Rect(origin.X + plot.X, origin.Y + plot.Y, plot.Width, plot.Height);
        }
    }

    /// <summary>The plot of a pane of the chart as it was last painted, in the window: the prices' is the first.</summary>
    public Rect PanePlot(int pane)
    {
        Settle();
        Fxpa.Core.Charting.PixelRect plot = Chart.Surface!.Panes[pane].PlotArea;
        Point origin = Chart.TranslatePoint(new Point(0, 0), Window)!.Value;
        return new Rect(origin.X + plot.X, origin.Y + plot.Y, plot.Width, plot.Height);
    }

    /// <summary>A window point inside the price plot, by fractions of its size.</summary>
    public Point InPlot(double across, double down)
    {
        Rect plot = Plot;
        return new Point(Math.Round(plot.X + plot.Width * across), Math.Round(plot.Y + plot.Height * down));
    }

    public void Key(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPressQwerty(key, modifiers);
        Window.KeyReleaseQwerty(key, modifiers);
        Settle();
    }

    /// <summary>Turns the wheel with the pointer at a point: away from the trader for a turn above nought.</summary>
    public void Wheel(Point at, double turns)
    {
        Move(at);
        Window.MouseWheel(at, new Vector(0, turns));
        Settle();
    }

    /// <summary>How many pixels of an area of the window's frame are exactly a colour.</summary>
    public int Pixels(Rect area, string colour)
    {
        Dispatcher.UIThread.RunJobs();
        using WriteableBitmap frame = Window.CaptureRenderedFrame()!;
        using ILockedFramebuffer pixels = frame.Lock();
        Color wanted = Color.Parse(colour);
        bool blueFirst = pixels.Format == PixelFormat.Bgra8888;
        int found = 0;
        for (int y = (int)Math.Ceiling(area.Y); y < (int)Math.Floor(area.Bottom); y++)
        {
            for (int x = (int)Math.Ceiling(area.X); x < (int)Math.Floor(area.Right); x++)
            {
                int at = (y * pixels.RowBytes) + (x * 4);
                byte first = Marshal.ReadByte(pixels.Address, at);
                byte green = Marshal.ReadByte(pixels.Address, at + 1);
                byte third = Marshal.ReadByte(pixels.Address, at + 2);
                found += (blueFirst ? third : first) == wanted.R && green == wanted.G
                         && (blueFirst ? first : third) == wanted.B
                    ? 1
                    : 0;
            }
        }

        return found;
    }

    /// <summary>The pixels of an area of the window's frame as it is drawn now, row after row.</summary>
    public int[] Snapshot(Rect area)
    {
        Dispatcher.UIThread.RunJobs();
        using WriteableBitmap frame = Window.CaptureRenderedFrame()!;
        using ILockedFramebuffer pixels = frame.Lock();
        var taken = new List<int>();
        for (int y = (int)Math.Ceiling(area.Y); y < (int)Math.Floor(area.Bottom); y++)
        {
            for (int x = (int)Math.Ceiling(area.X); x < (int)Math.Floor(area.Right); x++)
            {
                taken.Add(Marshal.ReadInt32(pixels.Address, (y * pixels.RowBytes) + (x * 4)));
            }
        }

        return taken.ToArray();
    }

    /// <summary>Charts a symbol by a click on its row of the tool row's drop-down.</summary>
    public void ChooseSymbol(Symbol symbol)
    {
        ComboBox chooser = Workspace.SessionChooser;
        Click(chooser);
        Assert.True(chooser.IsDropDownOpen, "the symbol drop-down did not open");
        Control? row = chooser.ContainerFromIndex(Workspace.Editor.Symbols.ToList().IndexOf(symbol));
        Assert.NotNull(row);
        Click(row!);
    }

    /// <summary>Walks the menu bar by clicks, down to the last item named.</summary>
    public MenuItem ChooseFromMenu(params string[] path)
    {
        ItemsControl parent = Workspace.MenuBar;
        MenuItem? item = null;
        foreach (string header in path)
        {
            item = parent.Items.OfType<MenuItem>()
                .FirstOrDefault(entry => (entry.Header as string)?.Replace("_", string.Empty) == header);
            Assert.True(item is not null, $"the menu has no item '{header}'");
            Click(item!);
            parent = item!;
        }

        return item!;
    }

    public void Click(Point at)
    {
        Window.MouseMove(at);
        Window.MouseDown(at, MouseButton.Left);
        Window.MouseUp(at, MouseButton.Left);
        Settle();
    }

    public Point Centre(Control control)
        => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;

    public void Click(Control control) => Click(Centre(control));

    /// <summary>
    /// A double-click as the platform counts one, however long the host
    /// takes between its two presses: the platform's clock for the
    /// first press is brought up to the second's, and a press made
    /// earlier is forgotten, so the first press starts the pair.
    /// </summary>
    public static void DoubleClick(Window window, Point at)
    {
        window.MouseMove(at);
        ForgetTheLastPress(window);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        CountTheNextPressWithTheLast(window);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    public void DoubleClick(Point at) => DoubleClick(Window, at);

    public void DoubleClick(Control control) => DoubleClick(Window, Centre(control));

    /// <summary>
    /// Makes the next press a new click and not the second of a pair,
    /// as a pause longer than the platform's double-click time does.
    /// </summary>
    public static void ForgetTheLastPress(Window window) => SetOnTheMouse(window, "_lastClickRect", default(Rect));

    /// <summary>
    /// Makes the next press on the last one's spot the second of a
    /// pair, as a press inside the platform's double-click time is.
    /// </summary>
    public static void CountTheNextPressWithTheLast(Window window)
    {
        object backend = window.PlatformImpl!;
        object now = backend.GetType().GetProperty("Timestamp", Hidden)!.GetValue(backend)!;
        SetOnTheMouse(window, "_lastClickTime", now);
    }

    private const System.Reflection.BindingFlags Hidden =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    private static void SetOnTheMouse(Window window, string field, object value)
    {
        object backend = window.PlatformImpl!;
        object mouse = backend.GetType().GetProperty("MouseDevice", Hidden)!.GetValue(backend)!;
        typeof(MouseDevice).GetField(field, Hidden)!.SetValue(mouse, value);
    }

    /// <summary>Clicks into a box, and types over all that it holds.</summary>
    public void Type(TextBox box, string text)
    {
        Click(box);
        Assert.True(box.IsFocused, "the click did not put the caret in the box");
        Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        Window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.Control);
        if (text.Length == 0)
        {
            Window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
            Window.KeyReleaseQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        }
        else
        {
            Window.KeyTextInput(text);
        }

        Settle();
        Assert.Equal(text, box.Text ?? string.Empty);
    }

    public int Pulse(int times = 1)
    {
        int played = 0;
        for (int i = 0; i < times; i++)
        {
            played += Workspace.ReplayPulse();
        }

        Settle();
        return played;
    }

    /// <summary>Whether the whole of a control lies inside the window, where a pointer can reach it.</summary>
    public bool IsOnTheWindow(Control control)
    {
        Point? corner = control.TranslatePoint(new Point(0, 0), Window);
        return control.IsEffectivelyVisible && corner is { } at
               && at.X >= 0 && at.Y >= 0
               && at.X + control.Bounds.Width <= Window.ClientSize.Width + 0.5
               && at.Y + control.Bounds.Height <= Window.ClientSize.Height + 0.5;
    }

    /// <summary>The one shown block of text that holds a sentence.</summary>
    public TextBlock Drawn(string sentence)
        => Workspace.GetVisualDescendants().OfType<TextBlock>()
            .Single(block => (block.Inlines is { Count: > 0 } runs ? runs.Text : block.Text) == sentence
                             && block.IsEffectivelyVisible);

    /// <summary>A block's text as it is drawn: whole, or cut short and ending in an ellipsis.</summary>
    public string Written(TextBlock block)
        => string.Concat(block.TextLayout.TextLines.SelectMany(line => line.TextRuns).Select(run => run.Text.ToString()));

    /// <summary>A block's lines as they are drawn, each whole or cut short and ending in an ellipsis.</summary>
    public string[] WrittenLines(TextBlock block)
        => block.TextLayout.TextLines
            .Select(line => string.Concat(line.TextRuns.Select(run => run.Text.ToString())).TrimEnd('\r', '\n'))
            .ToArray();

    /// <summary>A table's sideways scroller: the headers and the rows move in it together.</summary>
    public ScrollViewer Across(ReadingPanel panel) => panel.GetVisualDescendants().OfType<ScrollViewer>().First();

    /// <summary>The rows' own scroller, under the headers.</summary>
    public ScrollViewer Rows(ReadingPanel panel) => panel.GetVisualDescendants().OfType<ScrollViewer>().ElementAt(1);

    /// <summary>Whether a table is wider than the room it has.</summary>
    public bool ScrollsSideways(ReadingPanel panel) => Across(panel).Extent.Width > Across(panel).Viewport.Width + 0.5;

    /// <summary>How many of a table's rows are whole in the rows' view, and how many its edge cuts.</summary>
    public (int Whole, int Cut) RowsShown(ReadingPanel panel)
    {
        ScrollViewer rows = Rows(panel);
        double top = rows.TranslatePoint(new Point(0, 0), Window)!.Value.Y;
        double bottom = top + rows.Viewport.Height;
        int whole = 0;
        int cut = 0;
        for (int row = 0; row < panel.RowCount; row++)
        {
            var line = (Control)panel.CellBox(row, 0)!.Parent!;
            double from = line.TranslatePoint(new Point(0, 0), Window)!.Value.Y;
            double to = from + line.Bounds.Height;
            if (from >= top - 0.5 && to <= bottom + 0.5)
            {
                whole++;
            }
            else if (to > top + 0.5 && from < bottom - 0.5)
            {
                cut++;
            }
        }

        return (whole, cut);
    }

    /// <summary>How many of the rows given are whole in a scroller's view, and how many its edge cuts.</summary>
    public (int Whole, int Cut) RowsIn(ScrollViewer view, IEnumerable<Control> rows)
    {
        double top = Top(view);
        double bottom = top + view.Viewport.Height;
        int whole = 0;
        int cut = 0;
        foreach (Control row in rows)
        {
            double from = Top(row);
            double to = from + row.Bounds.Height;
            if (from >= top - 0.5 && to <= bottom + 0.5)
            {
                whole++;
            }
            else if (to > top + 0.5 && from < bottom - 0.5)
            {
                cut++;
            }
        }

        return (whole, cut);
    }

    /// <summary>The headers of the columns a table shows, in their order.</summary>
    public IReadOnlyList<string> ShownHeaders(ReadingPanel panel)
        => panel.Headers.Where((_, column) => panel.ShowsColumn(column) && panel.HeaderText(column)!.IsEffectivelyVisible).ToList();

    /// <summary>Every shown header of a table and every shown cell of one row, as each is drawn against what it holds.</summary>
    public IEnumerable<(string Held, string Drawn)> HeadersAndCells(ReadingPanel panel, int row)
    {
        for (int column = 0; column < panel.Headers.Count; column++)
        {
            if (!panel.ShowsColumn(column))
            {
                Assert.False(panel.CellBox(row, column)!.IsEffectivelyVisible, "a column left out still draws its cell");
                continue;
            }

            yield return (panel.Headers[column], Written(panel.HeaderText(column)!));
            var cell = (TextBlock)panel.CellBox(row, column)!.Child!;
            yield return (cell.Text ?? string.Empty, Written(cell));
        }
    }

    /// <summary>Whether a box shows all it holds: none of its text lies outside the box's own view of it.</summary>
    public bool ShowsItsTextWhole(TextBox box)
    {
        TextPresenter text = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        ScrollViewer view = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
        return text.TextLayout.WidthIncludingTrailingWhitespace <= view.Viewport.Width + 0.5
               && view.Extent.Width <= view.Viewport.Width + 0.5;
    }

    /// <summary>The colour a block of text, or a tab's caption, is written in.</summary>
    public Color Ink(Control written)
        => ((ISolidColorBrush)(written is TextBlock block
            ? block.Foreground!
            : written.GetVisualDescendants().OfType<TextBlock>().First().Foreground!)).Color;

    /// <summary>The colour of the chrome's plain words.</summary>
    public Color PlainInk => ((ISolidColorBrush)Workspace.Foreground!).Color;

    /// <summary>The colour a table's cell is written in where it has one of its own.</summary>
    public Color? CellInk(ReadingPanel panel, int row, int column) => (panel.CellInk(row, column) as ISolidColorBrush)?.Color;

    /// <summary>The colour the open orders' total is written in where it has one of its own.</summary>
    public Color? TotalInk => (Workspace.OpenTotalInk as ISolidColorBrush)?.Color;

    /// <summary>Whether a table paints nothing behind any of its cells.</summary>
    public bool FillsNoCell(ReadingPanel panel)
        => !panel.GetLogicalDescendants().OfType<Border>().Any(box => box.Background is not null);

    /// <summary>
    /// How many of a control's pixels the window draws in a colour.
    /// A letter's edge is blended with what is behind it, and its
    /// stems are the colour itself, so the count is of the stems.
    /// </summary>
    public int Inked(Control control, Color colour) => InkedPixels(control, colour).Count;

    /// <summary>The window's pixels of a control that are drawn in a colour.</summary>
    public List<PixelPoint> InkedPixels(Control control, Color colour)
    {
        Dispatcher.UIThread.RunJobs();
        using WriteableBitmap frame = Window.CaptureRenderedFrame()!;
        using ILockedFramebuffer pixels = frame.Lock();
        bool blueFirst = pixels.Format == PixelFormat.Bgra8888;
        int top = (int)Math.Ceiling(Bottom(control) - control.Bounds.Height);
        var inked = new List<PixelPoint>();
        for (int y = top; y < (int)Math.Floor(Bottom(control)); y++)
        {
            for (int x = (int)Math.Ceiling(Left(control)); x < (int)Math.Floor(Right(control)); x++)
            {
                int at = y * pixels.RowBytes + x * 4;
                byte first = Marshal.ReadByte(pixels.Address, at);
                byte green = Marshal.ReadByte(pixels.Address, at + 1);
                byte third = Marshal.ReadByte(pixels.Address, at + 2);
                if (Math.Abs((blueFirst ? third : first) - colour.R) <= 4
                    && Math.Abs(green - colour.G) <= 4
                    && Math.Abs((blueFirst ? first : third) - colour.B) <= 4)
                {
                    inked.Add(new PixelPoint(x, y));
                }
            }
        }

        return inked;
    }

    /// <summary>The colour of the ticket's labels: the chrome's muted text.</summary>
    public Color MutedInk
        => Ink(((Panel)Workspace.TicketLots.Parent!).Children.OfType<TextBlock>().First());

    public double Left(Control control) => control.TranslatePoint(new Point(0, 0), Window)!.Value.X;

    public double Top(Control control) => control.TranslatePoint(new Point(0, 0), Window)!.Value.Y;

    public void Move(Point to)
    {
        Window.MouseMove(to);
        Settle();
    }

    /// <summary>
    /// Presses at one point, carries the pointer to another by way
    /// of a point between, and lets go there. The window is laid out
    /// after each step, as it is between two moves of a hand.
    /// </summary>
    public void Drag(Point from, Point to)
    {
        Move(from);
        Window.MouseDown(from, MouseButton.Left);
        Move(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        Move(to);
        Window.MouseUp(to, MouseButton.Left);
        Settle();
    }

    /// <summary>Gives the window a new size. A headless window has no frame to drag, so the size is set.</summary>
    public void Resize(double width, double height)
    {
        Window.Width = width;
        Window.Height = height;
        Settle();
        Settle();
    }

    /// <summary>The scroll bar of a table's rows, where it is shown.</summary>
    public ScrollBar? RowsBar(ReadingPanel panel)
        => Rows(panel).GetVisualDescendants().OfType<ScrollBar>()
            .SingleOrDefault(found => found.Orientation == Orientation.Vertical && found.IsEffectivelyVisible);

    public static Color Colour(IBrush brush) => ((ISolidColorBrush)brush).Color;

    public double Right(Control control) => Left(control) + control.Bounds.Width;

    public double Bottom(Control control)
        => control.TranslatePoint(new Point(0, control.Bounds.Height), Window)!.Value.Y;

    /// <summary>Where a shot leaves the pointer: off the window.</summary>
    public static readonly Point Parked = new(-40, -40);

    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Window.CaptureRenderedFrame()?.Dispose();
    }

    /// <summary>
    /// Takes the window's frame, and saves it where FXPA_WORKFLOW_SHOTS
    /// names a folder. A pointer resting on anything but the chart is
    /// first carried off the window: a frame taken while it rests on a
    /// control would carry that control's hover shade, or its tooltip,
    /// by the clock and not by the fact. On the chart it stays, where
    /// the crosshair and the previews it draws are what the frame is for.
    /// </summary>
    public void Shot(string step) => Shot(step, Window);

    /// <summary>Takes the frame of a window the stage's own opened over it, a dialog's.</summary>
    public void Shot(string step, Window of)
    {
        Dispatcher.UIThread.RunJobs();
        if (Window.IsPointerOver && !Chart.IsPointerOver)
        {
            Window.MouseMove(Parked);
        }

        Dispatcher.UIThread.RunJobs();
        using WriteableBitmap? frame = of.CaptureRenderedFrame();
        Assert.NotNull(frame);

        string? folder = Environment.GetEnvironmentVariable("FXPA_WORKFLOW_SHOTS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        _shot++;
        frame!.Save(Path.Combine(folder, $"{_shots}-{_shot:00}-{step}.png"));
    }

    /// <summary>
    /// Opens the trader's own window over a settings folder, as the
    /// program does when it starts, hands the stage to the work and
    /// closes the window, which saves. The replay clock is held off.
    /// </summary>
    public static void RunTrader(string shots, string settingsFolder, Action<WindowStage> work)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var store = new Fxpa.Core.Settings.SettingsStore(settingsFolder);
            Fxpa.Core.Settings.WorkspaceSettings settings = store.Load();
            var workspace = new WorkspaceControl { ReplayPulsePeriod = TimeSpan.FromDays(1) };
            AnalysisSession session = workspace.Open(settings);
            var window = new TraderWindow(workspace, store, settings);
            window.Show();
            try
            {
                var stage = new WindowStage(window, workspace, session, shots);
                stage.Settle();
                stage.Shot("opened");
                work(stage);
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>
    /// Shows the workspace in a window of a size on the headless
    /// platform, with the pound's bundled history charted, and hands
    /// the stage to the work. The window's replay clock is held off: a
    /// fact sends every pulse by hand.
    /// </summary>
    public static void Run(string shots, Action<WindowStage> work, int width = 1280, int height = 760)
    {
        HeadlessPlatform.Ensure();
        HeadlessPlatform.Run(() =>
        {
            AppConst.InitAppSettings();
            var workspace = new WorkspaceControl();

            // Delivered input runs a timer that has fallen due, so the
            // window's clock is held off and a fact sends every pulse.
            workspace.ReplayPulsePeriod = TimeSpan.FromDays(1);
            AnalysisSession session = workspace.Open(Symbol.GBPUSD);

            var window = new Window { Width = width, Height = height, Content = workspace };
            window.Show();
            try
            {
                var stage = new WindowStage(window, workspace, session, shots);
                stage.Shot("opened");
                work(stage);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
