using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fxpa.Core;
using Fxpa.Core.Charting;
using Fxpa.Core.Data;
using Fxpa.Core.Indicators;
using Fxpa.Core.Logging;
using Fxpa.Core.Session;
using Fxpa.Core.Settings;
using SkiaSharp;

namespace Fxpa.App;

internal static class Program
{
    // What the workspace's own bands leave the chart of the gate's window.
    private const int ChartFloorWidth = 760;
    private const int ChartFloorHeight = OrderRowsSplit.LeastChartHeight;

    public static int Main(string[] args)
    {
        if (args.Contains("--interactive"))
        {
            // --interactive: the trader's window; everything else is the gate's self-check.
            return RunInteractive();
        }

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
        // The gate's window is the size the trader's own is when restored.
        var window = new Window
        {
            Width = TraderWindow.RestoredWidth,
            Height = TraderWindow.RestoredHeight,
            Content = workspace,
        };
        window.Show();

        // The workspace's own surfaces are driven here: the list holds rows
        // and the model changes behind it, so the refresh's own write does
        // not reach the selection handler.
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

        // The data path: the session is fed the bundled history through
        // the provider chain. The discriminators are the bar count and
        // the last bar's time - never the first, which the synthetic
        // series shared.
        string lastBar = session.Bars.Count > 0
            ? session.Bars[session.Bars.Count - 1].Time.ToString("yyyy-MM-dd HH:mm")
            : "none";
        bool syntheticBuilder = typeof(WorkspaceControl).Assembly
            .GetTypes()
            .SelectMany(t => t.GetMethods(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance))
            .Any(m => m.Name == "SmokeBars");
        Console.WriteLine(
            $"avalonia-smoke data symbol={session.Symbol} bars={session.Bars.Count} last={lastBar} "
            + $"synthetic-builder={(syntheticBuilder ? "PRESENT" : "absent")}");
        if (session.Bars.Count != 3300 || lastBar != "2010-12-31 20:59" || syntheticBuilder)
        {
            Console.WriteLine("avalonia-smoke data=NOT-THE-BUNDLED-HISTORY");
            return 12;
        }

        // The two tabs and the watchlist: the source's captions, no row
        // under either tab before an order is placed, and the reason
        // the watchlist's price columns are empty.
        int ordersRows = workspace.OrdersPanel.RowCount;
        int statisticsRows = workspace.StatisticsPanel.RowCount;
        int watchlistRows = workspace.Watchlist.RowCount;
        Console.WriteLine(
            $"avalonia-smoke panels orders-rows={ordersRows} statistics-rows={statisticsRows} "
            + $"watchlist-rows={watchlistRows} headers-orders={workspace.OrdersPanel.Headers.Count} "
            + $"headers-statistics={workspace.StatisticsPanel.Headers.Count} "
            + $"empty-reason=\"{workspace.Watchlist.EmptyReason}\"");
        if (ordersRows != 0 || statisticsRows != 0)
        {
            Console.WriteLine("avalonia-smoke panels=NOT-HONEST-EMPTY");
            return 9;
        }

        if (watchlistRows != 12 || string.IsNullOrEmpty(workspace.Watchlist.EmptyReason))
        {
            Console.WriteLine("avalonia-smoke watchlist=NOT-HONEST");
            return 10;
        }

        if (workspace.OrdersPanel.Caption != "Orders"
            || workspace.StatisticsPanel.Caption != "Statistics")
        {
            Console.WriteLine("avalonia-smoke panels=NOT-THE-SOURCES-CAPTIONS");
            return 11;
        }

        // The chart's own contribution: it is sized, its binding follows the
        // session, and its pixels carry the session's data.
        FxpaChart chart = workspace.Chart;

        // The size is read after the layout pass the two added indicators
        // asked for; read before it, the bounds are the previous layout's.
        Dispatcher.UIThread.RunJobs();
        Console.WriteLine($"avalonia-smoke chart-bounds={chart.Bounds.Width}x{chart.Bounds.Height}");
        if (chart.Bounds.Width <= 0 || chart.Bounds.Height <= 0)
        {
            Console.WriteLine("avalonia-smoke chart=NOT-SIZED");
            return 5;
        }

        // The menu, the tool row, the tabs and the status bar leave the
        // chart this much of the window, and all of it lies inside it.
        Point? placed = chart.TranslatePoint(new Point(0, 0), window);
        bool onWindow = placed is not null
                        && placed.Value.X >= 0 && placed.Value.Y >= 0
                        && placed.Value.X + chart.Bounds.Width <= window.ClientSize.Width
                        && placed.Value.Y + chart.Bounds.Height <= window.ClientSize.Height;
        Console.WriteLine($"avalonia-smoke chart-floor={ChartFloorWidth}x{ChartFloorHeight} on-window={onWindow}");
        if (chart.Bounds.Width < ChartFloorWidth || chart.Bounds.Height < ChartFloorHeight || !onWindow)
        {
            Console.WriteLine("avalonia-smoke chart=SHRUNK");
            return 15;
        }

        int colour = ColourIndex(workspace);
        string stale = (string)workspace.Editor.Properties[colour].Value!;
        workspace.Editor.WriteProperty(colour, "#FF00FE");

        if (!CarriesColour(chart.Binding, "#FF00FE"))
        {
            Console.WriteLine("avalonia-smoke chart=STALE-BINDING");
            return 6;
        }

        string backend = window.PlatformImpl?.GetType().FullName ?? "unknown";
        Console.WriteLine($"avalonia-smoke backend={backend}");
        if (!windowed)
        {
            Console.WriteLine("avalonia-smoke windowed=not-exercised-on-this-host");
        }

        using var target = new RenderTargetBitmap(
            new PixelSize((int)TraderWindow.RestoredWidth, (int)TraderWindow.RestoredHeight), new Vector(96, 96));
        target.Render(window);

        string pngPath = Path.Combine(Path.GetTempPath(), "fxpa-avalonia-smoke.png");
        using (var stream = File.Create(pngPath))
        {
            target.Save(stream, new PngBitmapEncoderOptions());
        }

        bool nonBlank = IsNonBlank(pngPath);
        Console.WriteLine($"avalonia-smoke render-pass={(nonBlank ? "ok" : "BLANK")} png={pngPath}");
        if (!nonBlank)
        {
            return 3;
        }

        // The chart's own pixels: the colour the workspace wrote through
        // the editing surface must be among them, and the colour the
        // binding held before the edit must not be.
        Point? origin = chart.TranslatePoint(new Point(0, 0), window);
        if (origin is null)
        {
            Console.WriteLine("avalonia-smoke chart=NOT-PLACED");
            return 7;
        }

        HashSet<string> colours = ChartColours(pngPath, origin.Value, chart.Bounds.Size);
        bool carriesEdit = colours.Contains("#FF00FE");
        bool carriesStale = colours.Contains(stale);
        Console.WriteLine($"avalonia-smoke chart-colours={colours.Count} edited={carriesEdit} stale={carriesStale}");
        if (!carriesEdit || carriesStale)
        {
            Console.WriteLine("avalonia-smoke chart=STALE-PIXELS");
            return 8;
        }

        // The failure path: a symbol with no bundled history. The app
        // must not crash, the session must hold no bars, and the failure
        // must be recorded on that session alone.
        AnalysisSession missing = workspace.Open(Symbol.USDJPY);
        WorkspaceSnapshot failureSnapshot = new WorkspaceDiagnostics(missing).Publish();
        Console.WriteLine(
            $"avalonia-smoke failure bars={missing.Bars.Count} "
            + $"status-bar=\"{workspace.FailureText}\" "
            + $"diagnostics=\"{failureSnapshot.LastFailureText}\"");
        if (missing.Bars.Count != 0
            || failureSnapshot.LastFailure is null
            || failureSnapshot.LastFailure.Kind != WorkspaceFailure.DataLoad
            || string.IsNullOrEmpty(failureSnapshot.LastFailure.Detail)
            || !workspace.FailureText.Contains(failureSnapshot.LastFailure.Detail, StringComparison.Ordinal))
        {
            Console.WriteLine("avalonia-smoke failure=NOT-HONEST");
            return 13;
        }

        // The failure is the session's own: the bundled session keeps its
        // bars and records no failure of its own.
        AnalysisSession reloaded = workspace.Open(Symbol.GBPUSD);
        WorkspaceSnapshot clean = new WorkspaceDiagnostics(reloaded).Publish();
        Console.WriteLine(
            $"avalonia-smoke reload bars={reloaded.Bars.Count} last-failure={clean.LastFailureText} "
            + $"status-bar=\"{workspace.FailureText}\" summary=\"{workspace.SummaryText}\"");
        if (reloaded.Bars.Count != 3300 || clean.LastFailure is not null || workspace.FailureText.Length != 0)
        {
            Console.WriteLine("avalonia-smoke failure=LEAKED-TO-ANOTHER-SESSION");
            return 14;
        }

        if (windowed)
        {
            // The input legs deliver their events through the headless
            // platform's own window, so a windowed run stops here and the
            // gate's script runs the headless one for them.
            Console.WriteLine("avalonia-smoke input-legs=not-run-on-a-windowed-backend");
            return 24;
        }

        return SmokeInput.Run(window, workspace, reloaded);
    }

    private static int RunInteractive()
    {
        var lifetime = new ClassicDesktopStyleApplicationLifetime
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose,
        };
        var builder = AppBuilder.Configure<SmokeApp>();
        builder.UsePlatformDetect();
        builder.SetupWithLifetime(lifetime);

        // The application settings are filled once, at startup: the
        // interval table the bucketer reads lives there.
        AppConst.InitAppSettings();

        using RunLog log = RunLog.Open(AppFolders.Logs(), () => DateTime.Now);
        log.Info($"FXPA {AboutDialog.VersionLine.ToLowerInvariant()} started on {Environment.OSVersion}, .NET {Environment.Version}.");
        using var startup = new Startup(new SettingsStore(AppFolders.Settings()), log);
        startup.Opened += window => lifetime.MainWindow = window;
        startup.GaveUp += code => lifetime.Shutdown(code);
        startup.Watch();
        startup.Begin();

        Console.WriteLine("fxpa interactive: close the window to exit");
        return lifetime.Start(Array.Empty<string>());
    }

    private static bool IsNonBlank(string pngPath)
    {
        // A blank surface decodes to one uniform colour; any second colour
        // proves the render pass actually drew.
        using var bitmap = SKBitmap.Decode(pngPath);
        return bitmap.Pixels.Select(p => (p.Red, p.Green, p.Blue)).Distinct().Count() >= 2;
    }

    private static int ColourIndex(WorkspaceControl workspace)
    {
        IReadOnlyList<IndicatorProperty> properties = workspace.Editor.Properties;
        for (int i = 0; i < properties.Count; i++)
        {
            if (properties[i].Kind == IndicatorPropertyKind.Colour)
            {
                return i;
            }
        }

        return -1;
    }

    private static bool CarriesColour(SessionBinding? binding, string hex)
    {
        if (binding is null)
        {
            return false;
        }

        foreach (OverlaySeries overlay in binding.Overlays)
        {
            if (string.Equals(overlay.Colour, hex, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<string> ChartColours(string pngPath, Point origin, Size size)
    {
        var colours = new HashSet<string>(StringComparer.Ordinal);
        using var bitmap = SKBitmap.Decode(pngPath);
        int left = Math.Max(0, (int)origin.X);
        int top = Math.Max(0, (int)origin.Y);
        int right = Math.Min(bitmap.Width, (int)(origin.X + size.Width));
        int bottom = Math.Min(bitmap.Height, (int)(origin.Y + size.Height));
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                SKColor pixel = bitmap.GetPixel(x, y);
                colours.Add($"#{pixel.Red:X2}{pixel.Green:X2}{pixel.Blue:X2}");
            }
        }

        return colours;
    }
}
