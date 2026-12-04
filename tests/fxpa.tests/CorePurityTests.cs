using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using Xunit;

namespace fxpa.tests;

/// <summary>
/// Architecture gate: Fxpa.Core must stay a UI-free plain-.NET library.
/// Everything else in the repository builds on Core, so a UI framework
/// slipping in here would poison the whole layering; this gate trips the
/// moment one appears in the project file or the compiled references.
/// </summary>
public class CorePurityTests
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
    public void Core_targets_plain_net10_with_no_ui_references()
    {
        string csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Fxpa.Core", "Fxpa.Core.csproj"));
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", csproj);
        Assert.DoesNotContain("net10.0-windows", csproj);
        Assert.DoesNotContain("UseWindowsForms", csproj);
        Assert.DoesNotContain("Avalonia", csproj);
        Assert.DoesNotContain("SkiaSharp", csproj);

        var core = Assembly.Load(new AssemblyName("Fxpa.Core"));
        var framework = core.GetCustomAttribute<TargetFrameworkAttribute>();
        Assert.NotNull(framework);
        Assert.StartsWith(".NETCoreApp,Version=v10.0", framework!.FrameworkName);

        var references = core.GetReferencedAssemblies().Select(r => r.Name ?? "").ToList();
        string[] banned =
        {
            "System.Windows.Forms", "System.Drawing", "System.Drawing.Common",
            "Avalonia", "SkiaSharp",
        };
        Assert.DoesNotContain(references, r => banned.Any(b => r.StartsWith(b, StringComparison.OrdinalIgnoreCase)));
    }
}
