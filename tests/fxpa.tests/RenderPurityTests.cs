using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Packaging and layering guards over the render and app projects: the
/// render assembly stays Avalonia-free, every Avalonia-carrying project
/// pins the managed SkiaSharp version Avalonia's Skia backend carries,
/// and the Linux Skia native library reaches the test host transitively.
/// </summary>
public class RenderPurityTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Fxpa.sln")))
        {
            dir = dir.Parent!;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void Render_assembly_references_no_avalonia()
    {
        string csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Fxpa.Render", "Fxpa.Render.csproj"));
        Assert.DoesNotContain("Avalonia", csproj);

        var render = Assembly.Load(new AssemblyName("Fxpa.Render"));
        var references = render.GetReferencedAssemblies().Select(r => r.Name ?? "").ToList();
        Assert.DoesNotContain(references, r => r.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Avalonia_carrying_projects_pin_the_skia_version_the_backend_carries()
    {
        // The managed version Avalonia.Skia 12.2.1 itself carries; when the
        // Avalonia pin moves, this constant moves with a recorded ruling.
        const string RequiredSkiaVersion = "3.119.4";

        var checkedProjects = new List<string>();
        foreach (string csproj in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.csproj", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(csproj);
            if (!text.Contains("Include=\"Avalonia", StringComparison.Ordinal))
            {
                continue;
            }

            checkedProjects.Add(csproj);
            Assert.True(text.Contains($"<PackageReference Include=\"SkiaSharp\" Version=\"{RequiredSkiaVersion}\"", StringComparison.Ordinal),
                $"{csproj} carries Avalonia but does not pin managed SkiaSharp exactly at {RequiredSkiaVersion}");
        }

        Assert.Contains(checkedProjects, p => p.EndsWith("Fxpa.App.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void Linux_skia_native_library_reaches_the_test_host_transitively()
    {
        string nativePath = Path.Combine(AppContext.BaseDirectory, "runtimes", "linux-x64", "native", "libSkiaSharp.so");
        Assert.True(File.Exists(nativePath), $"missing {nativePath}");
    }

    [Fact]
    public void No_test_project_adds_a_native_asset_package_directly()
    {
        // The render project owns the SkiaSharp managed pin and the Linux
        // natives; the test host inherits them transitively.
        var checkedProjects = new List<string>();
        foreach (string csproj in Directory.EnumerateFiles(
                     Path.Combine(RepoRoot(), "tests"), "*.csproj", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(csproj);
            Assert.False(text.Contains("SkiaSharp.NativeAssets", StringComparison.Ordinal),
                $"{csproj} adds a native-asset package directly - the render project owns them");
            checkedProjects.Add(csproj);
        }

        Assert.Contains(checkedProjects, p => p.EndsWith("fxpa.tests.csproj", StringComparison.Ordinal));
    }
}
