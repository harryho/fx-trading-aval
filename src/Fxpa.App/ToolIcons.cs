using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Fxpa.App;

/// <summary>
/// The tool row's icons, drawn as geometry on a sixteen-unit square: no
/// image file is loaded. Each is stroked - and filled, where it is a
/// solid shape - in its button's own text colour, so a pressed button's
/// icon turns with its caption.
/// </summary>
internal static class ToolIcons
{
    public const string Cursor = "M3.5,1.5 L3.5,13 L6.4,10.4 L8.3,14.6 L10.1,13.8 L8.2,9.7 L12,9.5 Z";
    public const string Crosshair = "M8,1 V6 M8,10 V15 M1,8 H6 M10,8 H15 M8,7.2 V8.8 M7.2,8 H8.8";
    public const string Segment = "M3.6,12.4 L12.4,3.6 M1.5,12.5 h3 v3 h-3 Z M11.5,0.5 h3 v3 h-3 Z";
    public const string Line = "M1,15 L15,1 M4.5,10 h2.5 v2.5 h-2.5 Z M9.5,4.5 h2.5 v2.5 h-2.5 Z";
    public const string HorizontalLine = "M1,8 H15 M6.5,6.5 h3 v3 h-3 Z";
    public const string VerticalLine = "M8,1 V15 M6.5,6.5 h3 v3 h-3 Z";
    public const string Fibonacci = "M1.5,2.5 H14.5 M1.5,6 H14.5 M1.5,8.5 H14.5 M1.5,10.5 H14.5 M1.5,14 H14.5 M3,14 L13,2.5";
    public const string Text = "M3,4.5 V2.5 H13 V4.5 M8,2.5 V13.5 M6,13.5 H10";
    public const string ZoomIn = "M11,6.5 A4.5,4.5 0 1 1 2,6.5 A4.5,4.5 0 1 1 11,6.5 M9.8,9.8 L14.5,14.5 M4.3,6.5 H8.7 M6.5,4.3 V8.7";
    public const string ZoomOut = "M11,6.5 A4.5,4.5 0 1 1 2,6.5 A4.5,4.5 0 1 1 11,6.5 M9.8,9.8 L14.5,14.5 M4.3,6.5 H8.7";
    public const string Fit = "M1.5,5.5 V1.5 H5.5 M10.5,1.5 H14.5 V5.5 M14.5,10.5 V14.5 H10.5 M5.5,14.5 H1.5 V10.5 M5,5 H11 V11 H5 Z";
    public const string Indicators = "M1.5,1.5 V14.5 H14.5 M3.5,11.5 L6.5,7 L9,9.5 L13.5,3.5";
    public const string Close = "M4,4 L12,12 M12,4 L4,12";
    public const string Add = "M8,3 V13 M3,8 H13";
    public const string Play = "M4.5,2.5 L13,8 L4.5,13.5 Z";
    public const string Pause = "M4,3 h2.6 v10 h-2.6 Z M9.4,3 h2.6 v10 h-2.6 Z";
    public const string Step = "M3,3 L9.5,8 L3,13 Z M11.2,3 h1.8 v10 h-1.8 Z";
    public const string Stop = "M4,4 h8 v8 h-8 Z";
    public const string More = "M3.5,4 L7.5,8 L3.5,12 M8.5,4 L12.5,8 L8.5,12";

    /// <summary>
    /// The icon for a button, at the size the text beside it is read at.
    /// </summary>
    public static Control For(TemplatedControl button, string data, bool solid = false, double ems = 1.2)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            StrokeThickness = 1.3,
            StrokeJoin = PenLineJoin.Round,
            StrokeLineCap = PenLineCap.Round,
        };
        path[!Shape.StrokeProperty] = button[!TemplatedControl.ForegroundProperty];
        if (solid)
        {
            path[!Shape.FillProperty] = button[!TemplatedControl.ForegroundProperty];
        }

        var square = new Canvas { Width = 16, Height = 16 };
        square.Children.Add(path);
        return new Viewbox
        {
            Width = Chrome.Em(ems),
            Height = Chrome.Em(ems),
            Child = square,
        };
    }
}
