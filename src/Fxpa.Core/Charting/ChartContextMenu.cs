using System;
using System.Collections.Generic;

namespace Fxpa.Core.Charting;

/// <summary>
/// The chart's context menu: the five live items, each bound to the rule
/// its name names. The source's own disabled menu items are not carried.
/// A host with more to fit than the view state - a session, with its
/// bars - hands in the fit its "Fit screen" runs and the zoom its two
/// zoom items run.
/// </summary>
public sealed class ChartContextMenu
{
    public const string ZoomInItem = "Zoom In";
    public const string ZoomOutItem = "Zoom Out";
    public const string FitScreenItem = "Fit screen";
    public const string SchemeItem = "Scheme";
    public const string CrossHairItem = "Cross Hair";

    private readonly ChartViewState _state;
    private readonly Action? _fit;
    private readonly Action<Pt, float>? _zoom;

    public ChartContextMenu(ChartViewState state, Action? fit = null, Action<Pt, float>? zoom = null)
    {
        _state = state;
        _fit = fit;
        _zoom = zoom;
    }

    /// <summary>
    /// The live items in their order, with the crosshair's check state
    /// readable while the menu is open.
    /// </summary>
    public IReadOnlyList<string> Items()
        => new[] { ZoomInItem, ZoomOutItem, FitScreenItem, SchemeItem, CrossHairItem };

    public string[] SchemeItems()
        => Enum.GetNames<AppearanceScheme>();

    public bool CrossHairChecked => _state.CrosshairVisible;

    /// <summary>
    /// Activates the item with the given name. Both zooms act about the
    /// plot area's top-left corner in drawing space; the factors are two
    /// and one half.
    /// </summary>
    public void Activate(string item)
    {
        switch (item)
        {
            case ZoomInItem:
                Zoom(2f);
                break;
            case ZoomOutItem:
                Zoom(0.5f);
                break;
            case FitScreenItem:
                if (_fit is null)
                {
                    _state.FitToScreen(true, true);
                }
                else
                {
                    _fit();
                }

                break;
            case CrossHairItem:
                _state.ToggleCrosshair();
                break;
        }
    }

    public void ActivateScheme(string name)
        => _state.SetAppearanceScheme(Enum.Parse<AppearanceScheme>(name));

    private void Zoom(float factor)
    {
        if (_zoom is null)
        {
            _state.ZoomAcross(WindowCorner(), factor, endKept: true);
        }
        else
        {
            _zoom(WindowCorner(), factor);
        }
    }

    private Pt WindowCorner()
    {
        RectF window = _state.DrawingSpaceWindow();
        return new Pt(window.X, window.Top);
    }
}
