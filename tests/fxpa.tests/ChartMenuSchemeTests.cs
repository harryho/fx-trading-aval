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
            Assert.Equal(8, appearance.AxisLabelFontSize);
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
}
