using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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

        var window = new Window
        {
            Width = 200,
            Height = 150,
            Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "FXPA", FontSize = 24 },
                    new Border { Width = 100, Height = 100, Background = Brushes.Red },
                },
            },
        };
        window.Show();

        string backend = window.PlatformImpl?.GetType().FullName ?? "unknown";
        Console.WriteLine($"avalonia-smoke backend={backend}");

        using var target = new RenderTargetBitmap(new PixelSize(200, 150), new Vector(96, 96));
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

    private static bool IsNonBlank(string pngPath)
    {
        // A blank surface decodes to one uniform colour; any second colour
        // proves the render pass actually drew.
        using var bitmap = SKBitmap.Decode(pngPath);
        return bitmap.Pixels.Select(p => (p.Red, p.Green, p.Blue)).Distinct().Count() >= 2;
    }
}
