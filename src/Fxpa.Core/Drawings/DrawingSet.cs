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

    /// <summary>The press landed on a selected drawing and started moving it.</summary>
    Move,
}

public enum DrawingKey
{
    Escape,
    Enter,
    Backspace,
    Delete,
}

/// <summary>
/// A session's drawings and every rule over them: the tool being built,
/// the selection, the move and the delete. The chart host maps its pointer
/// and key events onto these rules and does no drawing arithmetic of its
/// own. A point is kept as a moment and a price; its place in the drawing
/// space is derived from them each time it is asked for.
/// </summary>
public sealed class DrawingSet
{
    /// <summary>The colour a new drawing takes: the source swatch's dark salmon.</summary>
    public const string DefaultColour = "#E9967A";

    public const string NoBarsRefusal = "the session holds no bars";

    private readonly AnalysisSession _session;
    private readonly List<Drawing> _items = new();
    private readonly Handlers<Action<DrawingSet>> _changed = new();
    private Drawing? _building;
    private bool _textConfirmed;
    private Pt? _pointer;
    private bool _pairStartedByBuild;
    private Move? _move;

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

    public DrawingKind? ArmedTool => _building?.Kind;

    /// <summary>Why the last attempt to arm a tool was refused, or none.</summary>
    public string? ArmRefusal { get; private set; }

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
    /// Raised when a tool is armed or disarmed, a drawing is added or
    /// removed, or the selection changes. A preview or a move in progress
    /// raises nothing: the host that drives them repaints itself.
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
    /// Arms a tool. One build runs at a time, so a tool chosen while
    /// another is armed is refused; and a session with no bars has no time
    /// axis to anchor a point to, so it arms nothing.
    /// </summary>
    public bool Arm(DrawingKind kind)
    {
        if (_building is not null)
        {
            return false;
        }

        if (_session.Bars.Count == 0)
        {
            ArmRefusal = NoBarsRefusal;
            RaiseChanged();
            return false;
        }

        ArmRefusal = null;
        _building = new Drawing(kind, DefaultColour);
        _textConfirmed = false;
        _pointer = null;
        RaiseChanged();
        return true;
    }

    /// <summary>
    /// A left press at a pixel of the chart. The click count is the
    /// host's: an odd count opens a click pair, and a pair opened while a
    /// tool is armed belongs to the build to its end.
    /// </summary>
    public PressOutcome PointerPressed(Pt pixel, int clickCount)
    {
        bool opensPair = clickCount % 2 == 1;

        if (_building is not null)
        {
            if (opensPair)
            {
                _pairStartedByBuild = true;
            }

            AddBuildingPoint(pixel);
            return PressOutcome.Build;
        }

        if (opensPair)
        {
            _pairStartedByBuild = false;
        }

        return StartMove(pixel) ? PressOutcome.Move : PressOutcome.Pan;
    }

    /// <summary>
    /// A pointer move over the chart. It carries the preview while a tool
    /// is armed and the drawings while a move is on; the answer is whether
    /// the drawings changed.
    /// </summary>
    public bool PointerMoved(Pt pixel)
    {
        if (_building is not null)
        {
            _pointer = _session.View.DrawingPointAt(pixel);
            return true;
        }

        if (_move is null)
        {
            return false;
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

    public void PointerReleased() => _move = null;

    /// <summary>
    /// A double-click at a pixel of the chart. A pair the build opened is
    /// the build's and does nothing more. Otherwise the earliest-created
    /// drawing under the pointer becomes selected; the others lose their
    /// selection unless it is kept, and a later drawing that was also hit
    /// loses it regardless. A double-click that hits nothing toggles the
    /// crosshair, as it always has.
    /// </summary>
    public void DoubleClicked(Pt pixel, bool keepSelection)
    {
        if (_pairStartedByBuild || _building is not null)
        {
            return;
        }

        bool selected = false;
        var hits = new List<int>();
        foreach (Drawing drawing in _items)
        {
            bool hit = Hit(drawing, pixel, hits);
            if (hit && !selected)
            {
                selected = true;
                drawing.Selected = true;
                drawing.HitPointList.Clear();
                drawing.HitPointList.AddRange(hits);
            }
            else if (hit || !keepSelection)
            {
                drawing.Selected = false;
                drawing.HitPointList.Clear();
            }
        }

        if (!selected)
        {
            _session.View.ToggleCrosshair();
        }

        RaiseChanged();
    }

    /// <summary>
    /// A key pressed on the chart; the answer is whether a rule took it.
    /// </summary>
    public bool KeyPressed(DrawingKey key)
    {
        switch (key)
        {
            case DrawingKey.Escape:
                if (_building is null)
                {
                    return false;
                }

                EndBuild();
                return true;

            case DrawingKey.Enter:
                if (_building is null || _building.Kind != DrawingKind.Text)
                {
                    return false;
                }

                ConfirmText(_building);
                return true;

            case DrawingKey.Backspace:
                if (_building is null || _building.Kind != DrawingKind.Text)
                {
                    return false;
                }

                if (!_textConfirmed && _building.Text.Length > 0)
                {
                    _building.Text = _building.Text.Substring(0, _building.Text.Length - 1);
                }

                return true;

            default:
                return DeleteSelected();
        }
    }

    /// <summary>
    /// Text typed on the chart. While the text tool is armed and its
    /// wording is not yet confirmed, every character that is not a control
    /// character is appended.
    /// </summary>
    public bool TextTyped(string text)
    {
        if (_building is null || _building.Kind != DrawingKind.Text)
        {
            return false;
        }

        if (_textConfirmed)
        {
            return true;
        }

        foreach (char character in text)
        {
            if (!char.IsControl(character))
            {
                _building.Text += character;
            }
        }

        return true;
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

        if (_building is null)
        {
            return placements;
        }

        var points = new List<Pt>();
        foreach (DrawingAnchor anchor in _building.AnchorList)
        {
            points.Add(ToDrawingPoint(anchor));
        }

        // The pointer is the open end of a two-point drawing with one
        // point placed, and the place of a text not yet placed.
        bool openEnd = _building.Kind == DrawingKind.Text
            ? points.Count == 0
            : points.Count == 1 && DrawingKinds.PointsNeeded(_building.Kind) == 2;
        if (openEnd && _pointer is not null)
        {
            points.Add(_pointer.Value);
        }

        if (points.Count > 0)
        {
            placements.Add(new DrawingPlacement(
                _building.Kind, points, _building.Colour, _building.Text, false, Array.Empty<int>(), true));
        }

        return placements;
    }

    private void AddBuildingPoint(Pt pixel)
    {
        Drawing building = _building!;
        bool insidePlot = InsidePlot(pixel);

        // A press outside the price pane's plot area has no bar under it,
        // and a placed text keeps the point it has.
        if (!insidePlot || building.AnchorList.Count == DrawingKinds.PointsNeeded(building.Kind))
        {
            return;
        }

        building.AnchorList.Add(ToAnchor(_session.View.DrawingPointAt(pixel)));
        if (building.AnchorList.Count < DrawingKinds.PointsNeeded(building.Kind))
        {
            return;
        }

        if (building.Kind == DrawingKind.Text && !_textConfirmed)
        {
            return;
        }

        _items.Add(building);
        EndBuild();
    }

    private void ConfirmText(Drawing building)
    {
        if (_textConfirmed)
        {
            return;
        }

        if (building.Text.Length == 0)
        {
            // An empty text would be invisible and unselectable.
            EndBuild();
            return;
        }

        if (building.AnchorList.Count == 0)
        {
            _textConfirmed = true;
            return;
        }

        _items.Add(building);
        EndBuild();
    }

    private void EndBuild()
    {
        _building = null;
        _textConfirmed = false;
        _pointer = null;
        RaiseChanged();
    }

    private bool StartMove(Pt pixel)
    {
        if (_session.Bars.Count == 0)
        {
            return false;
        }

        Drawing? pressed = null;
        var hits = new List<int>();
        foreach (Drawing drawing in _items)
        {
            if (drawing.Selected && Hit(drawing, pixel, hits))
            {
                pressed = drawing;
                drawing.HitPointList.Clear();
                drawing.HitPointList.AddRange(hits);
                break;
            }
        }

        if (pressed is null)
        {
            return false;
        }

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

        _move = new Move(_session.View.DrawingPointAt(pixel), pressed, moved);
        return true;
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

    private sealed record MovedDrawing(Drawing Drawing, Pt[] Start);

    private sealed record Move(Pt Origin, Drawing Pressed, IReadOnlyList<MovedDrawing> Drawings);
}
