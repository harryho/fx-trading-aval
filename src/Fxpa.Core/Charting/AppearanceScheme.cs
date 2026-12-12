namespace Fxpa.Core.Charting;

/// <summary>
/// The chart's appearance presets, in the source's order. Custom is the
/// no-op member: selecting it changes nothing.
/// </summary>
public enum AppearanceScheme
{
    Default,
    Custom,
    Fast,
    Trade,
    TradeWhite,
    Dark,
    DarkNatural,
    Light,
    LightNatural,
    LightNaturalFlat,
    Alfonsina,
    Ground,
}

/// <summary>
/// What a scheme fixes: the item pitch, the label margins, the three font
/// sizes, which grid is visible, and the palette's seven roles. The colour
/// values are the rewrite's own; the roles and the numbers are the
/// source's.
/// </summary>
public sealed record SchemeAppearance(
    float ItemWidth,
    float ItemMargin,
    int LabelsMargin,
    int LabelsTopMargin,
    int AxisLabelFontSize,
    int LabelFontSize,
    int TitleFontSize,
    bool ShowActualSpaceGrid,
    bool ShowDrawingSpaceGrid,
    SchemePalette Palette);

/// <summary>
/// The palette's roles: the pane's background, the axis labels, the grid,
/// the series fill, the title, the label band and the selection.
/// </summary>
public sealed record SchemePalette(
    string BackgroundFill,
    string AxisLabelColour,
    string GridColour,
    string SeriesFill,
    string TitleColour,
    string LabelBandColour,
    string SelectionColour);

public static class AppearanceSchemes
{
    public static readonly AppearanceScheme DefaultScheme = AppearanceScheme.DarkNatural;

    public static SchemeAppearance AppearanceFor(AppearanceScheme scheme)
    {
        var palette = scheme switch
        {
            AppearanceScheme.Default
                => new SchemePalette("#000000", "#F5F5F5", "#696969", "#000000", "#B0B0B0", "#202020", "#404040"),
            AppearanceScheme.DarkNatural
                => new SchemePalette("#1A1208", "#D2B48C", "#8B7355", "#1A1208", "#D2B48C", "#2A2015", "#3A2E1E"),
            AppearanceScheme.Trade
                => new SchemePalette("#000000", "#A9A9A9", "#696969", "#000000", "#D3D3D3", "#151515", "#404040"),
            AppearanceScheme.TradeWhite
                => new SchemePalette("#F5F5F5", "#808080", "#696969", "#F5F5F5", "#606060", "#E8E8E8", "#C0C0C0"),
            AppearanceScheme.Fast
                => new SchemePalette("#0A0A0A", "#F5F5F5", "#696969", "#0A0A0A", "#FFFFFF", "#181818", "#404040"),
            AppearanceScheme.Dark
                => new SchemePalette("#101418", "#9FB2C8", "#5A6B7D", "#101418", "#C5D3E0", "#1B222B", "#33414F"),
            AppearanceScheme.Light
                => new SchemePalette("#F7F5F0", "#5A544B", "#A8A29A", "#F7F5F0", "#3E3A34", "#EBE7E0", "#D6D0C8"),
            AppearanceScheme.LightNatural
                => new SchemePalette("#F4F1EA", "#6B6459", "#B5AEA2", "#F4F1EA", "#44403A", "#E6E1D6", "#D2CCBF"),
            AppearanceScheme.LightNaturalFlat
                => new SchemePalette("#FBFAF7", "#7A756B", "#C5C0B5", "#FBFAF7", "#4A463F", "#EFECE5", "#DEDAD0"),
            AppearanceScheme.Alfonsina
                => new SchemePalette("#123247", "#8FC1E3", "#4A7A96", "#123247", "#B8DCEE", "#1C425C", "#2C5C7C"),
            AppearanceScheme.Ground
                => new SchemePalette("#2E2A26", "#C8A165", "#7A6A52", "#2E2A26", "#E0C08A", "#3A342E", "#4E463C"),
            _ => new SchemePalette("#101010", "#D0D0D0", "#808080", "#101010", "#E0E0E0", "#202020", "#404040"),
        };

        return new SchemeAppearance(
            ItemWidth: 6f,
            ItemMargin: 2f,
            LabelsMargin: 10,
            LabelsTopMargin: 5,
            AxisLabelFontSize: 8,
            LabelFontSize: 8,
            TitleFontSize: 10,
            ShowActualSpaceGrid: false,
            ShowDrawingSpaceGrid: true,
            Palette: palette);
    }
}
