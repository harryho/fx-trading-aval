using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Fxpa.Core;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Session;
using SkiaSharp;

namespace Fxpa.App;

internal static class Program
{
    public static int Main(string[] args)
    {
        bool forceHeadless = args.Contains("--backend=headless");
        bool windowed = !forceHeadless
                        && (Environment.GetEnvironmentVariable("DISPLAY") is not null
                            || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is not null);

        var builder = AppBuilder.Configure<SmokeApp>();
        if (windowed)
        {
            builder.UsePlatformDetect();
        }
        else
        {
            // The default headless drawing pipeline has no bitmap encoder, so
            // the evidence PNG would save empty; render through the real Skia stack.
            builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            builder.UseSkia();
        }

        builder.SetupWithoutStarting();

        // The application settings are filled once, at startup: the
        // interval table the bucketer reads lives there.
        AppConst.InitAppSettings();

        var workspace = new WorkspaceControl();
        AnalysisSession session = workspace.Open(Symbol.GBPUSD);
        session.LoadBars(SmokeBars());
        var window = new Window
        {
            Width = 640,
            Height = 480,
            Content = workspace,
        };
        window.Show();

        // The workspace's own surfaces are driven here: the list holds rows
        // and the model changes behind it, so the refresh's own write
        // reaches the editor without reaching the selection handler.
        workspace.Editor.Add(IndicatorPicker.Create("Sma"));
        workspace.Editor.Add(IndicatorPicker.Create("MovingAverage"));
        workspace.Editor.WriteProperty(0, 20);

        int rows = workspace.IndicatorList.Items?.Count() ?? 0;
        int selected = workspace.IndicatorList.SelectedIndex;
        Console.WriteLine($"avalonia-smoke workspace-rows={rows} selected={selected}");
        if (rows != 2 || selected != 1)
        {
            Console.WriteLine("avalonia-smoke workspace=NOT-IN-STEP");
            return 4;
        }

        string backend = window.PlatformImpl?.GetType().FullName ?? "unknown";
        Console.WriteLine($"avalonia-smoke backend={backend}");
        if (!windowed)
        {
            Console.WriteLine("avalonia-smoke windowed=not-exercised-on-this-host");
        }

        using var target = new RenderTargetBitmap(new PixelSize(640, 480), new Vector(96, 96));
        target.Render(window);

        string pngPath = Path.Combine(Path.GetTempPath(), "fxpa-avalonia-smoke.png");
        using (var stream = File.Create(pngPath))
        {
            target.Save(stream, new PngBitmapEncoderOptions());
        }

        bool nonBlank = IsNonBlank(pngPath);
        Console.WriteLine($"avalonia-smoke render-pass={(nonBlank ? "ok" : "BLANK")} png={pngPath}");
        return nonBlank ? 0 : 3;
    }

    private static List<Bar> SmokeBars()
    {
        var bars = new List<Bar>();
        var start = new DateTime(2010, 12, 27, 14, 40, 0);
        for (int i = 0; i < 120; i++)
        {
            double open = 1.1000d + 0.0200d * Math.Sin(i * Math.PI / 24d);
            double close = open + 0.0008d * Math.Cos(i * Math.PI / 12d);
            bars.Add(new Bar(start.AddMinutes(i), open,
                Math.Max(open, close) + 0.0010d,
                Math.Min(open, close) - 0.0010d,
                close, 0d));
        }

        return bars;
    }

    private static bool IsNonBlank(string pngPath)
    {
        // A blank surface decodes to one uniform colour; any second colour
        // proves the render pass actually drew.
        using var bitmap = SKBitmap.Decode(pngPath);
        return bitmap.Pixels.Select(p => (p.Red, p.Green, p.Blue)).Distinct().Count() >= 2;
    }
}
