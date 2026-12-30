using System.IO;
using System.Security.Cryptography;
using Fxpa.Core.Data;
using Fxpa.Render;
using SkiaSharp;
using System;
using System.Collections.Generic;
using Fxpa.Core.Charting;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Contracts for the chart's context menu and the appearance schemes: the
/// five live items, their rules, the shared numeric block, the pinned
/// palettes, the no-op custom preset and the dark-natural default.
/// </summary>
public class ChartMenuSchemeTests
{
    private static ChartViewState State()
        => new()
        {
            ItemWidth = 6f,
            ItemMargin = 2f,
            PlotArea = new PixelRect(43f, 5f, 597f, 435f),
            DisplayLimit = new RectF(0f, 0f, 800f, 100f),
        };

    [Fact]
    public void The_menu_carries_exactly_the_five_live_items()
    {
        var menu = new ChartContextMenu(State());

        Assert.Equal(
            new[] { "Zoom In", "Zoom Out", "Fit screen", "Scheme", "Cross Hair" },
            menu.Items());
        Assert.Equal(Enum.GetNames<AppearanceScheme>(), menu.SchemeItems());
        Assert.Equal(12, menu.SchemeItems().Length);
    }

    [Fact]
    public void The_menu_items_perform_their_rules()
    {
        ChartViewState state = State();
        var menu = new ChartContextMenu(state);

        menu.Activate(ChartContextMenu.ZoomInItem);
        Assert.Equal(2f, state.ViewZoom, 5);

        menu.Activate(ChartContextMenu.ZoomOutItem);
        Assert.Equal(1f, state.ViewZoom, 5);

        state.Zoom(new Pt(400f, 0f), 3f);
        menu.Activate(ChartContextMenu.FitScreenItem);
        Assert.Equal(0f, state.ViewPan, 5);
        Assert.Equal(597f / 800f, state.ViewZoom, 4);

        Assert.False(state.CrosshairVisible);
        menu.Activate(ChartContextMenu.CrossHairItem);
        Assert.True(state.CrosshairVisible);
        Assert.True(menu.CrossHairChecked);
        menu.Activate(ChartContextMenu.CrossHairItem);
        Assert.False(state.CrosshairVisible);
    }

    [Fact]
    public void The_fit_screen_item_runs_the_fit_a_host_hands_in()
    {
        ChartViewState state = State();
        state.Zoom(new Pt(400f, 0f), 3f);
        float zoom = state.ViewZoom;

        // A host with a session has more to fit than the view state can
        // see, so its menu runs the host's fit and not the view's own.
        int fits = 0;
        var menu = new ChartContextMenu(state, () => fits++);
        menu.Activate(ChartContextMenu.FitScreenItem);

        Assert.Equal(1, fits);
        Assert.Equal(zoom, state.ViewZoom, 5);
    }

    [Fact]
    public void The_zoom_items_run_the_zoom_a_host_hands_in()
    {
        ChartViewState state = State();
        state.Pan(new Pt(-100f, 0f), applySpaceLimit: false);
        RectF window = state.DrawingSpaceWindow();

        // A host with a session has prices to fit after a zoom, so its
        // menu hands it the plot's corner and the factor and moves
        // nothing itself.
        var zooms = new List<(Pt Centre, float Factor)>();
        var menu = new ChartContextMenu(state, zoom: (centre, factor) => zooms.Add((centre, factor)));
        menu.Activate(ChartContextMenu.ZoomInItem);
        menu.Activate(ChartContextMenu.ZoomOutItem);

        var corner = new Pt(100f, window.Top);
        Assert.Equal(new[] { (corner, 2f), (corner, 0.5f) }, zooms);
        Assert.Equal(1f, state.ViewZoom, 5);
        Assert.Equal(-100f, state.ViewPan, 5);
    }

    [Fact]
    public void With_no_zoom_handed_in_the_zoom_items_keep_the_end_of_a_view_that_ends_at_its_limit()
    {
        // The whole series in the plot, edge to edge.
        ChartViewState state = State();
        state.FitToScreen(true, true);
        var menu = new ChartContextMenu(state);

        menu.Activate(ChartContextMenu.ZoomInItem);

        // Twice as close, the plot holds the newer half of the series.
        Assert.Equal(2f * 597f / 800f, state.ViewZoom, 4);
        Assert.Equal(640f, state.PixelAt(new Pt(800f, 0f)).X, 2);
        Assert.Equal(43f, state.PixelAt(new Pt(400f, 0f)).X, 2);

        menu.Activate(ChartContextMenu.ZoomOutItem);
        menu.Activate(ChartContextMenu.ZoomOutItem);

        // Half as wide as the plot, the series keeps its right half.
        Assert.Equal(0.5f * 597f / 800f, state.ViewZoom, 4);
        Assert.Equal(640f, state.PixelAt(new Pt(800f, 0f)).X, 2);
        Assert.Equal(341.5f, state.PixelAt(new Pt(0f, 0f)).X, 2);
    }

    [Fact]
    public void Every_scheme_fixes_the_same_shared_numeric_block()
    {
        foreach (string name in Enum.GetNames<AppearanceScheme>())
        {
            SchemeAppearance appearance =
                AppearanceSchemes.AppearanceFor(Enum.Parse<AppearanceScheme>(name));
            Assert.Equal(6f, appearance.ItemWidth);
            Assert.Equal(2f, appearance.ItemMargin);
            Assert.Equal(10, appearance.LabelsMargin);
            Assert.Equal(5, appearance.LabelsTopMargin);
            Assert.Equal(11, appearance.AxisLabelFontSize);
            Assert.Equal(8, appearance.LabelFontSize);
            Assert.Equal(10, appearance.TitleFontSize);
            Assert.False(appearance.ShowActualSpaceGrid);
            Assert.True(appearance.ShowDrawingSpaceGrid);
        }
    }

    [Fact]
    public void Each_scheme_pins_its_own_palette()
    {
        Assert.Equal(
            new SchemePalette("#000000", "#F5F5F5", "#696969", "#000000", "#B0B0B0", "#202020", "#404040"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Default).Palette);
        Assert.Equal(
            new SchemePalette("#1A1208", "#D2B48C", "#8B7355", "#1A1208", "#D2B48C", "#2A2015", "#3A2E1E"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.DarkNatural).Palette);
        Assert.Equal(
            new SchemePalette("#000000", "#A9A9A9", "#696969", "#000000", "#D3D3D3", "#151515", "#404040"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Trade).Palette);
        Assert.Equal(
            new SchemePalette("#F5F5F5", "#808080", "#696969", "#F5F5F5", "#606060", "#E8E8E8", "#C0C0C0"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.TradeWhite).Palette);
        Assert.Equal(
            new SchemePalette("#0A0A0A", "#F5F5F5", "#696969", "#0A0A0A", "#FFFFFF", "#181818", "#404040"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Fast).Palette);
        Assert.Equal(
            new SchemePalette("#101418", "#9FB2C8", "#5A6B7D", "#101418", "#C5D3E0", "#1B222B", "#33414F"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Dark).Palette);
        Assert.Equal(
            new SchemePalette("#F7F5F0", "#5A544B", "#A8A29A", "#F7F5F0", "#3E3A34", "#EBE7E0", "#D6D0C8"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Light).Palette);
        Assert.Equal(
            new SchemePalette("#F4F1EA", "#6B6459", "#B5AEA2", "#F4F1EA", "#44403A", "#E6E1D6", "#D2CCBF"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.LightNatural).Palette);
        Assert.Equal(
            new SchemePalette("#FBFAF7", "#7A756B", "#C5C0B5", "#FBFAF7", "#4A463F", "#EFECE5", "#DEDAD0"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.LightNaturalFlat).Palette);
        Assert.Equal(
            new SchemePalette("#123247", "#8FC1E3", "#4A7A96", "#123247", "#B8DCEE", "#1C425C", "#2C5C7C"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Alfonsina).Palette);
        Assert.Equal(
            new SchemePalette("#2E2A26", "#C8A165", "#7A6A52", "#2E2A26", "#E0C08A", "#3A342E", "#4E463C"),
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Ground).Palette);
    }

    [Fact]
    public void Selecting_custom_changes_nothing_and_the_chart_opens_in_dark_natural()
    {
        ChartViewState state = State();
        Assert.Equal(AppearanceScheme.DarkNatural, state.Scheme);
        Assert.Equal(
            AppearanceSchemes.AppearanceFor(AppearanceScheme.DarkNatural),
            state.Appearance);

        state.SetAppearanceScheme(AppearanceScheme.Custom);
        Assert.Equal(AppearanceScheme.DarkNatural, state.Scheme);
        Assert.Equal(
            AppearanceSchemes.AppearanceFor(AppearanceScheme.DarkNatural),
            state.Appearance);

        state.SetAppearanceScheme(AppearanceScheme.Trade);
        Assert.Equal(AppearanceScheme.Trade, state.Scheme);
        Assert.Equal(
            AppearanceSchemes.AppearanceFor(AppearanceScheme.Trade),
            state.Appearance);
    }

    [Fact]
    public void The_scheme_palette_reaches_the_pixels()
    {
        List<Bar> bars = BundledSlice();

        byte[] darkNatural = Render(bars, AppearanceSchemes.AppearanceFor(AppearanceScheme.DarkNatural).Palette);
        byte[] light = Render(bars, AppearanceSchemes.AppearanceFor(AppearanceScheme.Light).Palette);

        Assert.NotEqual(Sha256(darkNatural), Sha256(light));
    }

    [Fact]
    public void The_painter_reads_the_palette_for_each_role_it_paints()
    {
        List<Bar> bars = BundledSlice();
        var palette = new SchemePalette("#102030", "#405060", "#708090", "#A0B0C0", "#C0D0E0", "#E0F0F0", "#F0FFFF");
        string painted = Sha256(Render(bars, palette));

        Assert.NotEqual(painted, Sha256(Render(bars, palette with { BackgroundFill = "#112233" })));
        Assert.NotEqual(painted, Sha256(Render(bars, palette with { AxisLabelColour = "#112233" })));
        Assert.NotEqual(painted, Sha256(Render(bars, palette with { GridColour = "#112233" })));
        Assert.NotEqual(painted, Sha256(Render(bars, palette with { SeriesFill = "#112233" })));

        // The four roles above reach the pixels. The three below are carried
        // with the palette but reach none: no title, no series label band and
        // no selection rectangle are drawn, so a change to them moves no
        // pixel and the suite cannot claim it does.
        string[] painted_ = { "BackgroundFill", "AxisLabelColour", "GridColour", "SeriesFill" };
        string[] carried = { "TitleColour", "LabelBandColour", "SelectionColour" };
        Assert.Equal(4, painted_.Length);
        Assert.Equal(3, carried.Length);
        Assert.Equal(painted, Sha256(Render(bars, palette with { TitleColour = "#112233" })));
        Assert.Equal(painted, Sha256(Render(bars, palette with { LabelBandColour = "#112233" })));
        Assert.Equal(painted, Sha256(Render(bars, palette with { SelectionColour = "#112233" })));
    }

    [Fact]
    public void The_schemes_differ_in_their_palette_and_in_nothing_else()
    {
        AppearanceScheme[] schemes = Enum.GetValues<AppearanceScheme>();
        Assert.Equal(12, schemes.Length);

        for (int i = 0; i < schemes.Length; i++)
        {
            SchemeAppearance first = AppearanceSchemes.AppearanceFor(schemes[i]);
            for (int j = i + 1; j < schemes.Length; j++)
            {
                SchemeAppearance second = AppearanceSchemes.AppearanceFor(schemes[j]);

                Assert.Equal(first.ItemWidth, second.ItemWidth);
                Assert.Equal(first.ItemMargin, second.ItemMargin);
                Assert.Equal(first.LabelsMargin, second.LabelsMargin);
                Assert.Equal(first.LabelsTopMargin, second.LabelsTopMargin);
                Assert.Equal(first.AxisLabelFontSize, second.AxisLabelFontSize);
                Assert.Equal(first.LabelFontSize, second.LabelFontSize);
                Assert.Equal(first.TitleFontSize, second.TitleFontSize);
                Assert.Equal(first.ShowActualSpaceGrid, second.ShowActualSpaceGrid);
                Assert.Equal(first.ShowDrawingSpaceGrid, second.ShowDrawingSpaceGrid);
                Assert.NotEqual(first.Palette, second.Palette);
            }
        }
    }

    [Fact]
    public void The_render_options_carry_the_default_scheme_palette()
    {
        Assert.Equal(AppearanceScheme.DarkNatural, AppearanceSchemes.DefaultScheme);
        Assert.Equal(
            AppearanceSchemes.AppearanceFor(AppearanceSchemes.DefaultScheme).Palette,
            new RenderOptions().Palette);
    }

    private static List<Bar> BundledSlice()
    {
        CdlLoader.Load(Path.Combine(AppContext.BaseDirectory, "Data", "GBPUSD.cdl"), out var bars);
        return bars;
    }

    private static byte[] Render(IReadOnlyList<Bar> bars, SchemePalette palette)
    {
        var options = new RenderOptions
        {
            Width = 512,
            Height = 384,
            FirstBar = 1000,
            BarCount = 100,
            Palette = palette,
        };

        using SKBitmap bitmap = HeadlessChartRenderer.Render(bars, options);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string Sha256(byte[] bytes)
        => Convert.ToHexString(SHA256.HashData(bytes));
}
