namespace Fxpa.Render;

public record RenderOptions(
    int Width = 1024,
    int Height = 640,
    int FirstBar = 1000,
    int BarCount = 100,
    float BarWidth = 6f,
    float ItemMargin = 2f);
