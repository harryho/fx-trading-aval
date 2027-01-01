using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;

namespace Fxpa.Core.Drawings;

/// <summary>What a left press on the chart turned out to be.</summary>
public enum PressOutcome
{
    /// <summary>Nothing of the drawings': the host pans, as it always has.</summary>
    Pan,

    /// <summary>The armed tool took the press, whether or not it added a point.</summary>
    Build,

    /// <summary>The press landed on a drawing: it is selected, and a drag moves it.</summary>
    Move,
}

public enum DrawingKey
{
    Escape,
    Delete,
}

/// <summary>The pointer the chart shows over a pixel.</summary>
public enum DrawingPointer
{
    Arrow,

    /// <summary>A click here places a point of the armed tool.</summary>
    Crosshair,

    /// <summary>A click here selects a drawing, and a drag moves it.</summary>
    Hand,
}

/// <summary>
/// A session's drawings and every rule over them: the tool being built,
/// the selection, the move and the delete. The chart host maps its pointer
/// and key events onto these rules and does no drawing arithmetic of its
/// own. A point is kept as a moment and a price; its place in the drawing
/// space is derived from them each time it is asked for. With no tool
/// armed the pointer is the cursor: it selects, moves and pans.
/// </summary>
public sealed class DrawingSet
{
    /// <summary>The colour a new drawing takes: the source swatch's dark salmon.</summary>
    public const string DefaultColour = "#E9967A";

    /// <summary>
    /// The colour a new drawing takes on a light plot, where the salmon
    /// is two to one: its own hue, as light as an indicator's first
    /// colour, which reads on every scheme's plot.
    /// </summary>
    public const string DefaultColourOnLight = "#DC572B";

    public static string FirstColourOn(string plotBackground)
        => ColourCode.IsLight(plotBackground) ? DefaultColourOnLight : DefaultColour;

    public const string NoBarsRefusal = "the session holds no bars";

    /// <summary>
    /// How far, in pixels, the pointer may stray between a press and its
    /// release and still be a click. A hand on a mouse is never quite
    /// still: without it every selecting click would nudge the drawing.
    /// </summary>
    public const float ClickSlop = 3f;

    private readonly AnalysisSession _session;
    private readonly List<Drawing> _items = new();
    private readonly Handlers<Action<DrawingSet>> _changed = new();
    private Drawing? _building;
    private bool _keepTool;
    private Pt? _pointer;
    private bool _pairStartedByBuild;
    private Move? _move;
    private EmptyPress? _emptyPress;

    internal DrawingSet(AnalysisSession session)
    {
        _session = session;
    }

    /// <summary>The session's drawings, in the order they were created.</summary>
    public IReadOnlyList<Drawing> Items => _items;

    public int Count => _items.Count;

    public int SelectedCount
    {
        get
        {
            int count = 0;
            foreach (Drawing drawing in _items)
            {
                if (drawing.Selected)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>The armed tool, or none: the pointer is then the cursor.</summary>
    public DrawingKind? ArmedTool => _building?.Kind;

    /// <summary>Why the last attempt to arm a tool was refused, or none.</summary>
    public string? ArmRefusal { get; private set; }

    /// <summary>
    /// The pixel of the chart the text being worded stands at, or none.
    /// While it stands the host shows a text field there and hands the
    /// wording back through <see cref="CommitText"/>.
    /// </summary>
    public Pt? TextEntry => _building is { Kind: DrawingKind.Text, AnchorList.Count: 1 } && _session.Bars.Count > 0
        ? _session.View.PixelAt(ToDrawingPoint(_building.AnchorList[0]))
        : null;

    /// <summary>
    /// The trader's next step, in plain words: what the armed tool waits
    /// for, or what the cursor can do with the drawings there are.
    /// </summary>
    public string Hint
    {
        get
        {
            if (_building is not null)
            {
                return DrawingKinds.Name(_building.Kind) + ": "
                       + DrawingKinds.NextStep(_building.Kind, _building.AnchorList.Count) + " (Esc cancels)";
            }

            if (ArmRefusal is not null)
            {
                return "Nothing to draw on: " + ArmRefusal;
            }

            int selected = SelectedCount;
            if (selected == 1)
            {
                return "1 drawing selected: drag to move it, Delete removes it";
            }

            if (selected > 1)
            {
                return selected + " drawings selected: drag to move them, Delete removes them";
            }

            return _items.Count == 0
                ? "Cursor: pick a tool to draw; drag the chart to pan"
                : "Cursor: click a drawing to select it; drag the chart to pan";
        }
    }

    /// <summary>
    /// How a string's on-screen size is measured. The host that paints
    /// gives its own font's measurement, so the hit rule and the painter
    /// agree on a text's rectangle.
    /// </summary>
    public Func<string, TextExtent> MeasureText { get; set; } = DrawingText.Estimate;

    /// <summary>
    /// The properties the property surface shows: the one selected
    /// drawing's. No drawing selected, or several, offers nothing.
    /// </summary>
    public IReadOnlyList<IndicatorProperty> SelectedProperties
    {
        get
        {
            Drawing? only = null;
            foreach (Drawing drawing in _items)
            {
                if (!drawing.Selected)
                {
                    continue;
                }

                if (only is not null)
                {
                    return Array.Empty<IndicatorProperty>();
                }

                only = drawing;
            }

            return only is null ? Array.Empty<IndicatorProperty>() : only.Properties;
        }
    }

    /// <summary>
    /// Raised when a tool is armed or disarmed, a point of a build is
    /// placed, a drawing is added or removed, or the selection changes. A
    /// preview or a move in progress raises nothing: the host that drives
    /// them repaints itself.
    /// </summary>
    public event Action<DrawingSet>? Changed
    {
        add
        {
            if (value is not null)
            {
                _changed.Add(value);
            }
        }
        remove
        {
            if (value is not null)
            {
                _changed.Remove(value);
            }
        }
    }

    /// <summary>
    /// Arms a tool at once: a build left unfinished is abandoned, as a
    /// trader who picks another tool has changed their mind. A session
    /// with no bars has no time axis to anchor a point to, so it arms
    /// nothing.
    /// </summary>
    public bool Arm(DrawingKind kind)
    {
        if (_session.Bars.Count == 0)
        {
            ArmRefusal = NoBarsRefusal;
            RaiseChanged();
            return false;
        }

        ArmRefusal = null;
        _building = new Drawing(kind, FirstColour());
        _keepTool = false;
        _pointer = null;
        _move = null;
        _emptyPress = null;
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// Puts back a drawing made in an earlier run, as it was. The answer
    /// is the drawing, or none for one its points, its colour or its
    /// wording do not make whole.
    /// </summary>
    public Drawing? Restore(DrawingKind kind, string colour, string text, IReadOnlyList<DrawingAnchor> points)
    {
        if (points.Count != DrawingKinds.PointsNeeded(kind)
            || Charting.ColourCode.Read(colour) is not { } code
            || (kind == DrawingKind.Text) == string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var drawing = new Drawing(kind, code) { Text = text };
        drawing.AnchorList.AddRange(points);
        _items.Add(drawing);
        RaiseChanged();
        return drawing;
    }

    /// <summary>
    /// Returns to the cursor, abandoning the build; the answer is whether
    /// a tool was armed.
    /// </summary>
    public bool Disarm()
    {
        if (_building is null)
        {
            return false;
        }

        EndBuild(keepTool: false);
        return true;
    }

    /// <summary>
    /// A left press at a pixel of the chart. The click count is the
    /// host's: an odd count opens a click pair, and a pair opened while a
    /// tool is armed belongs to the build to its end. With a tool armed
    /// the press places a point, and the press that completes the drawing
    /// returns to the cursor unless the tool is kept for another. With
    /// none armed, a press on a drawing selects it - alone, unless the
    /// selection is kept - and a drag then moves it; a press on one of
    /// several already selected leaves them all selected, so they can be
    /// dragged together. A press on no drawing is the host's pan.
    /// </summary>
    public PressOutcome PointerPressed(Pt pixel, int clickCount, bool keepSelection = false, bool keepTool = false)
    {
        bool opensPair = clickCount % 2 == 1;
        _emptyPress = null;

        if (_building is not null)
        {
            if (opensPair)
            {
                _pairStartedByBuild = true;
            }

            AddBuildingPoint(pixel, keepTool);
            return PressOutcome.Build;
        }

        if (opensPair)
        {
            _pairStartedByBuild = false;
        }
        else if (_pairStartedByBuild)
        {
            // The second press of a double-click whose first completed a
            // drawing lands on that drawing; it is not a choice of it.
            return PressOutcome.Build;
        }

        var hits = new List<int>();
        Drawing? pressed = Under(pixel, hits);
        if (pressed is null)
        {
            _emptyPress = new EmptyPress(pixel, keepSelection);
            return PressOutcome.Pan;
        }

        bool changed = !pressed.Selected;
        if (changed && !keepSelection)
        {
            DeselectAll();
        }

        pressed.Selected = true;
        pressed.HitPointList.Clear();
        pressed.HitPointList.AddRange(hits);
        StartMove(pressed, pixel, aloneOnClick: !changed && !keepSelection);
        if (changed)
        {
            RaiseChanged();
        }

        return PressOutcome.Move;
    }

    /// <summary>
    /// A pointer move over the chart. It carries the preview while a tool
    /// is armed and the drawings while a move is on; the answer is whether
    /// what is painted of the drawings changed, so an armed tool with no
    /// preview to show answers no. A move begins only once the pointer has
    /// left the click's slop, and then by its whole displacement.
    /// </summary>
    public bool PointerMoved(Pt pixel)
    {
        if (_emptyPress is not null && Distance(_emptyPress.At, pixel) > ClickSlop)
        {
            _emptyPress = null;
        }

        if (_building is not null)
        {
            Pt? shown = OpenEnd();

            // Outside the plot a click places nothing, so there is nothing
            // to preview.
            _pointer = InsidePlot(pixel) ? _session.View.DrawingPointAt(pixel) : null;
            return !Same(shown, OpenEnd());
        }

        if (_move is null)
        {
            return false;
        }

        if (!_move.Started)
        {
            if (Distance(_move.PressedAt, pixel) <= ClickSlop)
            {
                return false;
            }

            _move.Started = true;
        }

        Pt now = _session.View.DrawingPointAt(pixel);
        float dx = now.X - _move.Origin.X;
        float dy = now.Y - _move.Origin.Y;

        foreach (MovedDrawing moved in _move.Drawings)
        {
            // Only the pressed drawing can move by its points; every other
            // selected drawing moves whole.
            bool byPoints = ReferenceEquals(moved.Drawing, _move.Pressed)
                            && moved.Drawing.HitPointList.Count > 0;
            for (int i = 0; i < moved.Start.Length; i++)
            {
                if (byPoints && !moved.Drawing.HitPointList.Contains(i))
                {
                    continue;
                }

                moved.Drawing.AnchorList[i] = ToAnchor(new Pt(moved.Start[i].X + dx, moved.Start[i].Y + dy));
            }
        }

        return true;
    }

    /// <summary>The pointer left the chart: the preview has no open end. The answer is whether one was shown.</summary>
    public bool PointerLeft()
    {
        bool shown = OpenEnd() is not null;
        _pointer = null;
        return shown;
    }

    /// <summary>
    /// The left button is up. It ends a move. A press that never left the
    /// click's slop was a click: on one of several selected drawings it
    /// leaves that one alone selected, and on empty chart it drops the
    /// selection - in both cases unless the selection was to be kept.
    /// </summary>
    public void PointerReleased()
    {
        Move? move = _move;
        EmptyPress? emptyClick = _emptyPress;
        _move = null;
        _emptyPress = null;

        if (move is { Started: false, AloneOnClick: true } && SelectedCount > 1)
        {
            foreach (Drawing drawing in _items)
            {
                if (!ReferenceEquals(drawing, move.Pressed))
                {
                    drawing.Selected = false;
                    drawing.HitPointList.Clear();
                }
            }

            RaiseChanged();
        }
        else if (emptyClick is { KeepSelection: false } && SelectedCount > 0)
        {
            DeselectAll();
            RaiseChanged();
        }
    }

    /// <summary>
    /// A double-click at a pixel of the chart. On empty chart with no tool
    /// armed it toggles the crosshair, as it always has. A pair the build
    /// opened is the build's, and one on a drawing is that drawing's: its
    /// first press already selected it.
    /// </summary>
    public void DoubleClicked(Pt pixel)
    {
        if (_pairStartedByBuild || _building is not null || Under(pixel, new List<int>()) is not null)
        {
            return;
        }

        _session.View.ToggleCrosshair();
    }

    /// <summary>
    /// A key pressed on the chart; the answer is whether a rule took it.
    /// Escape returns an armed tool to the cursor, or with none armed
    /// drops the selection; Delete removes the selected drawings.
    /// </summary>
    public bool KeyPressed(DrawingKey key)
    {
        if (key == DrawingKey.Delete)
        {
            return DeleteSelected();
        }

        if (Disarm())
        {
            return true;
        }

        if (SelectedCount == 0)
        {
            return false;
        }

        DeselectAll();
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// Ends the wording of the text whose point is placed; the answer is
    /// whether one was being worded. Control characters are dropped, and
    /// a wording with nothing to read adds no drawing: it would be
    /// invisible and unselectable.
    /// </summary>
    public bool CommitText(string wording)
    {
        if (TextEntry is null)
        {
            return false;
        }

        Drawing building = _building!;
        var kept = new System.Text.StringBuilder(wording.Length);
        foreach (char character in wording)
        {
            if (!char.IsControl(character))
            {
                kept.Append(character);
            }
        }

        if (!string.IsNullOrWhiteSpace(kept.ToString()))
        {
            building.Text = kept.ToString();
            _items.Add(building);
        }

        EndBuild(_keepTool);
        return true;
    }

    /// <summary>
    /// The pointer the chart shows over a pixel: a crosshair where a click
    /// would place a point of the armed tool, a hand over a drawing the
    /// cursor can pick and while one is being moved, and the arrow
    /// everywhere else.
    /// </summary>
    public DrawingPointer PointerOver(Pt pixel)
    {
        if (_building is not null)
        {
            return TextEntry is null && InsidePlot(pixel) ? DrawingPointer.Crosshair : DrawingPointer.Arrow;
        }

        return _move is not null || Under(pixel, new List<int>()) is not null
            ? DrawingPointer.Hand
            : DrawingPointer.Arrow;
    }

    /// <summary>
    /// Deselects every drawing. It announces nothing: the editing surface
    /// that asks for it announces its own change.
    /// </summary>
    public void DeselectAll()
    {
        foreach (Drawing drawing in _items)
        {
            drawing.Selected = false;
            drawing.HitPointList.Clear();
        }
    }

    /// <summary>
    /// The drawings as they are painted: each one's points in the drawing
    /// space under the period in force, and the one being built with the
    /// pointer as its open end.
    /// </summary>
    public IReadOnlyList<DrawingPlacement> Placements()
    {
        var placements = new List<DrawingPlacement>();
        if (_session.Bars.Count == 0)
        {
            return placements;
        }

        foreach (Drawing drawing in _items)
        {
            placements.Add(Placement(drawing));
        }

        // A text being worded is shown by the host's text field.
        if (_building is null || _building.Kind == DrawingKind.Text)
        {
            return placements;
        }

        var points = new List<Pt>();
        foreach (DrawingAnchor anchor in _building.AnchorList)
        {
            points.Add(ToDrawingPoint(anchor));
        }

        if (OpenEnd() is { } end)
        {
            points.Add(end);
        }

        if (points.Count == DrawingKinds.PointsNeeded(_building.Kind))
        {
            placements.Add(new DrawingPlacement(
                _building.Kind, points, _building.Colour, _building.Text, false, Array.Empty<int>(), true));
        }

        return placements;
    }

    private void AddBuildingPoint(Pt pixel, bool keepTool)
    {
        Drawing building = _building!;
        int needed = DrawingKinds.PointsNeeded(building.Kind);

        // A press outside the price pane's plot area has no bar under it,
        // and a text being worded keeps the point it has.
        if (!InsidePlot(pixel) || building.AnchorList.Count == needed)
        {
            return;
        }

        // A second point on top of the first would end the drawing with
        // nothing to see: a double-click places the start and no more.
        if (OnTheStart(pixel))
        {
            return;
        }

        building.AnchorList.Add(ToAnchor(_session.View.DrawingPointAt(pixel)));
        if (building.Kind == DrawingKind.Text)
        {
            _keepTool = keepTool;
            RaiseChanged();
            return;
        }

        if (building.AnchorList.Count < needed)
        {
            RaiseChanged();
            return;
        }

        _items.Add(building);
        EndBuild(keepTool);
    }

    // The scheme's when the tool is taken up. The drawing keeps the
    // colour through a later change of scheme, as one the trader chose
    // would be kept.
    private string FirstColour()
        => FirstColourOn(AppearanceSchemes.AppearanceFor(_session.View.Scheme).Palette.BackgroundFill);

    /// <summary>
    /// The pointer where the preview ends at it: the last point still to
    /// be placed. On the start itself a click would place nothing, so
    /// nothing is previewed there, and a text has no preview.
    /// </summary>
    private Pt? OpenEnd()
        => _building is { } building
           && building.Kind != DrawingKind.Text
           && _pointer is { } pointer
           && building.AnchorList.Count == DrawingKinds.PointsNeeded(building.Kind) - 1
           && !OnTheStart(_session.View.PixelAt(pointer))
            ? pointer
            : null;

    private static bool Same(Pt? one, Pt? other)
        => one is { } a ? other is { } b && a.X == b.X && a.Y == b.Y : other is null;

    private bool OnTheStart(Pt pixel)
        => _building is { AnchorList.Count: 1 } building
           && DrawingKinds.PointsNeeded(building.Kind) == 2
           && Distance(_session.View.PixelAt(ToDrawingPoint(building.AnchorList[0])), pixel) <= ClickSlop;

    /// <summary>
    /// Ends the build and returns to the cursor - or, when the tool is
    /// kept, arms it again for another drawing.
    /// </summary>
    private void EndBuild(bool keepTool)
    {
        _building = keepTool && _building is not null ? new Drawing(_building.Kind, FirstColour()) : null;
        _keepTool = false;
        if (_building is null)
        {
            _pointer = null;
        }

        RaiseChanged();
    }

    /// <summary>
    /// The drawing a press at the pixel lands on, and the control points
    /// of it the press is within reach of. A selected drawing comes first,
    /// so the one the trader is working on is not lost under another;
    /// otherwise it is the earliest created.
    /// </summary>
    private Drawing? Under(Pt pixel, List<int> hits)
    {
        var found = new List<int>();
        Drawing? earliest = null;
        foreach (Drawing drawing in _items)
        {
            if (!Hit(drawing, pixel, found))
            {
                continue;
            }

            if (drawing.Selected)
            {
                hits.Clear();
                hits.AddRange(found);
                return drawing;
            }

            if (earliest is null)
            {
                earliest = drawing;
                hits.Clear();
                hits.AddRange(found);
            }
        }

        if (earliest is null)
        {
            hits.Clear();
        }

        return earliest;
    }

    private void StartMove(Drawing pressed, Pt pixel, bool aloneOnClick)
    {
        var moved = new List<MovedDrawing>();
        foreach (Drawing drawing in _items)
        {
            if (!drawing.Selected)
            {
                continue;
            }

            var start = new Pt[drawing.AnchorList.Count];
            for (int i = 0; i < start.Length; i++)
            {
                start[i] = ToDrawingPoint(drawing.AnchorList[i]);
            }

            moved.Add(new MovedDrawing(drawing, start));
        }

        _move = new Move(pixel, _session.View.DrawingPointAt(pixel), pressed, moved, aloneOnClick);
    }

    private bool DeleteSelected()
    {
        int removed = _items.RemoveAll(drawing => drawing.Selected);
        if (removed == 0)
        {
            return false;
        }

        _move = null;
        RaiseChanged();
        return true;
    }

    private bool Hit(Drawing drawing, Pt pixel, List<int> hits)
    {
        // A drawing is painted only inside the price pane's plot area, so
        // nowhere else is there one under the pointer to pick.
        if (_session.Bars.Count == 0 || !InsidePlot(pixel))
        {
            hits.Clear();
            return false;
        }

        return DrawingHits.Test(Placement(drawing), _session.View.PixelAt, MeasureText, pixel, hits);
    }

    private bool InsidePlot(Pt pixel)
    {
        PixelRect plot = _session.View.PlotArea;
        return pixel.X >= plot.X && pixel.X < plot.Right
               && pixel.Y >= plot.Y && pixel.Y < plot.Bottom;
    }

    private DrawingPlacement Placement(Drawing drawing)
    {
        var points = new Pt[drawing.AnchorList.Count];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = ToDrawingPoint(drawing.AnchorList[i]);
        }

        return new DrawingPlacement(
            drawing.Kind,
            points,
            drawing.Colour,
            drawing.Text,
            drawing.Selected,
            drawing.HitPointList.ToArray(),
            false);
    }

    private float Pitch => _session.View.Appearance.ItemWidth + _session.View.Appearance.ItemMargin;

    private TimeSpan Period => AppConst.AppTimeSpans[_session.Period];

    private Pt ToDrawingPoint(DrawingAnchor anchor)
        => new((float)(TimeAxis.SlotAt(_session.Bars, Period, anchor.Time) * Pitch), (float)anchor.Price);

    private DrawingAnchor ToAnchor(Pt point)
        => new(TimeAxis.TimeAt(_session.Bars, Period, point.X / Pitch), point.Y);

    private void RaiseChanged()
    {
        foreach (Action<DrawingSet> handler in _changed.All)
        {
            handler(this);
        }
    }

    private static float Distance(Pt a, Pt b)
        => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private sealed record MovedDrawing(Drawing Drawing, Pt[] Start);

    private sealed record Move(
        Pt PressedAt, Pt Origin, Drawing Pressed, IReadOnlyList<MovedDrawing> Drawings, bool AloneOnClick)
    {
        public bool Started { get; set; }
    }

    private sealed record EmptyPress(Pt At, bool KeepSelection);
}
