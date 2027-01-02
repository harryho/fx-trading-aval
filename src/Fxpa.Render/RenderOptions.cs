using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Fxpa.Core.Drawings;

namespace Fxpa.Render;

public record RenderOptions(
    int Width = 1024,
    int Height = 640,
    int FirstBar = 1000,
    int BarCount = 100,
    float BarWidth = 6f,
    float ItemMargin = 2f,
    float FontSize = 8f,
    int SubPaneHeight = 0)
{
    public IReadOnlyList<OverlaySeries> Overlays { get; init; } = Array.Empty<OverlaySeries>();

    public IReadOnlyList<PaneLayout> Panes { get; init; } = Array.Empty<PaneLayout>();

    public FillForms Fills { get; init; } = new FillForms(FillForm.Flat, FillForm.Flat);

    public SchemePalette Palette { get; init; }
        = AppearanceSchemes.AppearanceFor(AppearanceScheme.DarkNatural).Palette;

    public float ViewZoom { get; init; } = 1f;

    public float ViewPan { get; init; }

    public float ViewZoomY { get; init; } = 1f;

    public float ViewPanY { get; init; }

    /// <summary>The pointer's pixel while the crosshair is on and the pointer is on the chart; none draws no crosshair.</summary>
    public Pt? CrosshairAt { get; init; }

    /// <summary>How the crosshair's tag writes a price on the price pane's axis.</summary>
    public string PriceFormat { get; init; } = "0.0000";

    public IReadOnlyList<DrawingPlacement> Drawings { get; init; } = Array.Empty<DrawingPlacement>();

    public IReadOnlyList<OrderMark> OrderMarks { get; init; } = Array.Empty<OrderMark>();

    public IReadOnlyList<PaneTitle> Titles { get; init; } = Array.Empty<PaneTitle>();

    /// <summary>What the data box reads at the crosshair; none draws no box.</summary>
    public DataBoxContent? DataBox { get; init; }

    /// <summary>
    /// The height of the bar drawn across the top of each indicator's
    /// pane; none draws no bar.
    /// </summary>
    public int SplitterHeight { get; init; }
}
